using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Forma;

public sealed partial class SculptWindow
{
    private string _sliderSearch = "";
    private TransformValue? _copied;
    private bool _additionalOnly;
    private bool _revealTree;

    private static string RegionTitle(string name) => name switch
    {
        "j_kosi" => Loc.T("Hips"),
        "j_sebo_a" => Loc.T("Waist"),
        "j_sebo_b" => Loc.T("Rib cage"),
        "j_sebo_c" => Loc.T("Upper body"),
        "j_kao" => Loc.T("Head"),
        "j_f_uhana" or "j_f_memoto" => Loc.T("Nose bridge"),
        "j_f_eye_l" => Loc.T("Left eye"),
        "j_f_eye_r" => Loc.T("Right eye"),
        "j_f_eyepuru_l" => Loc.T("Left iris"),
        "j_f_eyepuru_r" => Loc.T("Right iris"),
        "j_f_hoho_l" => Loc.T("Left cheek"),
        "j_f_hoho_r" => Loc.T("Right cheek"),
        "j_f_mmayu_l" => Loc.T("Left eyebrow"),
        "j_f_mmayu_r" => Loc.T("Right eyebrow"),
        _ when AnatomyGroups.IsFeature(name) => Label(name),
        "j_kubi" => Loc.T("Neck"),
        "j_te_l" or "j_te_r" => Loc.T("Hands"),
        "j_asi_a_l" or "j_asi_a_r" => Loc.T("Thighs"),
        "j_asi_b_l" or "j_asi_b_r" => Loc.T("Knees"),
        "j_asi_c_l" or "j_asi_c_r" => Loc.T("Calves"),
        "n_hhiji_l" or "n_hhiji_r" => Loc.T("Elbows"),
        "n_hte_l" or "n_hte_r" => Loc.T("Wrists"),
        "j_sako_l" or "j_sako_r" or "n_hkata_l" or "n_hkata_r" => Loc.T("Shoulders"),
        "j_asi_e_l" or "j_asi_e_r" => Loc.T("Toes"),
        "j_ude_a_l" or "j_ude_a_r" => Loc.T("Upper arms"),
        "j_ude_b_l" or "j_ude_b_r" => Loc.T("Forearms"),
        _ => GroupLabel(GroupOf(name))
    };
    private void Check(string label, bool value, Action<bool> apply)
    {
        if (ImGui.Checkbox(label, ref value)) { apply(value); _plugin.SaveConfig(); }
    }
    private void Number(string label, float value, float min, float max, string format, Action<float> apply)
    {
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.SetNextItemWidth(Math.Clamp(width * .48f, 90 * Theme.S, 240 * Theme.S));
        if (ImGui.SliderFloat(label, ref value, min, max, format, ImGuiSliderFlags.AlwaysClamp) && float.IsFinite(value)) apply(value);
        if (ImGui.IsItemDeactivatedAfterEdit()) _plugin.SaveConfig();
    }
    private void Choice<T>(string id, T value, Action<T> apply) where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        int cols = values.Length > 3 ? 3 : values.Length;
        var width = (ImGui.GetContentRegionAvail().X - (cols - 1) * 4 * Theme.S) / cols;
        for (var i = 0; i < values.Length; i++)
        {
            if (i % cols != 0) ImGui.SameLine(0, 4 * Theme.S);
            var active = values[i].Equals(value);
            if (Theme.Button(Loc.Name(values[i]), new Vector2(width, ImGui.GetFrameHeight()), active ? Theme.Kind.Primary : Theme.Kind.Secondary, id: "##" + id + i))
            {
                apply(values[i]);
                _plugin.SaveConfig();
            }
        }
    }
    private void ToolsPanel(Dictionary<string, LiveBone> bones, float s)
    {
        if (Modes.Mode == EditorMode.Custom) CustomTools();
        var points = Modes.Has(Tools.Points);
        var brush = Modes.Has(Tools.Brush);
        if (Modes.Has(Tools.Surface) || points || Modes.Has(Tools.Gizmo))
        {
            if (brush)
            {
                Choice("brush", Prefs.Brush, v => Prefs.Brush = v);
                Choice("reach", Prefs.Reach, v => Prefs.Reach = v);
                if (Config.ShowHints) Wrapped(Theme.Faint, Loc.T("Connected follows nearby joints. Feature keeps lips and lids separate. Radius crosses boundaries."));
                Number(Loc.T("Radius"), Prefs.Radius * 1000, 2, 400, "%.0f mm", v => Prefs.Radius = v / 1000);
                Number(Loc.T("Strength"), Prefs.Strength * 100, 1, 100, "%.0f %%", v => Prefs.Strength = v / 100);
                Number(Loc.T("Smoothing"), Prefs.Smoothing * 100, 0, 100, "%.0f %%", v => Prefs.Smoothing = v / 100);
                Tip(Loc.T("Soften brush edges and stabilize weight changes during a stroke."));
                Number(Loc.T("Hardness"), Prefs.Hardness * 100, 0, 100, "%.0f %%", v => Prefs.Hardness = v / 100);
            }
            else Choice("operation", Prefs.Operation, v => Prefs.Operation = v);
            if (Modes.Has(Tools.Gizmo) || Modes.Has(Tools.Expert))
            {
                Choice("space", Prefs.Space, v => Prefs.Space = v);
                LockAxes();
            }
            if (Modes.Has(Tools.Smart) && !brush)
            {
                if (Modes.Mode != EditorMode.Custom) Check("Smart Sculpting", Prefs.Smart, v => Prefs.Smart = v);
                if (Prefs.Smart) Number(Loc.T("Neighbors"), Prefs.Spread * 100, 0, 100, "%.0f %%", v => Prefs.Spread = v / 100);
            }
            if (Modes.Has(Tools.Multi))
            {
                Check(Loc.T("Multiple selection"), Prefs.MultiSelect, v => Prefs.MultiSelect = v);
                Tip(Loc.F("Add points with {0} + click.", Config.Bindings[EditorAction.AddSelection]));
            }
            if (Config.ShowHints && Modes.Has(Tools.Surface))
                Wrapped(Theme.Faint, Loc.F("{0} + drag for depth · {1} for fine adjustment", Config.Bindings[EditorAction.Depth], Config.Bindings[EditorAction.Fine]));
        }
        if (Modes.Has(Tools.Surface) && (_surface.Problem.Length > 0 || !Sculptor.ByRestPose))
            Wrapped(Theme.Warn, !Sculptor.ByRestPose ? Loc.T("Rest pose mismatch. Using anatomical points.") : _surface.Problem);
        if (Prefs.FocusGroup != null)
        {
            Wrapped(Theme.Accent, Loc.T("Group focus") + " · " + _focusedName);
            if (!brush && !Modes.Has(Tools.Multi)) ImGui.Checkbox(Loc.T("Transform together"), ref _joinGroup);
            if (ImGui.SmallButton(Loc.T("Release group"))) ReleaseGroup();
        }
        if (_isolated != null)
        {
            Wrapped(Theme.Accent, Loc.T("Isolated surface") + " · " + (FeatureLabel.For(_isolated) ?? RegionTitle(_isolated)));
            if (ImGui.SmallButton(Loc.T("Release isolation"))) _isolated = _surfacePick = null;
        }
        if (_selected != null && bones.TryGetValue(_selected, out var selected))
        {
            Icons.Section(RegionTitle(_selected) + (_selection.Count > 1 ? "  ·  " + _selection.Count : ""));
            if (Modes.Has(Tools.Expert)) Wrapped(Theme.Muted, Label(_selected) + "   ·   " + _selected);
            ImGui.BeginDisabled(!_plugin.CameraAllowed);
            if (ImGui.SmallButton(Loc.T("Focus area") + "##current")) FocusOn(GroupOf(_selected), bones, true);
            ImGui.EndDisabled();
            ImGui.SameLine();
            if (ImGui.SmallButton((Sculptor.Locked.Contains(_selected) ? Loc.T("Unmask") : Loc.T("Mask")) + "##current"))
            {
                var on = !Sculptor.Locked.Contains(_selected);
                Sculptor.Checkpoint("Mask");
                foreach (var name in ActiveNames()) Sculptor.SetLocked(name, on);
            }
            ImGui.SameLine();
            if (ImGui.SmallButton(Loc.T("Clear selection")))
            {
                _selection.Clear();
                _selected = _isolated = _zone = _zoneOfPart = null;
            }
            if (_selected != null)
            {
                ImGui.BeginDisabled(!Sculptor.CanChange(selected.Name));
                if (Modes.Has(Tools.Expert)) ExpertNumbers(selected);
                if (points || Modes.Has(Tools.Expert)) DrawNudge(selected, bones, s);
                if (ImGui.SmallButton(Loc.T("Reset part") + "##manual"))
                {
                    Sculptor.Checkpoint("Reset part");
                    foreach (var name in ActiveNames()) Sculptor.ResetBone(name);
                }
                ImGui.EndDisabled();
                if (_isolated == null && Modes.Has(Tools.Surface) && Modes.Mode is EditorMode.Direct or EditorMode.Sculpt)
                {
                    if (ImGui.GetItemRectSize().X + ImGui.CalcTextSize(Loc.T("Isolate surface")).X + 40 * s < ImGui.GetContentRegionAvail().X)
                        ImGui.SameLine();
                    if (ImGui.SmallButton(Loc.T("Isolate surface"))) { _isolated = selected.Name; _surfacePick = null; }
                    Tip(Loc.T("Restrict surface picks and brush neighbors to this feature. Mirroring still applies."));
                }
                if (Sculptor.AtLimit(_selected)) Wrapped(Theme.Warn, Loc.T("Natural limit reached."));
            }
        }
        if (TailSelected && (!Modes.Has(Tools.Sliders) || Modes.Has(Tools.Surface | Tools.Points | Tools.Expert)))
            TailPanel(s, true);
        if (Modes.Has(Tools.Expert)) BoneTree(bones, s);
        if (points)
        {
            if (ImGui.CollapsingHeader(Loc.T("Control point filters"), Modes.Mode == EditorMode.Points ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None))
                DrawDotFilter(bones, s);
        }
        else if (!Modes.Has(Tools.Sliders) && ImGui.CollapsingHeader(Loc.T("Anatomy")))
        {
            DrawMap(bones, s);
            if (_zone == "face" && ShownGroups.Count > 1)
            {
                if (Config.ShowHints) Wrapped(Theme.Muted, Loc.T("Hover over a feature to see what you can move."));
            }
            else if (_zone != null && ShownGroups.Contains(_zone)) PickRegion(_zone, bones);
        }
        if (Modes.Has(Tools.Sliders)) SliderPanel(bones, s);
        else if (_zone != null && !brush && ImGui.CollapsingHeader(Loc.T("Area sliders")))
            SliderRows(bones, Sculptor.Sliders.Where(x => Sculptor.ZoneOf(x.Key) == _zone), s);
        if (Modes.Mode == EditorMode.Direct && _selected is { } featureName && AnatomyGroups.IsFeature(featureName) &&
            bones.TryGetValue(featureName, out var feature) && new SurfaceFilter(Prefs).Allows(featureName))
            FaceAdjustment(feature, bones, s);
        if (brush || Sculptor.Locked.Count > 0)
        {
            Icons.Section(Loc.F("{0} masks", Sculptor.Locked.Count));
            if (Sculptor.Locked.Count != 0 && ImGui.SmallButton(Loc.T("Unlock all")))
            {
                Sculptor.Checkpoint("Unmask");
                Sculptor.Locked.Clear();
                Sculptor.Changed();
            }
            foreach (var name in Sculptor.Locked.ToArray())
                if (ImGui.Selectable((Modes.Has(Tools.Expert) ? Label(name) : RegionTitle(name)) + "##unmask" + name))
                {
                    Sculptor.Checkpoint("Unmask");
                    Sculptor.Locked.Remove(name);
                    Sculptor.Changed();
                }
        }
        if (Modes.Has(Tools.Surface) || points || Modes.Has(Tools.Gizmo)) BoneGroupsPanel(bones, s);
        if (ImGui.CollapsingHeader(Loc.T("Tool settings")))
        {
            Number(Loc.T("Sensitivity"), Prefs.Sensitivity, .1f, 3, "%.2f ×", v => Prefs.Sensitivity = v);
            CommonSettings();
            SymmetryPanel();
        }
        if (Config.AlwaysShowCamera && _plugin.CameraAllowed) DrawCameraControls(bones, s);
    }

    private void FaceAdjustment(LiveBone feature, Dictionary<string, LiveBone> bones, float s)
    {
        if (!ImGui.CollapsingHeader(Loc.T("Fine adjustment") + "##direct", ImGuiTreeNodeFlags.DefaultOpen)) return;
        // A small feature can be hard to hit on the model, particularly on a
        // closed eyelid or a lip seam. Offer the available, visible controls here.
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##faceDetail", RegionTitle(feature.Name)))
        {
            var group = GroupOf(feature.Name);
            var filter = new SurfaceFilter(Prefs);
            foreach (var name in bones.Keys.Where(n => GroupOf(n) == group && filter.Allows(n)).OrderBy(RegionTitle))
                if (ImGui.Selectable(RegionTitle(name) + "##detail" + name, name == feature.Name))
                {
                    Select(name, false);
                    feature = bones[name];
                }
            ImGui.EndCombo();
        }
        ImGui.BeginDisabled(!Sculptor.CanChange(feature.Name));
        DrawNudge(feature, bones, s);
        var width = (ImGui.GetContentRegionAvail().X - 4 * s) / 2;
        if (Theme.Button(Loc.T("Toward camera"), new Vector2(width, ImGui.GetFrameHeight())))
            NudgeSelection(feature, Vector2.Zero, -1);
        ImGui.SameLine(0, 4 * s);
        if (Theme.Button(Loc.T("Away from camera"), new Vector2(width, ImGui.GetFrameHeight())))
            NudgeSelection(feature, Vector2.Zero, 1);
        ImGui.EndDisabled();
    }

    private IEnumerable<string> ActiveNames() => Modes.Has(Tools.Multi) ? _selection : _selected == null ? [] : [_selected];
    private void PickRegion(string zone, Dictionary<string, LiveBone> bones)
    {
        var choices = bones.Keys.Where(b => GroupOf(b) == zone).ToArray();
        if (choices.Length == 0) { Wrapped(Theme.Faint, Loc.T("No matching bones.")); return; }
        var best = choices.FirstOrDefault(b => b is "j_kosi" or "j_f_hana" or "j_ude_a_l" or "j_asi_a_l" or "j_mune_l") ?? choices[0];
        if (ImGui.SmallButton(Loc.T("Select area") + " · " + GroupLabel(zone))) Select(best, false);
    }
    private void CommonSettings()
    {
        Check(Loc.T("Both sides together"), Sculptor.Symmetry, v => Sculptor.Symmetry = v);
        Check(Loc.T("Keep it natural"), Config.Natural, v => { Config.Natural = v; Sculptor.Changed(); });
    }
    private void SymmetryPanel()
    {
        if (!Sculptor.Symmetry || !ImGui.TreeNode(Loc.T("Mirror by region"))) return;
        foreach (var group in FaceGroups.Concat(BodyGroups).Concat(OtherGroups))
        {
            var on = !Config.AsymmetricRegions.Contains(group);
            Check(GroupLabel(group) + "##mirror" + group, on, v => { if (v) Config.AsymmetricRegions.Remove(group); else Config.AsymmetricRegions.Add(group); });
        }
        ImGui.TreePop();
    }
    private void CustomTools()
    {
        if (!ImGui.CollapsingHeader(Loc.T("Choose tools"), ImGuiTreeNodeFlags.DefaultOpen)) return;
        int n = 0;
        foreach (var flag in new[] { Tools.Surface, Tools.Points, Tools.Gizmo, Tools.Brush, Tools.Sliders, Tools.Expert, Tools.Smart })
        {
            if ((n++ % 2) == 1) ImGui.SameLine(ImGui.GetWindowWidth() * .51f);
            var title = flag switch
            {
                Tools.Gizmo => Loc.T("Axes and rings"),
                Tools.Surface => Loc.T("Surface"),
                Tools.Expert => Loc.T("Hierarchy"),
                Tools.Smart => "Smart Sculpting",
                _ => Loc.Name(flag)
            };
            Check(title + "##custom", Prefs.Custom.HasFlag(flag), v =>
            {
                Prefs.Custom = v ? Prefs.Custom | flag : Prefs.Custom & ~flag;
                if (v && flag is Tools.Brush or Tools.Smart) Prefs.Custom |= Tools.Surface;
                if (flag == Tools.Smart)
                {
                    Prefs.Smart = v;
                    if (v) Prefs.Custom &= ~Tools.Brush;
                }
                if (flag == Tools.Brush && v) Prefs.Custom &= ~Tools.Smart;
                if (!v && flag == Tools.Surface) Prefs.Custom &= ~(Tools.Brush | Tools.Smart);
            });
        }
        if (Prefs.Custom.HasFlag(Tools.Sliders))
            Check(Loc.T("Only facial sliders"), Prefs.FaceSlidersOnly, v => Prefs.FaceSlidersOnly = v);
        if ((Prefs.Custom & (Tools.Points | Tools.Gizmo | Tools.Surface | Tools.Sliders | Tools.Expert)) == 0) Wrapped(Theme.Warn, Loc.T("Choose at least one tool."));
        Theme.Divider();
    }
    private void LockAxes()
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, Loc.T("Lock axes"));
        for (int i = 0; i < 3; i++)
        {
            ImGui.SameLine();
            var flag = 1 << i;
            ImGui.PushStyleColor(ImGuiCol.Text, AxisColours[i]);
            Check("XYZ"[i] + "##axis" + i, (Prefs.LockedAxes & flag) != 0, v => Prefs.LockedAxes = v ? Prefs.LockedAxes | flag : Prefs.LockedAxes & ~flag);
            ImGui.PopStyleColor();
        }
    }

    private void ExpertNumbers(LiveBone bone)
    {
        var (move, rawTurn, size) = Sculptor.Get(bone.Name);
        static Vector3 SwapXY(Vector3 v) => new(v.Y, v.X, v.Z);
        var turn = SwapXY(rawTurn);
        var mm = move * 1000;
        ImGui.TextColored(Theme.Muted, Loc.T("Layer values · local X / Y / Z"));
        ImGui.BeginDisabled(Sculptor.BasePinned(bone.Name) ||
            Sculptor.Tail?.Contains(bone.Name) == true && !Sculptor.CanBend(bone.Name));
        Numeric(Loc.T("Move (mm)"), ref mm, .05f, -1000, 1000);
        ImGui.EndDisabled();
        var cap = Sculptor.TailLimit(bone.Name);
        ImGui.BeginDisabled(cap != null && !Sculptor.CanBend(bone.Name));
        Numeric(Loc.T("Rotation (°)"), ref turn, .1f, -(cap ?? 180), cap ?? 180);
        ImGui.EndDisabled();
        Numeric(Loc.T("Scale"), ref size, .002f, .05f, 6);
        if (ImGui.SmallButton(Loc.T("Copy transform"))) _copied = new(move, rawTurn, size);
        ImGui.SameLine();
        ImGui.BeginDisabled(!_copied.HasValue);
        if (ImGui.SmallButton(Loc.T("Paste transform")) && _copied is { } copied)
        {
            Sculptor.Checkpoint("Paste transform");
            Sculptor.ApplyNumbers(bone, copied, ActiveNames(), Prefs.LockedAxes, true);
        }
        ImGui.EndDisabled();
        if (ImGui.TreeNode(Loc.T("Combined Customize+ values")))
        {
            var result = TransformValue.Read(Sculptor.Compose()[bone.Name]);
            foreach (var (label, v) in new[] { (Loc.T("Move (mm)"), result.Move * 1000), (Loc.T("Rotation (°)"), SwapXY(result.Turn)), (Loc.T("Scale"), result.Size) })
                ImGui.TextColored(Theme.Muted, $"{label}   {v.X:0.###} / {v.Y:0.###} / {v.Z:0.###}");
            ImGui.TreePop();
        }
        void Numeric(string label, ref Vector3 value, float speed, float min, float max)
        {
            var width = ImGui.GetContentRegionAvail().X;
            ImGui.SetNextItemWidth(width * .68f);
            var edit = ImGui.DragFloat3(label + "##xyz", ref value, speed, min, max, "%.3f", ImGuiSliderFlags.AlwaysClamp);
            if (ImGui.IsItemActivated() || edit) Sculptor.BeginGesture("Precision");
            if (edit) Sculptor.ApplyNumbers(bone, new TransformValue(mm / 1000, SwapXY(turn), size), ActiveNames(), Prefs.LockedAxes, false);
            if (ImGui.IsItemDeactivated()) Sculptor.EndGesture();
        }
    }
    private void BoneTree(Dictionary<string, LiveBone> bones, float s)
    {
        Icons.Section(Loc.T("Bone hierarchy"));
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##find", Loc.T("Find a bone or region"), ref _find, 128);
        var only = _additionalOnly;
        if (ImGui.Checkbox(Loc.T("Additional bones only"), ref only)) _additionalOnly = only;
        ImGui.SameLine();
        if (ImGui.SmallButton(Loc.T("Show all"))) { _find = ""; _additionalOnly = false; _revealTree = true; }
        var filter = _find.Trim();
        var ordered = BodyTree.Order(bones, b => (!_additionalOnly || SculptBones.Info(b.Name)?.Standard != true) &&
            (filter.Length == 0 || b.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) || Label(b.Name).Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                RegionTitle(b.Name).Contains(filter, StringComparison.OrdinalIgnoreCase)));
        ImGui.BeginChild("##tree", new Vector2(0, 200 * s), true, ImGuiWindowFlags.HorizontalScrollbar);
        foreach (var (bone, depth) in ordered)
        {
            ImGui.Indent(1 + depth * 10 * s);
            var extra = SculptBones.Info(bone.Name)?.Standard != true;
            var text = (Sculptor.Locked.Contains(bone.Name) ? "×  " : extra ? "+  " : "") + Label(bone.Name) + (Label(bone.Name) == bone.Name ? "" : "   ·   " + bone.Name);
            if (ImGui.Selectable(text + "##bone" + bone.Name, _selection.Contains(bone.Name)))
                Select(bone.Name, Prefs.MultiSelect || Held(EditorAction.AddSelection));
            if (_revealTree && _selected == bone.Name) ImGui.SetScrollHereY(.5f);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip((bone.Parent ?? "•") + "  /  " + bone.Name);
            ImGui.Unindent(1 + depth * 10 * s);
        }
        if (ordered.Count == 0) Wrapped(Theme.Faint, Loc.T("No matching bones."));
        ImGui.EndChild();
        _revealTree = false;
    }

    private void SliderPanel(Dictionary<string, LiveBone> bones, float s)
    {
        if (ImGui.CollapsingHeader(Loc.T("Starting points")))
        {
            Number(Loc.T("Preset strength"), _presetStrength, -1.5f, 1.5f, "%.2f ×", v => _presetStrength = v);
            foreach (var preset in Sculptor.Presets)
            {
                ImGui.BeginDisabled(!Sculptor.Editable || !preset.Moves.Any(p => Sculptor.Sliders.Any(sl => sl.Key == p.Slider && bones.Keys.Any(sl.Has))));
                if (ImGui.SmallButton(PresetLabel(preset.Key) + "##" + preset.Key)) Sculptor.ApplyPreset(preset.Key, _presetStrength);
                ImGui.EndDisabled();
            }
        }
        var categories = new[] { "All", "Face", "Body", "Extras", "Selected area" };
        ImGui.SetNextItemWidth(160 * s);
        if (ImGui.BeginCombo("##category", Loc.T(categories[Prefs.SliderCategory])))
        {
            for (int i = 0; i < categories.Length; i++)
                if (ImGui.Selectable(Loc.T(categories[i]), Prefs.SliderCategory == i)) { Prefs.SliderCategory = i; _plugin.SaveConfig(); }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        Check(Loc.T("Favorites"), Prefs.OnlyFavorites, v => Prefs.OnlyFavorites = v);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##sliderFilter", Loc.T("Filter sliders"), ref _sliderSearch, 100);
        if (Prefs.SliderCategory == 4) DrawMap(bones, s);
        var available = Sculptor.Sliders.Where(x =>
        {
            var group = Sculptor.ZoneOf(x.Key);
            var face = FaceGroups.Contains(group);
            if (Modes.Mode == EditorMode.Custom && Prefs.FaceSlidersOnly && !face) return false;
            if (Prefs.OnlyFavorites && !Sculptor.Library.Favorites.Contains(x.Key)) return false;
            if (_sliderSearch.Length > 0 && !SliderLabel(x.Key).Contains(_sliderSearch, StringComparison.OrdinalIgnoreCase) &&
                !(x.Key == "tail" && TailSearch(_sliderSearch))) return false;
            return Prefs.SliderCategory switch { 1 => face, 2 => !face && group is not ("tail" or "ears"), 3 => group is "tail" or "ears", 4 => group == _zone, _ => true };
        });
        SliderRows(bones, available.OrderByDescending(x => TailSelected && x.Key == "tail"), s);
    }
    private void SliderRows(Dictionary<string, LiveBone> bones, IEnumerable<Sculptor.Slider> sliders, float s)
    {
        var groups = sliders.Where(x => bones.Keys.Any(x.Has) || x.Key == "tail" && Sculptor.Tail != null)
            .GroupBy(x => Sculptor.ZoneOf(x.Key)).ToList();
        if (groups.Count == 0) Wrapped(Theme.Faint, Loc.T("No matching sliders on this skeleton."));
        if (groups.Any(g => !Config.Symmetry || Config.AsymmetricRegions.Contains(g.Key)))
        {
            Choice("sliderSide", Prefs.SliderSide, v => Prefs.SliderSide = v);
            if (Config.ShowHints) Wrapped(Theme.Faint, Loc.T("Side selection applies to paired bones in asymmetric regions."));
        }
        foreach (var group in groups)
        {
            if (!ImGui.CollapsingHeader(GroupLabel(group.Key) + "##sliders" + group.Key, ImGuiTreeNodeFlags.DefaultOpen)) continue;
            if (group.Key == "tail" && Modes.Has(Tools.Sliders) &&
                !(TailSelected && Modes.Has(Tools.Surface | Tools.Points | Tools.Expert))) TailPanel(s, false);
            foreach (var slider in group)
            {
                if (slider.Key == "tail" && !bones.Keys.Any(slider.Has)) continue;
                ImGui.PushID(slider.Key);
                var favorites = Sculptor.Library.Favorites;
                var fav = favorites.Contains(slider.Key);
                if (Icons.Button(FontAwesomeIcon.Star, "star", fav ? Theme.Gold : Theme.Faint))
                {
                    if (!favorites.Remove(slider.Key)) favorites.Add(slider.Key);
                    Sculptor.TryStore(Sculptor.Store.Save);
                }
                ImGui.SameLine();
                var side = Sculptor.SliderSide(slider, Prefs.SliderSide);
                var suffix = side == EditSide.Both ? "" : " · " + Loc.Name(side);
                if (side == EditSide.Both && Sculptor.Layer.Exclusions.ContainsKey(slider.Key)) suffix = " · " + Loc.T("Mixed");
                ImGui.TextUnformatted(SliderLabel(slider.Key) + suffix);
                var value = Sculptor.SliderDisplay(slider, side);
                ImGui.BeginDisabled(!Sculptor.Editable || !bones.Keys.Any(n => slider.Has(n) && !Sculptor.Locked.Contains(n) &&
                    (side == EditSide.Both || Sculptor.SideOfName(n) == side)));
                ImGui.SetNextItemWidth(MathF.Max(65 * s, ImGui.GetContentRegionAvail().X - 144 * s));
                var changed = ImGui.SliderFloat("##range", ref value, -2, 2, "%.3f", ImGuiSliderFlags.AlwaysClamp);
                Value(changed);
                ImGui.SameLine();
                ImGui.SetNextItemWidth(78 * s);
                Value(ImGui.InputFloat("##value", ref value, 0, 0, "%.3f"));
                ImGui.SameLine();
                if (Icons.Button(FontAwesomeIcon.Undo, "reset"))
                {
                    Sculptor.Checkpoint("Reset slider");
                    Sculptor.SetSlider(slider.Key, 0, side);
                }
                Tip(Loc.T("Reset slider"));
                ImGui.EndDisabled();
                ImGui.PopID();
                void Value(bool edit)
                {
                    if (ImGui.IsItemActivated() || edit) Sculptor.BeginGesture("Sliders");
                    if (edit) Sculptor.SetSlider(slider.Key, value, side);
                    if (ImGui.IsItemDeactivated()) Sculptor.EndGesture();
                }
            }
        }
    }
}
