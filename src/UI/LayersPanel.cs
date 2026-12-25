using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace Forma;

public sealed partial class SculptWindow
{
    private string _layerRename = "";
    private Guid _renamingLayer;
    private void LayersPanel()
    {
        var doc = Sculptor.Document;
        var current = doc.Current;
        var s = Theme.S;
        if (VariantControls()) return;
        Wrapped(Theme.Muted, Loc.T("The base profile stays read-only. Move, rotate and scale edits accumulate from bottom to top."));
        ImGui.Spacing();
        using (ImRaii.Disabled(doc.Layers.Count >= LayerDocument.Limit))
        {
            if (ImGui.Button(Loc.T("Add layer"))) { Sculptor.AddLayer(Loc.F("Layer {0}", doc.Layers.Count + 1)); return; }
            ImGui.SameLine();
            if (ImGui.Button(Loc.T("Duplicate"))) { Sculptor.AddLayer(current.Name + " " + Loc.T("Copy"), true); return; }
        }
        Tip(Loc.T("Copy the selected layer as a new independent layer."));
        Theme.Divider();
        for (int i = doc.Layers.Count - 1; i >= 0; i--)
        {
            var layer = doc.Layers[i];
            ImGui.PushID(layer.Id.ToString("N"));
            if (Icons.Button(layer.Visible ? FontAwesomeIcon.Eye : FontAwesomeIcon.EyeSlash, "visibility", layer.Visible ? Theme.Accent : Theme.Faint))
            {
                if (!layer.Visible && layer.VariantGroup is Guid group && doc.Layers.Count(x => x.VariantGroup == group) is >= 2 and <= 4)
                {
                    if (!Sculptor.ChooseVariation(layer)) _message = Loc.T("Check protected features and locked layers.");
                }
                else
                {
                    Sculptor.Checkpoint("Visibility");
                    layer.Visible = !layer.Visible;
                    Sculptor.Changed();
                }
            }
            Tip(Loc.T("Visibility"));
            ImGui.SameLine();
            if (Icons.Button(layer.Locked ? FontAwesomeIcon.Lock : FontAwesomeIcon.Unlock, "lock", layer.Locked ? Theme.Gold : Theme.Faint))
            {
                Sculptor.EvolveEnd(true);
                Sculptor.EndBlend();
                Sculptor.Checkpoint("Layer lock");
                layer.Locked = !layer.Locked;
                Sculptor.Changed();
            }
            Tip(Loc.T("Layer lock"));
            ImGui.SameLine();
            if (ImGui.Selectable(Short(layer.Name, 25) + "##select", current == layer, ImGuiSelectableFlags.None, new Vector2(0, ImGui.GetFrameHeight())))
                Sculptor.SelectLayer(layer.Id);
            Tip(layer.Name + "  ·  " + Loc.F("{0} bones", layer.Hand.Count) + "  ·  " + Loc.F("{0} sliders", layer.Sliders.Count));
            using (ImRaii.Disabled(layer.Locked))
            {
                ImGui.SetNextItemWidth(-1);
                var pct = layer.Strength * 100;
                var changed = ImGui.SliderFloat("##power", ref pct, 0, 100, "%.1f %%", ImGuiSliderFlags.AlwaysClamp);
                if (ImGui.IsItemActivated() || changed) Sculptor.BeginGesture("Layer strength");
                if (changed && float.IsFinite(pct)) { layer.Strength = pct / 100; Sculptor.Changed(); }
                if (ImGui.IsItemDeactivated()) Sculptor.EndGesture();
            }
            ImGui.PopID();
        }
        Icons.Text(FontAwesomeIcon.Lock, Theme.Faint);
        ImGui.SameLine();
        ImGui.TextColored(Theme.Faint, Loc.T("Customize+ base profile"));
        Icons.Section(Loc.T("Active layer"));
        current = doc.Current;
        if (AdaptiveFace.HasSliders(current))
        {
            bool adaptive = current.FaceWeightsV1 != null;
            bool adapt;
            using (ImRaii.Disabled(!Sculptor.Editable || Sculptor.FaceWeights == null))
                adapt = ImGui.SmallButton(adaptive ? Loc.T("Recalibrate face") : Loc.T("Upgrade to adaptive face"));
            if (adapt)
            {
                // Success replaces the document. Leave the UI scope before discarding its old layers.
                if (Sculptor.AdaptCurrentFace()) return;
                _message = Loc.T("No safe change. Check masks, strength and mesh weights.");
            }
            Tip(Loc.T("Use this face mesh to adjust slider movement and scale. Undo restores the previous response."));
            if (Sculptor.FaceWeights == null) Wrapped(Theme.Muted, Loc.T("Waiting for face mesh weights."));
        }
        if (Sculptor.IsAssistantLayer(current) && !Sculptor.AssistantManaged(current))
        {
            using (ImRaii.Disabled(current.Locked))
            {
                if (ImGui.SmallButton(Loc.T("Allow assistant to refine this layer")))
                    _message = Sculptor.AllowAssistantRefinement(current.Id) ? Loc.T("Layer enabled for refinement.") : Loc.T("This layer cannot be refined.");
            }
        }
        if (_renamingLayer != current.Id) { _renamingLayer = current.Id; _layerRename = current.Name; }
        int index = doc.Layers.IndexOf(current);
        using (ImRaii.Disabled(current.Locked))
        {
            var renameWidth = ImGui.CalcTextSize(Loc.T("Rename")).X + ImGui.GetStyle().FramePadding.X * 2 + ImGui.GetStyle().ItemSpacing.X;
            ImGui.SetNextItemWidth(MathF.Max(90 * s, ImGui.GetContentRegionAvail().X - renameWidth));
            ImGui.InputText("##newLayerName", ref _layerRename, 72);
            ImGui.SameLine();
            if (ImGui.Button(Loc.T("Rename") + "##layer"))
            {
                Sculptor.Checkpoint("Rename layer");
                current.Name = ShapeCodec.CleanName(_layerRename);
                Sculptor.Changed();
            }
            Reorder(1, FontAwesomeIcon.ArrowUp);
            ImGui.SameLine();
            Reorder(-1, FontAwesomeIcon.ArrowDown);
            ImGui.SameLine();
            if (ImGui.Button(Loc.T("Reset layer"))) Sculptor.ResetLayer();
            ImGui.SameLine();
            using (ImRaii.Disabled(doc.Layers.Count <= 1))
                if (Icons.Button(FontAwesomeIcon.Trash, "removeLayer", Theme.Bad)) ImGui.OpenPopup("##removeLayer");
            if (ImGui.BeginPopup("##removeLayer"))
            {
                ImGui.TextUnformatted(current.Name);
                if (ImGui.Button(Loc.T("Delete layer")))
                {
                    Sculptor.Checkpoint("Delete layer");
                    if (doc.Remove(current.Id)) Sculptor.Changed();
                    ImGui.CloseCurrentPopup();
                }
                ImGui.EndPopup();
            }
        }
        if (Sculptor.HasChanges)
        {
            using (ImRaii.Disabled(doc.Layers.Any(l => l.Locked)))
                if (ImGui.SmallButton(Loc.T("Start over"))) Sculptor.ResetAll();
            Tip(Loc.T("Reset all layers. This can be undone."));
        }
        void Reorder(int delta, FontAwesomeIcon icon)
        {
            var to = index + delta;
            using var disabled = ImRaii.Disabled(to < 0 || to >= doc.Layers.Count || doc.Layers[to].Locked);
            if (Icons.Button(icon, "move" + delta))
            {
                Sculptor.Checkpoint("Reorder layers");
                if (doc.Move(current.Id, delta)) Sculptor.Changed();
            }
        }
    }

    private void HistoryPanel()
    {
        var steps = Sculptor.History;
        Wrapped(Theme.Muted, Loc.T("Choose an edit to return to the state just before it. Redo moves forward again."));
        if (steps.Count == 0) ImGui.TextColored(Theme.Faint, Loc.T("No edits yet."));
        for (var i = steps.Count - 1; i >= 0; i--)
        {
            var step = steps[i];
            ImGui.TextColored(Theme.Faint, step.Utc.ToLocalTime().ToString("HH:mm:ss"));
            ImGui.SameLine();
            if (ImGui.Selectable(Loc.T(step.Label) + "##step" + i))
            {
                Sculptor.Undo(steps.Count - i);
                break;
            }
        }
        Icons.Section(Loc.T("Automatic backups"));
        foreach (var entry in Sculptor.Library.History)
        {
            if (ImGui.Selectable(entry.Utc.ToLocalTime().ToString("g") + "  ·  " + Loc.T("Restore") + "##backup" + entry.Utc.Ticks))
            {
                Sculptor.Checkpoint("Restore backup");
                Sculptor.Restore(entry.Document);
                break;
            }
        }
        if (Sculptor.Library.History.Count == 0) Wrapped(Theme.Faint, Loc.T("Backups are kept when you save, stop or edit for three minutes."));
    }
}
