using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Forma;

public sealed partial class Sculptor
{
    internal bool ChooseVariation(EditLayer choice)
    {
        if (!Active || _closet != null || Paused || ShowOriginal || Compare != null || InGesture || choice.VariantGroup is not { } id ||
            id == Guid.Empty || !Document.Layers.Contains(choice)) return false;
        var options = Document.Layers.Where(x => x.VariantGroup == id).ToArray();
        if (options.Length is < 2 or > 4 || options.Any(x => x.Locked) ||
            options.Where(x => x.Visible != (x == choice)).Any(x => EvaluateLayer(x).Properties().Any(p => Locked.Contains(p.Name)))) return false;
        if (choice.Visible && options.Count(x => x.Visible) == 1) { SelectLayer(choice.Id); return true; }
        FinishVariation();
        Checkpoint("Choose variation");
        foreach (var x in options) x.Visible = x == choice;
        Document.Selected = choice.Id;
        Changed();
        return true;
    }

    internal void ProtectFeature(string area, bool protect)
    {
        if (!Active || Paused || InGesture || ShowOriginal || Compare != null) return;
        var changed = Live.Keys.Where(n => AnatomyGroups.GroupOf(n) == area && Locked.Contains(n) != protect).ToArray();
        if (changed.Length == 0 || protect && changed.Length + Locked.Count > 4096) return;
        Checkpoint("Feature protection");
        if (protect) Locked.UnionWith(changed); else Locked.ExceptWith(changed);
        Changed();
    }
}

public sealed partial class SculptWindow
{
    private static readonly string[] Styles = ["Cute", "Alluring", "Elegant", "Mature", "Natural", "Doll-like"];
    private void StyleAndProtection()
    {
        if (!ImGui.CollapsingHeader(Loc.T("Style and protected features"))) return;
        Wrapped(Theme.Muted, Loc.T("The connected assistant can read your style. Combine suggestions or type your own."));
        var text = Config.AssistantStyle;
        var width = Math.Max(1, (ImGui.GetContentRegionAvail().X - 8 * Theme.S) / 3);
        for (int i = 0; i < Styles.Length; i++)
        {
            if (i % 3 != 0) ImGui.SameLine(0, 4 * Theme.S);
            var selection = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            var active = selection.Contains(Styles[i], StringComparer.OrdinalIgnoreCase);
            if (Theme.Button(Loc.T(Styles[i]), new Vector2(width, ImGui.GetFrameHeight()),
                active ? Theme.Kind.Primary : Theme.Kind.Secondary, id: "##style" + i))
            {
                if (active) selection.RemoveAll(x => x.Equals(Styles[i], StringComparison.OrdinalIgnoreCase));
                else selection.Add(Styles[i]);
                text = Config.AssistantStyle = Configuration.CleanStyle(string.Join(", ", selection));
                _plugin.SaveConfig();
            }
        }
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##style", Loc.T("Custom style"), ref text, 160))
            Config.AssistantStyle = Configuration.CleanStyle(text);
        if (ImGui.IsItemDeactivatedAfterEdit()) _plugin.SaveConfig();
        Icons.Section(Loc.T("Protected features"));
        Wrapped(Theme.Faint, Loc.T("These masks also affect manual tools. Clearing a group removes its individual masks."));
        foreach (var group in ModeSettings.DefaultGroups)
        {
            var names = Sculptor.Live.Keys.Where(n => AnatomyGroups.GroupOf(n) == group).ToArray();
            if (names.Length == 0) continue;
            var count = names.Count(Sculptor.Locked.Contains);
            var on = count == names.Length;
            if (ImGui.Checkbox($"{GroupLabel(group)}  {count}/{names.Length}##protect{group}", ref on)) Sculptor.ProtectFeature(group, on);
        }
    }

    private bool VariantControls()
    {
        foreach (var group in Sculptor.Document.Layers.Where(x => x.VariantGroup.HasValue).GroupBy(x => x.VariantGroup))
        {
            var items = group.ToArray();
            if (items.Length is < 2 or > 4) continue;
            Icons.Section(Loc.T("Compare variations"));
            ImGui.BeginDisabled(items.Any(x => x.Locked));
            foreach (var item in items)
            {
                if (Theme.Button(Short(item.Name, 42), new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), ImGui.GetFrameHeight()),
                    item.Visible ? Theme.Kind.Primary : Theme.Kind.Secondary, id: "##compare" + item.Id))
                {
                    if (!Sculptor.ChooseVariation(item)) _message = Loc.T("Check protected features and locked layers.");
                    ImGui.EndDisabled();
                    return true;
                }
            }
            ImGui.EndDisabled();
        }
        return false;
    }
}
