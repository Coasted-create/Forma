using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Forma;

public sealed partial class SculptWindow
{
    private int _tailHandle;
    private bool TailSelected => _zone == "tail" || _zone == null && _selected != null && Sculptor.Tail?.Contains(_selected) == true;

    private static bool TailSearch(string search) => new[]
    {
        Loc.T("Tail shaping"), Loc.T("Length"), Loc.T("Thickness"), Loc.T("Fluffiness"),
        Loc.T("Curl radius"), Loc.T("Curl start"), Loc.T("Direction"), Loc.T("Tip bend"), Loc.T("Bend curve")
    }.Any(label => label.Contains(search, StringComparison.OrdinalIgnoreCase)) ||
        TailShape.Presets.Any(p => Loc.T(p.Label).Contains(search,StringComparison.OrdinalIgnoreCase));

    private void TailPanel(float s, bool header)
    {
        if (header && !ImGui.CollapsingHeader(Loc.T("Tail shaping"), ImGuiTreeNodeFlags.DefaultOpen)) return;
        if (Sculptor.Tail is not { } chain)
        {
            Wrapped(Theme.Muted, Loc.T("Tail shaping needs an unbranched chain with at least two joints."));
            return;
        }
        ImGui.PushID("tailPose");
        var doc = Sculptor.Document;
        var pose = Sculptor.Layer.Tail ?? TailShape.Neutral;
        var tip = Sculptor.TailMeshEnd;
        var solution = chain.Solve(pose,doc.TailTurnLimit,Sculptor.Layer.TailEnd);
        var maximum = chain.Capacity(doc.TailTurnLimit,tip);
        Wrapped(Theme.Accent,Loc.F("{0} joints · {1}° per joint · up to {2}°", chain.Reach(tip),doc.TailTurnLimit,maximum));
        if (tip != null) Wrapped(Theme.Faint,Loc.F("Mesh ends at {0}. All {1} joints are available in Precision.",Label(tip),chain.Joints.Length));
        if (!chain.Reference) Wrapped(Theme.Warn,Loc.T("Using the initial pose because rest axes are unavailable."));
        if (Modes.Has(Tools.Points | Tools.Surface))
        {
            Check(Loc.T("Bend on drag"),Prefs.BendTail,v => Prefs.BendTail=v);
            Tip(Loc.T("Move pulls the joint around its parent. Turn off to translate points."));
            if (ImGui.GetContentRegionAvail().X > 325*s) ImGui.SameLine();
            Check(Loc.T("Width only"),Prefs.RadialTail,v => Prefs.RadialTail=v);
            Tip(Loc.T("Keep segment length when scrolling, scaling or using Inflate and Shrink. Axis handles stay precise."));
        }
        if (Modes.Has(Tools.Points | Tools.Expert))
        {
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("##joint",_selected != null && chain.Contains(_selected) ? Label(_selected) : Loc.T("Select a joint")))
            {
                foreach (var b in chain.Joints)
                    if (ImGui.Selectable(Label(b.Name)+"##"+b.Name,_selected == b.Name)) Select(b.Name,false);
                ImGui.EndCombo();
            }
        }
        ImGui.BeginDisabled(!Sculptor.Editable || Sculptor.TailProtected);
        if (Sculptor.Layer.Tail != null && Sculptor.TailWeights != null && Sculptor.Layer.TailEnd != tip &&
            ImGui.SmallButton(Loc.T("Refit curl to current mesh")))
        {
            Sculptor.Checkpoint("Refit curl to current mesh");
            Sculptor.SetTail(pose);
        }
        bool locked = doc.TailBaseLocked;
        if (ImGui.Checkbox(Loc.T("Lock tail attachment"),ref locked))
        {
            Sculptor.Checkpoint("Lock tail attachment");
            doc.TailBaseLocked=locked;
            Sculptor.Changed();
        }
        Tip(Loc.T("Blocks moving the base. Rotations still bend the chain. Check for clipping in motion."));
        if (ImGui.GetContentRegionAvail().X > 480*s) ImGui.SameLine();
        ImGui.SetNextItemWidth(86*s);
        if (ImGui.BeginCombo("##turnLimit",$"±{doc.TailTurnLimit}°"))
        {
            foreach (int limit in new[] {45,60,90})
                if (ImGui.Selectable($"±{limit}°",doc.TailTurnLimit==limit) && limit != doc.TailTurnLimit)
                {
                    Sculptor.Checkpoint("Tail rotation limit");
                    doc.TailTurnLimit=limit;
                    Sculptor.Changed();
                }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        ImGui.TextColored(Theme.Muted,Loc.T("Tail rotation limit"));
        Tip(Loc.T("Applies to this document across all modes, layers and assistant edits."));
        if (Sculptor.TailProtected) Wrapped(Theme.Warn,Loc.T("Unmask the chain to change the whole tail."));
        ImGui.SetNextItemWidth(-1);
        var preset = TailShape.Presets.FirstOrDefault(x => x.Shape == pose);
        if (ImGui.BeginCombo("##tailPreset", preset.Label != null ? Loc.T(preset.Label) : Loc.T("Tail presets")))
        {
            foreach (var item in TailShape.Presets)
            {
                bool blocked = Math.Abs(chain.Solve(item.Shape,doc.TailTurnLimit,tip).AppliedCurl-item.Shape.CurlDeg) > .01f;
                ImGui.BeginDisabled(blocked);
                if (ImGui.Selectable(Loc.T(item.Label)+(blocked ? $"  ·  {item.Shape.CurlDeg:0}°" : ""), item.Shape == pose) && pose != item.Shape)
                {
                    Sculptor.Checkpoint("Tail presets");
                    Sculptor.SetTail(item.Shape);
                }
                ImGui.EndDisabled();
            }
            ImGui.EndCombo();
        }
        Tip(Loc.T("Replaces tail shaping on this layer. Manual joint edits and other layers are retained."));
        var left = ImGui.GetCursorPosX();
        var total = ImGui.GetContentRegionAvail().X;
        bool paired = total >= 490*s;
        float width = paired ? (total-18*s)*.5f : total;
        int row = 0;
        Row(Loc.T("Length"),pose.LengthPct,55,145,100,false,v => pose with { LengthPct=v });
        Row(Loc.T("Thickness"),pose.ThicknessPct,65,140,100,false,v => pose with { ThicknessPct=v });
        Row(Loc.T("Fluffiness"),pose.FluffPct,-30,30,0,false,v => pose with { FluffPct=v });
        Row(Loc.T("Curl"),pose.CurlDeg,-maximum,maximum,0,true,v => pose with { CurlDeg=v });
        Row(Loc.T("Curl radius"),pose.RadiusPct,70,130,100,false,v => pose with { RadiusPct=v });
        Row(Loc.T("Direction"),pose.DirectionDeg,-180,180,0,true,v => pose with { DirectionDeg=v });
        Row(Loc.T("Curl start"),pose.StartPct,0,100,0,false,v => pose with { StartPct=v });
        Row(Loc.T("Tip bend"),pose.TipDeg,-90,90,0,true,v => pose with { TipDeg=v });
        if (solution.Limited)
            Wrapped(Theme.Warn,Loc.F("Joint or scale limit reached. Distributed curl {0:0}° · tip {1:0}°.",solution.AppliedCurl,solution.AppliedTip));
        if (Config.ShowHints)
            Wrapped(Theme.Faint,Loc.T("0° bends up, ±90° sideways. Radius changes spacing along the curl. A later start leaves fewer joints."));
        if (ImGui.TreeNode(Loc.T("Bend curve")))
        {
            TailCurve(pose,s);
            ImGui.TreePop();
        }
        if (ImGui.SmallButton(Loc.T("Reset tail shaping")) && Sculptor.Layer.Tail != null)
        {
            Sculptor.Checkpoint("Reset tail shaping");
            Sculptor.SetTail(TailShape.Neutral);
        }
        ImGui.EndDisabled();
        Theme.Divider();
        ImGui.PopID();

        void Row(string label, float value, float min, float max, float neutral, bool degree, Func<float,TailShape> update)
        {
            ImGui.PushID(label);
            if (paired && row++ % 2 == 1) ImGui.SameLine(left+width+18*s);
            var x = ImGui.GetCursorPosX();
            float labelWidth = Math.Min(width*.41f,(paired ? 94 : 130)*s);
            ImGui.AlignTextToFramePadding();
            string display=label;
            while (display.Length > 4 && ImGui.CalcTextSize(display).X > labelWidth-6*s)
                display=display[..^2].TrimEnd() + "…";
            ImGui.TextUnformatted(display);
            if (display != label) Tip(label);
            ImGui.SameLine(x+labelWidth);
            ImGui.SetNextItemWidth(Math.Max(48*s,width-labelWidth-36*s));
            bool changed = ImGui.SliderFloat("##value",ref value,min,max,degree ? "%.1f°" : "%.1f %%",ImGuiSliderFlags.AlwaysClamp);
            if (ImGui.IsItemActivated() || changed) Sculptor.BeginGesture("Tail shaping");
            if (changed) Sculptor.SetTail(update(value));
            if (ImGui.IsItemDeactivated()) Sculptor.EndGesture();
            ImGui.SameLine();
            if (Icons.Button(FontAwesomeIcon.Undo,"reset") && value != neutral)
            {
                Sculptor.Checkpoint("Reset slider");
                Sculptor.SetTail(update(neutral));
            }
            Tip(Loc.T("Reset slider"));
            ImGui.PopID();
        }
    }

    private void TailCurve(TailShape pose, float s)
    {
        var path = pose.Spline ?? TailSpline.Straight;
        var box = new Vector2(Math.Max(96*s,ImGui.GetContentRegionAvail().X),156*s);
        var start=ImGui.GetCursorScreenPos();
        var mid=start+box*.5f;
        var extent=(box*.5f-new Vector2(12*s))*new Vector2(1,-1);
        Vector2 At(Vector2 v) => mid + v * extent;
        var draw=ImGui.GetWindowDrawList();
        ImGui.InvisibleButton("##tailPath",box);
        var mouse=ImGui.GetIO().MousePos;
        if (ImGui.IsItemActivated())
        {
            _tailHandle=0;
            float best=15*s;
            for (int i=1;i<=3;i++)
            {
                float distance=Vector2.Distance(At(path.Point(i)),mouse);
                if (distance<best) { best=distance; _tailHandle=i; }
            }
            if (_tailHandle!=0) Sculptor.BeginGesture("Bend curve");
        }
        if (_tailHandle!=0 && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left,1))
        {
            path=path.With(_tailHandle,Vector2.Clamp((mouse-mid)/extent,-Vector2.One,Vector2.One));
            Sculptor.SetTail(pose with { Spline=path });
        }
        if (ImGui.IsItemDeactivated() && _tailHandle!=0) { _tailHandle=0; Sculptor.EndGesture(); }
        draw.AddRectFilled(start,start+box,Theme.U32(Theme.Card),6*s);
        draw.AddLine(new(start.X,mid.Y),new(start.X+box.X,mid.Y),Theme.U32(Theme.Line));
        draw.AddLine(new(mid.X,start.Y),new(mid.X,start.Y+box.Y),Theme.U32(Theme.Line));
        for (int i=1;i<=3;i++)
            draw.AddLine(At(path.Point(i-1)),At(path.Point(i)),Theme.U32(Theme.Faint),s);
        var last=mid;
        for(int i=1;i<=48;i++)
        {
            var next=At(path.Sample(i/48f));
            draw.AddLine(last,next,Theme.U32(Theme.Accent),2*s);
            last=next;
        }
        for(int i=0;i<=3;i++)
        {
            var point=At(path.Point(i));
            draw.AddCircleFilled(point,6*s,Theme.U32(i==0 ? Theme.Muted : i==3 ? Theme.Gold : Theme.Accent));
            draw.AddCircle(point,8*s,Theme.U32(Theme.Bg),24,2*s);
        }
        Wrapped(Theme.Faint,Loc.T("Drag the two guides and gold tip. The grey base stays fixed. This curve adds bend to the current curl."));
        if (ImGui.SmallButton(Loc.T("Clear curve")) && pose.Spline != null)
        {
            Sculptor.Checkpoint("Clear curve");
            Sculptor.SetTail(pose with { Spline=null });
        }
    }
}
