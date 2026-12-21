using Forma;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class ClosetBridgeTests
{
    internal static void Run(Action<string,bool> check,string root)
    {
        var host=new TestEnvironment(Path.Combine(root,"closet"));
        var config=new Configuration();
        using var e=new Sculptor(config,host);
        long now=Environment.TickCount64;
        void Tick() => e.Update(now+=1000);
        JObject Call(object data) => JObject.Parse(e.ClosetRequest(JsonConvert.SerializeObject(data)));
        bool Ok(object data) => (bool?)Call(data)["ok"]==true;
        var original=host.Ipc.Json;
        check("closet: disabled by default and malformed requests rejected", !Ok(new{op="list"}) &&
            (bool?)JObject.Parse(e.ClosetRequest("bad"))["ok"]==false);
        if (!e.Start()) throw new InvalidOperationException(e.Note);
        e.SetSlider("hips",.4f);
        Tick();
        var body=e.Save("Warm")!;
        var feature=e.SaveFeature("Details","torso");
        e.SetSlider("nose",.3f);
        Tick();
        var draft=e.Document.Snapshot();
        var before=host.Ipc.Sent.Last();
        config.AllowWardrobe=true;
        var catalog=Call(new{op="list"});
        var id=body.Id.ToString("N");
        check("closet: only whole-character IDs, names and revisions", feature!=null &&
            catalog["items"]!.Count()==1 && (string?)catalog["items"]![0]!["id"]==id &&
            !catalog.ToString().Contains("Document") && !catalog.ToString().Contains("Bones"));
        object Request(int version=1) => new{op="preview",id,revision=version};
        check("closet: preflight validates a saved revision without changing the open editor",
            (bool?)Call(new{op="inspect",id,revision=1})["checked"]==true &&
            (string?)Call(new{op="inspect",id,revision=2})["error"]=="stale_shape" &&
            e.ClosetToken==null && e.Document.Snapshot()==draft && host.Ipc.Sent.Last()==before);
        e.Locked.Add("j_kosi");
        check("closet: refuse masks", !Ok(Request()));
        e.Locked.Clear();
        check("closet: stale revision", !Ok(Request(2)));
        string Start() => (string?)Call(Request())["lease"] ?? throw new Exception("No linked preview.");
        var fit=new {op="previewFit",fit=new{hips=-15,thighs=10}};
        check("closet: separate permission for fit",!Ok(fit) && (bool?)Call(new{op="status"})["fit"]==false);
        config.AllowOutfitFit=true;
        check("closet: strict list, integer bounds and non-zero adjustments",
            !Ok(new{op="previewFit",fit=new{hips=26}}) && !Ok(new{op="previewFit",fit=new{nose=2}}) &&
            !Ok(new{op="previewFit",fit=new{hips=2.1}}) && !Ok(new{op="previewFit",fit=new{chest=0}}));
        var overlay=(string?)Call(fit)["lease"];
        check("closet: fit only cannot alter the saved character or be committed",
            overlay!=null && host.Ipc.Sent.Last()!=before && !Ok(new{op="commit",lease=overlay}) &&
            e.Document.Snapshot()==draft && e.Library.Worn==null && host.Ipc.Json==original);
        config.AllowOutfitFit=false;
        Tick();
        check("closet: revoking fit restores previous draft",e.ClosetToken==null && host.Ipc.Sent.Last()==before);
        config.AllowOutfitFit=true;
        var lease=Start();
        Tick();
        check("closet: reversible active overlay without editor writes",
            !e.Editable && e.ClosetPreview==body.Name && e.Library.Worn==null && draft==e.Document.Snapshot() &&
            host.Ipc.Sent.Last()!=before && !Ok(Request()) && !Ok(new{op="commit",lease="stale"}));
        check("closet: fit scans are bound to the preview owner",!Ok(new{op="fitScan"}) &&
            !Ok(new{op="fitScan",lease="stale"}));
        var scan=(string?)Call(new{op="fitScan",lease})["ticket"];
        check("closet: frame scan requested once", scan?.Length==32 && e.PendingInspection==scan &&
            (bool?)Call(new{op="fitScan",lease,ticket=scan})["pending"]==true && !Ok(new{op="fitScan",lease}));
        e.CompleteInspection("stale",null);
        check("closet: stale completion cannot displace an active scan",e.PendingInspection==scan);
        e.CompleteInspection(scan,new ContactReport(3,14,true,[new("private","mesh",2)]){Regions=[new("hips",3,2)]});
        var result=Call(new{op="fitScan",lease,ticket=scan});
        check("closet: one-shot regional result omits mesh data",
            (bool?)result["limited"]==true && (int?)result["regions"]?[0]?["points"]==2 &&
            !result.ToString().Contains("private") && !Ok(new{op="fitScan",lease,ticket=scan}));
        check("closet: only the current owner can revert", !Ok(new{op="release",lease="different"}) &&
            Ok(new{op="refresh",lease}) && Ok(new{op="release",lease}));
        Tick();
        check("closet: manual document rendered again", e.Editable && e.Document.Snapshot()==draft && host.Ipc.Sent.Last()==before);
        e.Stop();
        check("closet: regional inspection requires an active editor",!Ok(new{op="fitScan"}));
        check("closet: closed editor defers rig checks until preview without starting a profile",
            (bool?)Call(new{op="inspect",id,revision=1})["checked"]==false && host.Ipc.Temporary==null);
        lease=Start();
        Tick();
        check("closet: background linked preview while editor is closed", !e.Active && e.WornShape()==null &&
            host.Ipc.Temporary!=null && !e.Start() && !e.TakeShapeOff());
        config.AllowWardrobe=false;
        Tick();
        check("closet: revoking wear releases the temporary profile", host.Ipc.Temporary==null && e.ClosetPreview==null);
        config.AllowWardrobe=true;
        lease=Start();
        e.CheckCloset(Environment.TickCount64+9000);
        check("closet: missing heartbeat releases without a commit", host.Ipc.Temporary==null && !Ok(new{op="commit",lease}));
        lease=Start();
        var unaltered=host.Ipc.Sent.Last();
        var next=(string?)Call(new{op="previewFit",id,revision=1,lease,fit=new{hips=-10}})["lease"];
        check("closet: exact preset with temporary fit",next!=null && host.Ipc.Sent.Last()!=unaltered &&
            !Ok(new{op="refresh",lease}));
        check("closet: explicit confirmation records wear only in Forma",Ok(new{op="commit",lease=next}) &&
            host.Ipc.Sent.Last()==unaltered &&
            e.WornShape()==body && host.Ipc.Json==original && e.ClosetPreview==null);
        check("closet: refuse stale undo and restore original wear on matching revision",
            !Ok(new{op="undo",id,revision=2}) && Ok(new{op="checkUndo",id,revision=1}) &&
            Ok(new{op="undo",id,revision=1}) && e.WornShape()==null);
        e.Start();
        Tick();
        var pipe="Forma.Tests."+Guid.NewGuid().ToString("N");
        e.EnableChat(pipe);
        var job=(string?)Call(new{op="submit",request=new{op="status"}})["job"];
        check("closet: requests wait for safe draw frame", job!=null && (bool?)Call(new{op="poll",job})["pending"]==true);
        e.PumpChat();
        var status=Call(new{op="poll",job})["result"]!;
        check("closet: one-shot editor status, no replay",(string?)status["session"]==e.AssistantSession && !Ok(new{op="poll",job}));
        job=(string?)Call(new{op="submit",request=new{op="controls"}})["job"];
        e.DisableChat();
        check("closet: disabling access revokes queued controls",!Ok(new{op="poll",job}) &&
            !Ok(new{op="submit",request=new{op="controls"}}));
        e.Stop();
        lease=Start();
        host.Ipc.Local=Provider.Player with {ContentId=99};
        Tick();
        check("closet: cannot commit across a character switch",!Ok(new{op="commit",lease}) &&
            e.ClosetPreview==null && host.Ipc.Json==original);
    }
}
