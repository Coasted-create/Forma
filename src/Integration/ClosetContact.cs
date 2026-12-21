using Newtonsoft.Json.Linq;

namespace Forma;

public sealed partial class Sculptor
{
    // One bounded request per editor. A mesh change, edit or lease rotation makes
    // both the pending request and its result stale. IPC receives counts only.
    private sealed record FitTicket(string Id,long Revision,int Rig,string? Lease,long Expires,ContactReport? Result=null);
    private FitTicket? _fitTicket;
    private long _scanThrottle;
    private bool MayInspect => Config.AllowWardrobe && Active && !Paused && !InGesture &&
        _actor is {InPose:false} && _actor==Provider.Local && !PreviewPending &&
        !_showOriginal && _compare==null && ByRestPose;

    internal string? PendingInspection
    {
        get
        {
            ValidateInspection();
            return _fitTicket is {Result:null} ticket ? ticket.Id:null;
        }
    }

    private void ValidateInspection()
    {
        if(_fitTicket is not { } ticket)return;
        if(!MayInspect || ticket.Revision!=Revision || ticket.Rig!=RigVersion ||
            ticket.Lease!=ClosetToken || ticket.Expires<Environment.TickCount64)_fitTicket=null;
    }

    internal void CompleteInspection(string? id,ContactReport? result)
    {
        if(id==null || _fitTicket is not { } ticket || ticket.Id!=id)return;
        _fitTicket=result==null?null:ticket with {Result=result};
    }

    private JObject FitScan(JObject args,long now)
    {
        ValidateInspection();
        if(!MayInspect || (string?)args["lease"]!=ClosetToken)return Deny("inspection_unavailable");
        if((string?)args["ticket"] is { } id)
        {
            if(_fitTicket is not { } ticket || ticket.Id!=id)return Deny("scan_expired");
            if(ticket.Result is not { } report)return new JObject{["ok"]=true,["pending"]=true};
            _fitTicket=null;
            return new JObject
            {
                ["ok"]=true,["limited"]=report.Limited,["meshes"]=report.Meshes,
                ["regions"]=new JArray(report.Regions.Select(r=>new JObject
                    {["slot"]=r.Slot,["area"]=r.Area,["points"]=r.Crossings}))
            };
        }
        if(now<_scanThrottle)return Deny("busy");
        _scanThrottle=now+1200;
        _fitTicket=new(Guid.NewGuid().ToString("N"),Revision,RigVersion,ClosetToken,now+20000);
        return new JObject{["ok"]=true,["ticket"]=_fitTicket.Id};
    }
}
