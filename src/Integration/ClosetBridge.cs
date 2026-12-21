using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

public sealed partial class Sculptor
{
    // One temporary shape overlay for the current player. The saved wear choice
    // stays untouched until the closet confirms the equipment step succeeded.
    private sealed record ClosetLease(string Token, LocalActor Owner, SculptShape Shape, int Revision,
        Guid? Worn, bool DuringEditor, long Deadline, int Rig, EditLayer? Fit, bool FitOnly);
    private ClosetLease? _closet;
    internal string? ClosetToken => _closet?.Token;
    internal string? ClosetPreview => _closet?.Shape.Name;

    // Draw-thread mailbox. IPC clients never manipulate the camera or editor
    // from a callback. Requests expire and cannot survive permission changes.
    private sealed record ChatJob(string Id, string Session, string Input, long Deadline, string? Output = null);
    private ChatJob? _job;
    private static JObject Accept() => new() { ["ok"] = true };
    private static JObject Deny(string error) => new() { ["ok"] = false, ["error"] = error };
    internal string ClosetRequest(string request)
    {
        try
        {
            var args = ShapeCodec.ParseObject(request, 32_768);
            return HandleCloset(args).ToString(Formatting.None);
        }
        catch (Exception)
        {
            return Deny("invalid_request").ToString(Formatting.None);
        }
    }

    private JObject HandleCloset(JObject args)
    {
        if (_disposed) return Deny("unavailable");
        var op = (string?)args["op"];
        long now = Environment.TickCount64;
        if (_job is { } past && (now > past.Deadline || past.Session != AssistantSession)) CancelClosetJob(past);
        if (op == "status")
        {
            bool enabled = Config.AllowWardrobe && StorageReady;
            var reply = Accept();
            reply["protocol"] = 1;
            reply["shapes"] = enabled;
            reply["scan"] = enabled && MayInspect;
            reply["fit"] = enabled && Config.AllowOutfitFit && Provider.Local is {IsLocal:true,InPose:false};
            reply["editor"] = Active;
            reply["edits"] = Active && ChatEdits;
            reply["body"] = Active && Views?.AllowBody == true;
            reply["face"] = Active && Views != null;
            reply["faceAngles"] = Active && Views?.AllowFaceAngles == true;
            reply["features"] = Active && Views?.AllowFeatures == true;
            reply["viewGrant"] = _viewGrant;
            reply["angles"] = Active && Views?.AllowAngles == true;
            reply["preview"] = _closet != null;
            if (enabled && Active)
            {
                reply["models"] = new JArray(BodyFamilies);
                reply["unmatched"] = Health.Orphans.Length;
                reply["invalid"] = Health.Invalid.Length + Health.Cycles.Length;
            }
            return reply;
        }
        if (op == "abort" && AssistantSession != null && (string?)args["session"] == AssistantSession)
        {
            Views?.CancelTicket((string?)args["ticket"]);
            return Accept();
        }
        if (op is "submit" or "poll" or "cancel")
        {
            if (!Active || AssistantSession == null || _chatHandler == null || Paused || _actor != Provider.Local)
                return Deny("designer_disabled");
            if (op == "submit")
            {
                if (_job != null) return Deny("busy");
                if (args["request"] is not JObject data || (string?)data["op"] is not ("status" or "controls" or "preview" or "undo" or "view" or "image"))
                    return Deny("invalid_request");
                var id = Guid.NewGuid().ToString("N");
                _job = new(id,AssistantSession,data.ToString(Formatting.None),now+2200);
                return new JObject { ["ok"]=true, ["job"]=id };
            }
            if (_job is not { } job || job.Id!=(string?)args["job"]) return Deny("job_expired");
            if (op == "cancel") { CancelClosetJob(job); return Accept(); }
            if (job.Output==null) return new JObject { ["ok"]=true, ["pending"]=true };
            _job = null;
            return new JObject { ["ok"]=true, ["result"]=ShapeCodec.ParseObject(job.Output, 512*1024) };
        }
        if (op == "release")
        {
            if (_closet==null || (string?)args["lease"]!=_closet.Token) return Deny("lease_lost");
            ReleaseCloset();
            return Accept();
        }
        if (!Config.AllowWardrobe || !StorageReady || Provider.Local is not { IsLocal:true, InPose:false } owner)
            return Deny("shapes_disabled");
        if (op=="fitScan")return FitScan(args,now);
        if (op=="list")
        {
            return new JObject
            {
                ["ok"]=true,
                ["items"]=new JArray(Library.Shapes.Where(s=>s.Feature==null).Select(s=>new JObject
                {
                    ["id"]=s.Id.ToString("N"), ["revision"]=s.Revision, ["name"]=s.Name, ["worn"]=Library.Worn==s.Id
                }))
            };
        }
        if (op=="inspect")
        {
            // Validate the exact saved revision without activating a profile,
            // changing the current preview or exporting the underlying document.
            if (Library.Shapes.FirstOrDefault(s=>s.Id.ToString("N")== (string?)args["id"] && s.Feature==null &&
                s.Revision==(int?)args["revision"]) is not { } target) return Deny("stale_shape");
            bool ready = _actor==owner && (Active || _wearing) && !Paused && Live.Count>0;
            if (!ready) return new JObject { ["ok"]=true, ["checked"]=false };
            var report=Compatibility(target);
            if (Health.Invalid.Length!=0 || Health.Cycles.Length!=0) return Deny("invalid_rig");
            if (report.MissingBones.Length+report.MissingSliders.Length!=0) return Deny("incompatible_shape");
            return new JObject { ["ok"]=true, ["checked"]=true };
        }
        if (op is "checkUndo" or "undo")
        {
            if (_closet!=null || WornShape() is not { } expected || expected.Id.ToString("N")!=(string?)args["id"] ||
                expected.Revision!=(int?)args["revision"]) return Deny("wear_changed");
            SculptShape? priorShape=null;
            if ((string?)args["previous"] is { } beforeId)
            {
                priorShape=Library.Shapes.FirstOrDefault(s=>s.Id.ToString("N")==beforeId && s.Feature==null &&
                    s.Revision==(int?)args["previousRevision"]);
                if (priorShape==null) return Deny("stale_shape");
            }
            if (op=="checkUndo") return Accept();
            Library.Worn=priorShape?.Id;
            if (!TryStore(Store.Save)) { Library.Worn=expected.Id; return Deny("storage_error"); }
            _suspendWear=false;
            _nextRetry=0;
            return Accept();
        }
        if (op is "refresh" or "commit")
        {
            if (_closet is not { } lease || (string?)args["lease"]!=lease.Token || !LeaseValid(lease,now))
                return Deny("lease_lost");
            if (op=="refresh")
            {
                _closet=lease with {Deadline=now+8000};
                return Accept();
            }
            if (lease.FitOnly) return Deny("temporary_only");
            if (!_preview.Validate(true) || !ConfirmLinkedRig(lease)) { ReleaseCloset(); return Deny("lease_lost"); }
            Library.Worn=lease.Shape.Id;
            if (!TryStore(Store.Save)) { Library.Worn=lease.Worn; return Deny("storage_error"); }
            _suspendWear=false;
            if (!Active)
            {
                _lastWorn=lease.Shape.Id;
                _closet=null;
            }
            else ReleaseCloset();
            var committed=Accept();
            if (lease.Worn is { } original && Library.Shapes.FirstOrDefault(s=>s.Id==original) is { } previous)
            {
                committed["previous"]=original.ToString("N");
                committed["previousRevision"]=previous.Revision;
            }
            committed["afterEditor"]=Active;
            return committed;
        }
        // A distinct operation prevents older plugins from silently dropping fit data.
        if(op is not ("preview" or "previewFit"))return Deny("invalid_request");
        if(op=="previewFit" && !Config.AllowOutfitFit)return Deny("fit_disabled");
        var fit=op=="previewFit" ? ReadOutfitFit(args["fit"]) : null;
        if(op=="previewFit" && fit==null || op=="preview" && args["fit"]!=null)return Deny("invalid_fit");
        bool fitOnly=fit!=null && (string?)args["id"]==null;
        SculptShape? shape=null;
        if(!fitOnly)
        {
            if(!Guid.TryParseExact((string?)args["id"],"N",out var idRequested) ||
                Library.Shapes.FirstOrDefault(s=>s.Id==idRequested && s.Feature==null) is not { } saved ||
                (int?)args["revision"]!=saved.Revision)return Deny("stale_shape");
            shape=saved;
        }
        if (_closet != null && ((string?)args["lease"]!=_closet.Token || !LeaseValid(_closet,now))) return Deny("occupied");
        if (CleanupPending || !Provider.Ready || Active && (InGesture || Evolving || Blending || Paused ||
            _showOriginal || _compare!=null || Locked.Count!=0 || Document.Layers.Any(l=>l.Locked) ||
            Views?.Turning==true || _actor!=owner)) return Deny("editor_busy");
        var prior = _closet;
        try
        {
            if (!Active && !_wearing)
            {
                if (!_preview.Begin(owner)) return Deny("profile_unavailable");
                _actor=owner;
                _wearing=true;
                _base=ShapeCodec.Baseline(_preview.Base!.Value.Json);
                _lastOutput=null;
            }
            if (!_preview.Validate(true)) throw new InvalidOperationException();
            if (!Active) SetRig(_environment.ReadRig(owner));
            shape??=SnapshotForFit();
            var report=Compatibility(shape);
            // Do not silently drop unsupported edits from an outfit preset.
            bool invalidRig=Health.Invalid.Length!=0 || Health.Cycles.Length!=0;
            if (invalidRig || report.MissingBones.Length!=0 || report.MissingSliders.Length!=0)
            {
                if (!Active && prior==null) { EndWear(); _nextRetry=0; }
                return Deny(invalidRig ? "invalid_rig" : "incompatible_shape");
            }
            var output=OutfitOutput(shape,fit);
            if(output==null)
            {
                if(!Active && prior==null){EndWear();_nextRetry=0;}
                return Deny("incompatible_fit");
            }
            Views?.Discard();
            if (!Send(output)) throw new InvalidOperationException();
            var lease = new ClosetLease(Guid.NewGuid().ToString("N"),owner,shape,shape.Revision,
                Library.Worn,Active,now+8000,_rigVersion,fit,fitOnly);
            _closet=lease;
            if (Active) _dirty=false;
            return new JObject { ["ok"]=true, ["lease"]=lease.Token };
        }
        catch
        {
            if (_closet!=null) ReleaseCloset();
            else if (!Active && _wearing) { EndWear(); _nextRetry=0; }
            else if (Active) _dirty=true;
            return Deny("profile_unavailable");
        }
    }

    // The equipment redraw can replace the skeleton between selection and
    // confirmation, even with the editor closed. Re-read it at this boundary.
    private bool ConfirmLinkedRig(ClosetLease lease)
    {
        try
        {
            var fresh=_environment.ReadRig(lease.Owner);
            if (fresh.Bones.Count!=Live.Count || fresh.Bones.Any(b=>!Live.TryGetValue(b.Key,out var old) || old.Parent!=b.Value.Parent))
                SetRig(fresh);
            var report=Compatibility(lease.Shape);
            return report.MissingBones.Length==0 && report.MissingSliders.Length==0 &&
                Health.Invalid.Length==0 && Health.Cycles.Length==0 && Send(Compose(DocumentOf(lease.Shape)));
        }
        catch (Exception) { return false; }
    }

    private void CancelClosetJob(ChatJob job)
    {
        _job=null;
        if (job.Output != null && job.Session == AssistantSession)
            Views?.CancelTicket((string?)ShapeCodec.ParseObject(job.Output,512*1024)["ticket"]);
    }

    private void PumpClosetChat()
    {
        if (_job is not {Output:null} job || _chatHandler==null) return;
        if (job.Session!=AssistantSession || Environment.TickCount64 > job.Deadline)
        { _job=null; return; }
        RecordAssistantContact(job.Session);
        _job=job with { Output=_chatHandler(job.Input) };
    }

    private bool LeaseValid(ClosetLease lease,long now) =>
        Config.AllowWardrobe && (lease.Fit==null || Config.AllowOutfitFit) && now<lease.Deadline && lease.Owner==Provider.Local && _actor==lease.Owner &&
        lease.DuringEditor==Active && StorageReady && Library.Worn==lease.Worn &&
        (lease.FitOnly || Library.Shapes.Contains(lease.Shape)) && lease.Shape.Revision==lease.Revision && !Paused;

    internal void CheckCloset(long now)
    {
        if (_job!=null && now>_job.Deadline) CancelClosetJob(_job);
        if (_closet is not { } lease) return;
        if (!LeaseValid(lease,now)) { ReleaseCloset(); return; }
        if (now<_nextCheck && _rigVersion==lease.Rig) return;
        _nextCheck=now+500;
        try
        {
            if (!_preview.Validate(true)) { ReleaseCloset(); return; }
            if (lease.Rig!=_rigVersion)
            {
                var report=Compatibility(lease.Shape);
                if (Health.Invalid.Length!=0 || Health.Cycles.Length!=0 ||
                    report.MissingBones.Length+report.MissingSliders.Length!=0 ||
                    OutfitOutput(lease.Shape,lease.Fit) is not { } output || !Send(output))
                { ReleaseCloset(); return; }
                _closet=lease with {Rig=_rigVersion};
            }
        }
        catch { ReleaseCloset(); }
    }

    internal void ReleaseCloset()
    {
        if (_closet==null) return;
        _closet=null;
        Views?.Discard();
        if (Active) { _dirty=true; _nextSend=0; }
        else if (_wearing) { EndWear(); _nextRetry=0; }
    }
}
