using Dalamud.Bindings.ImGui;

namespace Forma;

public sealed partial class SculptWindow
{
    private string _groupName = "", _groupSearch = "", _focusedName = "";
    private readonly HashSet<string> _groupDraft = new(StringComparer.Ordinal);
    private bool _joinGroup;

    private void ReleaseGroup()
    {
        Prefs.FocusGroup = null;
        _focusedName = "";
        _joinGroup = false;
        _surfacePick = null;
    }

    private void FocusGroup(BoneGroup group, HashSet<string> active)
    {
        if (active.Count == 0) return;
        _isolated = _surfacePick = null;
        _focusedName = group.Name;
        Prefs.FocusGroup = active;
        Select(active.First(), false);
        if (Modes.Has(Tools.Multi)) _selection.UnionWith(active);
    }

    private void BoneGroupsPanel(Dictionary<string, LiveBone> bones, float s)
    {
        if (!ImGui.CollapsingHeader(Loc.T("Custom bone groups"))) return;
        ImGui.PushID("boneGroups");
        if (Config.ShowHints)
            Wrapped(Theme.Muted, Loc.T("Save points or search the skeleton. Focus limits viewport tools to visible members on this rig. Symmetry still applies."));
        foreach (var group in Config.BoneGroups.ToArray())
        {
            ImGui.PushID(group.Name);
            var active = group.Available(bones, Prefs);
            ImGui.BeginDisabled(active.Count == 0);
            if (ImGui.SmallButton(Loc.T("Focus"))) FocusGroup(group, active);
            ImGui.EndDisabled();
            ImGui.SameLine();
            if (ImGui.SmallButton(Loc.T("Edit")))
            {
                _groupName = group.Name;
                _groupDraft.Clear();
                _groupDraft.UnionWith(group.Bones);
            }
            ImGui.SameLine();
            if (ImGui.SmallButton(Loc.T("Delete"))) ImGui.OpenPopup("##removeGroup");
            if (ImGui.BeginPopup("##removeGroup"))
            {
                ImGui.TextUnformatted(group.Name);
                if (ImGui.Button(Loc.T("Delete group")))
                {
                    if (_focusedName == group.Name) ReleaseGroup();
                    Config.BoneGroups.Remove(group);
                    _plugin.SaveConfig();
                    ImGui.CloseCurrentPopup();
                }
                ImGui.EndPopup();
            }
            Wrapped(active.Count == group.Bones.Length ? Theme.Text : Theme.Warn,
                group.Name + "  ·  " + Loc.F("{0} of {1} available", active.Count, group.Bones.Length));
            ImGui.PopID();
        }
        Theme.Divider();
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##newGroup", Loc.T("Group name"), ref _groupName, 48);
        var title = BoneGroup.Title(_groupName);
        var existing = Config.BoneGroups.FindIndex(g => string.Equals(g.Name, title, StringComparison.OrdinalIgnoreCase));
        ImGui.BeginDisabled(_selected == null);
        if (ImGui.SmallButton(Loc.T("Add selection"))) _groupDraft.UnionWith(_selection.Where(n => n != "n_root"));
        if (ImGui.SmallButton(Loc.T("Add feature")) && _selected != null)
            _groupDraft.UnionWith(bones.Keys.Where(n => n != "n_root" && HighlightRegion.IsolatedMatch(_selected, n)));
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.SmallButton(Loc.T("Add mirrors")))
            foreach (var name in _groupDraft.ToArray())
                if (SculptBones.MirrorOf(name) is { } twin && bones.ContainsKey(twin)) _groupDraft.Add(twin);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##groupFilter", Loc.T("Find a bone or region"), ref _groupSearch, 96);
        ImGui.BeginChild("##members", new(0, 155 * s), true, ImGuiWindowFlags.HorizontalScrollbar);
        foreach (var name in _groupDraft.Union(bones.Keys).Where(n => n != "n_root" && (n.Contains(_groupSearch, StringComparison.OrdinalIgnoreCase)
            || Label(n).Contains(_groupSearch, StringComparison.OrdinalIgnoreCase) || RegionTitle(n).Contains(_groupSearch, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(_groupDraft.Contains).ThenBy(n => n).ToList())
        {
            bool member = _groupDraft.Contains(name);
            if (ImGui.Checkbox((bones.ContainsKey(name) ? Label(name) : Loc.T("Missing")) + " · " + name + "##member", ref member))
            {
                if (member) _groupDraft.Add(name);
                else _groupDraft.Remove(name);
            }
        }
        ImGui.EndChild();
        var full = existing < 0 && Config.BoneGroups.Count >= BoneGroup.Limit;
        Wrapped(full || _groupDraft.Count > BoneGroup.MaxMembers ? Theme.Warn : Theme.Muted,
            Loc.F("{0} of {1} bones", _groupDraft.Count, BoneGroup.MaxMembers) + "   ·   " +
            Loc.F("{0} of {1} groups", Config.BoneGroups.Count, BoneGroup.Limit));
        ImGui.BeginDisabled(full || title.Length == 0 || _groupDraft.Count is 0 or > BoneGroup.MaxMembers);
        if (ImGui.SmallButton(existing < 0 ? Loc.T("Save group") : Loc.T("Replace group")))
        {
            var group = new BoneGroup(title, _groupDraft.Order().ToArray());
            if (existing < 0) Config.BoneGroups.Add(group);
            else
            {
                if (_focusedName == Config.BoneGroups[existing].Name) ReleaseGroup();
                Config.BoneGroups[existing] = group;
            }
            _plugin.SaveConfig();
            _groupDraft.Clear();
            _groupName = "";
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.SmallButton(Loc.T("Clear draft"))) { _groupDraft.Clear(); _groupName = _groupSearch = ""; }
        ImGui.PopID();
    }
}
