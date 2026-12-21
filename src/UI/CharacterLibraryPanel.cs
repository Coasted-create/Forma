using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Forma;

public sealed partial class SculptWindow
{
    private string _collection="",_collectionName="";
    private readonly Dictionary<string,Vector3[]> _timelineScales=new(StringComparer.Ordinal);

    private void ProfileTools(SculptShape shape,string[] labels,float s)
    {
        if(ImGui.TreeNode(Loc.T("Collections")))
        {
            try
            {
                foreach(string label in labels)
                {
                    bool member=shape.Collections.Contains(label,StringComparer.OrdinalIgnoreCase);
                    if(ImGui.Checkbox(label+"##membership",ref member) && !Sculptor.InCollection(shape,label,member))
                        _message=Loc.T("Could not save this collection.");
                }
                ImGui.SetNextItemWidth(168*s);
                ImGui.InputTextWithHint("##newCollection",Loc.T("New collection"),ref _collectionName,40);
                ImGui.SameLine();
                ImGui.BeginDisabled(string.IsNullOrWhiteSpace(_collectionName));
                if(ImGui.Button(Loc.T("Add")+"##collection"))
                {
                    if(Sculptor.InCollection(shape,_collectionName,true))_collectionName="";
                    else _message=Loc.T("Could not save this collection.");
                }
                ImGui.EndDisabled();
            }
            finally{ImGui.TreePop();}
        }
        if(shape.Feature!=null)return;
        if(ImGui.TreeNode(Loc.T("Share character package")))
        {
            Wrapped(Theme.Muted,Loc.T("Includes layers, combined shape, tags and collection names. Check names before sharing. Pictures stay local."));
            if(ImGui.Button(Loc.T("Copy current version")))Copy(()=>CharacterPackage.Write(shape,false));
            if(shape.Versions.Count>0 && ImGui.Button(Loc.T("Copy with version history")))Copy(()=>CharacterPackage.Write(shape,true));
            Wrapped(Theme.Faint,Loc.T("Use Paste a shape to import as a separate profile."));
            ImGui.TreePop();
        }
        if(shape.Versions.Count==0 || !ImGui.TreeNode(Loc.T("Visual timeline")))return;
        try
        {
            float width=Math.Max(1,ImGui.GetContentRegionAvail().X);
            int cols=Math.Clamp((int)(width/(88*s)),1,6);
            float edge=Math.Max(1,(width-(cols-1)*ImGui.GetStyle().ItemSpacing.X)/cols);
            int i=0;
            foreach(var item in shape.Versions.Select(x=>FeatureLibrary.Older(shape,x)).Prepend(shape))
            {
                if(i++%cols!=0)ImGui.SameLine();
                ImGui.PushID(item.Revision);
                var p=ImGui.GetCursorScreenPos();
                var box=new Vector2(edge,edge+ImGui.GetFrameHeight());
                if(ImGui.InvisibleButton("##timeline",box))_compareVersion=item;
                var draw=ImGui.GetWindowDrawList();
                draw.AddRectFilled(p,p+box,Theme.U32(Theme.Card),5*s);
                if(_plugin.Pictures.Get(item) is { } img)draw.AddImage(img.Handle,p,p+new Vector2(edge));
                else
                {
                    // A tiny scale graph keeps older versions identifiable even without a photograph.
                    if(!_timelineScales.TryGetValue(item.Output,out var scales))
                    {
                        if(_timelineScales.Count>=48)_timelineScales.Clear();
                        var data=ShapeCodec.ParseObject(item.Output);
                        scales=data.Properties().Take(18).Select(x=>TransformValue.Read(x.Value).Size).ToArray();
                        _timelineScales[item.Output]=scales;
                    }
                    for(int j=0;j<Math.Min(18,scales.Length);j++)
                    {
                        float x=p.X+4*s+j*(edge-8*s)/18;
                        float level=Math.Clamp(scales[j].Length()/MathF.Sqrt(3),.25f,1.75f)/2;
                        draw.AddLine(new(x,p.Y+edge*.85f),new(x,p.Y+edge*(.85f-.7f*level)),Theme.U32(Theme.Accent),2*s);
                    }
                }
                draw.AddText(p+new Vector2(4*s,edge),Theme.U32(Theme.Text),"v"+item.Revision);
                if(_compareVersion?.Output==item.Output)draw.AddRect(p,p+box,Theme.U32(Theme.Accent),5*s);
                Tip(item.SavedUtc.ToLocalTime().ToString("g"));
                ImGui.PopID();
            }
            Wrapped(Theme.Faint,Loc.T("Select a version and hold A/B. Bars show control scales when no picture was saved."));
        }
        finally{ImGui.TreePop();}
    }
}
