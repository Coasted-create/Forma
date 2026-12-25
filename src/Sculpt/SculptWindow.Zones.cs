// Modified for Forma, based on Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Forma;

/// <summary>
/// The map of the face and body (pick an area instead of hunting for it on the character), the sliders that belong to
/// the picked area, the focus camera's controls, and the tiny steps for the part you hold.
/// </summary>
public sealed partial class SculptWindow
{
    /// <summary> One clickable shape on a map: which area it is and where it lies (0..1 across and down the map). </summary>
    private readonly record struct MapZone(string Group, float X, float Y, float Rx, float Ry);

    private static readonly MapZone[] FaceMap =
    {
        new("brows", 0.33f, 0.335f, 0.115f, 0.034f), new("brows", 0.67f, 0.335f, 0.115f, 0.034f),
        new("eyes", 0.33f, 0.430f, 0.105f, 0.050f), new("eyes", 0.67f, 0.430f, 0.105f, 0.050f),
        new("nose", 0.50f, 0.555f, 0.065f, 0.100f),
        new("cheeks", 0.25f, 0.615f, 0.090f, 0.085f), new("cheeks", 0.75f, 0.615f, 0.090f, 0.085f),
        new("lips", 0.50f, 0.740f, 0.140f, 0.048f),
        new("jaw", 0.50f, 0.880f, 0.190f, 0.055f),
        new("ears", 0.075f, 0.470f, 0.050f, 0.100f), new("ears", 0.925f, 0.470f, 0.050f, 0.100f),
    };

    private static readonly MapZone[] BodyMap =
    {
        new("head", 0.50f, 0.095f, 0.085f, 0.075f),
        new("chest", 0.50f, 0.270f, 0.170f, 0.065f),
        new("torso", 0.50f, 0.430f, 0.140f, 0.090f),
        new("arms", 0.23f, 0.370f, 0.055f, 0.150f), new("arms", 0.77f, 0.370f, 0.055f, 0.150f),
        new("hands", 0.19f, 0.580f, 0.050f, 0.040f), new("hands", 0.81f, 0.580f, 0.050f, 0.040f),
        new("legs", 0.41f, 0.720f, 0.075f, 0.160f), new("legs", 0.59f, 0.720f, 0.075f, 0.160f),
        new("feet", 0.40f, 0.945f, 0.075f, 0.035f), new("feet", 0.60f, 0.945f, 0.075f, 0.035f),
        new("tail", 0.91f, 0.740f, 0.045f, 0.110f),
    };

    private string? _zone;          // the area picked on the map (or the one the part you hold belongs to)
    private string? _zoneOfPart;    // the part the area was last taken from
    private string? _aimGroup;      // the area the camera keeps in the middle
    private readonly List<string> _stack = new(); // default target, then manual alternatives
    private DateTime _lastNudge;
    private bool _hatHidden;

    private void ShowOnly(IEnumerable<string> groups)
    {
        var list = groups.ToList();
        ShownGroups.Clear();
        foreach (var g in list)
            ShownGroups.Add(g);
        SaveAreas();
    }

    private void SaveAreas()
    {
        if (Modes.Has(Tools.Surface))
        {
            _surfacePick = null;
            _stack.Clear();
            var filter = new SurfaceFilter(Prefs);
            _selection.RemoveWhere(n => !filter.Allows(n));
            if (_selected != null && !_selection.Contains(_selected)) _selected = _selection.FirstOrDefault();
        }
        _plugin.SaveConfig();
    }

    // ---- the map ----

    private static void Oval(ImDrawListPtr draw, Vector2 centre, Vector2 radius, uint fill, uint line, float thick)
    {
        const int n = 26;
        for (var pass = 0; pass < 2; ++pass)
        {
            if (pass == 0 && fill == 0 || pass == 1 && line == 0)
                continue;
            draw.PathClear();
            for (var i = 0; i < n; ++i)
            {
                var a = i * MathF.Tau / n;
                draw.PathLineTo(centre + new Vector2(MathF.Cos(a) * radius.X, MathF.Sin(a) * radius.Y));
            }

            if (pass == 0)
                draw.PathFillConvex(fill);
            else
                draw.PathStroke(line, ImDrawFlags.Closed, thick);
        }
    }

    /// <summary> Draws one map and says which of its areas the mouse is on (null: none) and whether it was clicked. </summary>
    private (string? Hot, bool Clicked) DrawOneMap(string id, MapZone[] zones, Vector2 size, bool face, Dictionary<string, LiveBone> bones, float s)
    {
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton(id, size);
        var hovered = ImGui.IsItemHovered();
        var clicked = ImGui.IsItemClicked();
        var mouse = ImGui.GetIO().MousePos;
        var hasTail = bones.Count == 0 || bones.ContainsKey("n_sippo_a") || Sculptor.Tail != null;

        // the outline first: the head, or the trunk as a faint line figure
        var lineFaint = Theme.U32(Theme.Faint with { W = 0.55f });
        if (face)
            Oval(draw, min + size * new Vector2(0.5f, 0.52f), size * new Vector2(0.385f, 0.47f), Theme.U32(Theme.Card with { W = 0.9f }), lineFaint, 1.2f * s);

        string? hot = null;
        if (hovered)
        {
            // the smallest shape under the mouse wins (the nose lies on the cheeks' edge)
            var best = float.MaxValue;
            foreach (var z in zones)
            {
                if (z.Group == "tail" && !hasTail)
                    continue;
                var d = (mouse - (min + size * new Vector2(z.X, z.Y))) / (size * new Vector2(z.Rx, z.Ry) + new Vector2(2 * s));
                if (d.LengthSquared() <= 1f && z.Rx * z.Ry < best)
                {
                    best = z.Rx * z.Ry;
                    hot = z.Group;
                }
            }

            // anywhere else on the head: the rest of the face
            if (hot is null && face)
            {
                var d = (mouse - (min + size * new Vector2(0.5f, 0.52f))) / (size * new Vector2(0.385f, 0.47f));
                if (d.LengthSquared() <= 1f)
                    hot = "face";
            }
        }

        foreach (var z in zones)
        {
            if (z.Group == "tail" && !hasTail)
                continue;
            var group = z.Group == "head" ? "face" : z.Group;
            var on = z.Group == "head" ? FaceGroups.Any(ShownGroups.Contains) : ShownGroups.Contains(group);
            var isHot = hot == z.Group;
            var fill = _zone == group && z.Group != "head" ? Theme.Accent with { W = 0.85f } : on ? Theme.AccentDeep with { W = 0.75f } : Theme.Panel with { W = 0.9f };
            Oval(draw, min + size * new Vector2(z.X, z.Y), size * new Vector2(z.Rx, z.Ry), Theme.U32(fill),
                Theme.U32(isHot ? new Vector4(1, 1, 1, 0.95f) : Theme.Faint with { W = 0.7f }), (isHot ? 2f : 1f) * s);
        }

        return (hot, clicked && hot is not null);
    }

    /// <summary> How wide the two maps are together. </summary>
    private static float MapWidth(float s)
        => MapHeight * s * (0.86f + 0.62f) + 12 * s;

    private const float MapHeight = 132f;

    private void DrawMap(Dictionary<string, LiveBone> bones, float s)
    {
        var height = MapHeight * s;
        var (faceHot, faceClick) = DrawOneMap("##facemap", FaceMap, new Vector2(height * 0.86f, height), true, bones, s);
        ImGui.SameLine(0, 12 * s);
        var (bodyHot, bodyClick) = DrawOneMap("##bodymap", BodyMap, new Vector2(height * 0.62f, height), false, bones, s);
        var hot = faceHot ?? bodyHot;
        if (hot is not null)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            ImGui.SetTooltip((hot == "head" ? Loc.T("Whole face") : hot == "face" ? Loc.T("Rest of the face") : GroupLabel(hot)) + "\n"
              + Loc.F("Click to select an area · {0} + click to add or remove it", Config.Bindings[EditorAction.AddSelection]));
        }

        if (faceClick || bodyClick)
        {
            var add = Held(EditorAction.AddSelection);
            if (hot == "head")
            {
                ShowOnly(FaceGroups.Where(g => g != "teeth"));
                _zone = "face";
            }
            else if (add)
            {
                if (!ShownGroups.Remove(hot!))
                    ShownGroups.Add(hot!);
                SaveAreas();
                _zone = hot;
            }
            else
            {
                ShowOnly(new[] { hot! });
                _zone = hot;
            }

            _zoneOfPart = _selected;
            if (Config.FocusOnZone && !add)
                FocusOn(hot == "head" ? "face" : hot!, bones, true);
        }

        if (Modes.Has(Tools.Surface) && !Modes.Has(Tools.Points))
        {
            if (ImGui.SmallButton(Loc.T("Whole face") + "##surface"))
            {
                ShowOnly(FaceGroups.Where(g => g != "teeth"));
                _zone = "face";
            }
            ImGui.SameLine();
            if (ImGui.SmallButton(Loc.T("All areas") + "##surface"))
            {
                ShowOnly(FaceGroups.Concat(BodyGroups).Concat(OtherGroups));
                _zone = null;
            }
        }
    }

    // ---- the focus camera ----

    /// <summary> Which way the face looks and where the character's left is, level with the ground. </summary>
    private bool FaceDirections(IReadOnlyDictionary<string, LiveBone> bones, bool followHead, out Vector3 forward, out Vector3 left)
    {
        // Read sides from the reference pose, so looking over one shoulder does
        // not swap left and right when both eyes cross the body's centre line.
        Vector3? Position(string name) => Sculptor.Rest.TryGetValue(name, out var rest)
            ? rest.Position : bones.TryGetValue(name, out var bone) ? bone.Model : null;
        var front = 1f;
        if (Position("j_kao") is { } head && (Position("j_f_hana") ?? Position("j_f_memoto")) is { } nose)
            front = nose.Z < head.Z ? -1f : 1f;
        var leftSign = 1f;
        foreach (var name in new[] { "j_f_eye", "j_mimi", "j_ude_a", "j_asi_a" })
            if (Position(name + "_l") is { } l && Position(name + "_r") is { } r && MathF.Abs(l.X - r.X) > 0.001f)
            {
                leftSign = MathF.Sign(l.X - r.X);
                break;
            }

        var facing = new Vector3(0, 0, front);
        if (followHead && bones.TryGetValue("j_kao", out var posed))
            facing = Sculptor.BodyToSeen(posed, facing);
        forward = Vector3.Transform(facing, _rootRotation) with { Y = 0 };
        left = default;
        if (!(forward.LengthSquared() >= 1e-6f) || !float.IsFinite(forward.LengthSquared()))
            return false;
        forward = Vector3.Normalize(forward);
        left = Vector3.Cross(Vector3.UnitY, forward) * (leftSign * front);
        return true;
    }

    /// <summary> Turns the camera to look at the character from this side: 0 front, a quarter turn is its left, half is the back. </summary>
    private void TurnView(float angle, Dictionary<string, LiveBone> bones, bool followHead = true)
    {
        if (!_plugin.CameraAllowed) return;
        var cam = _plugin.Camera;
        cam.Begin();
        if (!cam.On || !FaceDirections(bones, followHead, out var forward, out var left))
            return;
        var from = forward * MathF.Cos(angle) + left * MathF.Sin(angle);
        cam.TurnTo(MathF.Atan2(from.X, from.Z), 0.05f);
        if (_aimGroup is not null) cam.Centre();
    }

    // Measure a vertical segment the length of the eye spacing. Measuring the
    // eyes directly on screen would make a side view appear infinitely small.
    private float FaceZoom(Dictionary<string, LiveBone> bones, float fallback)
    {
        foreach (var (leftName, rightName) in SurfaceTargets.EyePairs)
        {
            if (!bones.TryGetValue(leftName, out var left) || !bones.TryGetValue(rightName, out var right)) continue;
            float width = Vector3.Distance(left.World, right.World);
            if (!(width is > .01f and < .2f)) continue;
            var centre = (left.World + right.World) * .5f;
            var offset = Vector3.UnitY * (.5f * width);
            if (!_viewport.WorldToScreen(centre - offset, out var a, out _) ||
                !_viewport.WorldToScreen(centre + offset, out var b, out _)) continue;
            var size = ImGui.GetMainViewport().Size;
            float targetSpan = .22f * MathF.Min(size.X, size.Y) * (fallback / 2.4f);
            return _plugin.Camera.FitZoom(Vector2.Distance(a, b), targetSpan, fallback);
        }
        return fallback;
    }

    /// <summary> Sends the camera to an area: the view that shows it best, as close as suits it, the area in the middle. </summary>
    private void FocusOn(string group, Dictionary<string, LiveBone> bones, bool turn)
    {
        if (!_plugin.CameraAllowed) return;
        var cam = _plugin.Camera;
        cam.Begin();
        if (!cam.On)
            return;
        var (view, zoom) = group switch
        {
            "eyes" => (0f, 4f),
            "brows" => (0f, 3.5f),
            "nose" => (0f, 4f),
            "lips" => (0f, 4f),
            "teeth" => (0f, 4f),
            "cheeks" => (0f, 3f),
            "jaw" => (0f, 3f),
            "face" => (0f, 2.4f),
            "ears" => (0f, 2.4f),
            "tail" => (MathF.PI, 1f),
            _ => (0f, 1f),
        };
        cam.Zoom = FaceGroups.Contains(group) ? FaceZoom(bones, zoom) : zoom;
        if (turn)
            TurnView(view, bones, FaceGroups.Contains(group) || group == "ears");
        if (bones.Count > 0)
        {
            _aimGroup = group;
            cam.Centre();
        }
        else
        {
            _aimGroup = null;
            cam.Uncentre();
        }
    }

    /// <summary> Every frame while sculpting: tells the camera what the screen shows, so it can steer. </summary>
    private void CameraTick(Dictionary<string, LiveBone> bones)
    {
        if (!_plugin.CameraAllowed || Sculptor.Views?.Turning == true) return;
        var cam = _plugin.Camera;
        if (!cam.On)
            return;
        if (ImGui.IsMouseDragging(ImGuiMouseButton.Right) && !ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow))
            cam.CancelMotion();
        Vector3? away = null;
        if (cam.Turning)
        {
            if ((HeadCentre(bones) ?? (bones.TryGetValue("j_kao", out var head) ? head.World : null)) is { } centre && Camera(centre) is { } at)
                away = at.Away;
            else
                // At a high zoom the face can leave the viewport before centring starts.
                away = _viewport.ModelRay(ImGui.GetMainViewport().Size * .5f, Vector3.Zero, Quaternion.Identity, Vector3.One)?.Direction;
        }

        float? aimY = null;
        if (cam.Centring && _aimGroup is not null)
        {
            var sum = Vector3.Zero;
            var count = 0;
            foreach (var bone in bones.Values)
                if (GroupOf(bone.Name) == _aimGroup || _aimGroup == "face" && IsFace(bone.Name))
                {
                    sum += bone.World;
                    count++;
                }

            if (count > 0)
            {
                var view = ImGui.GetMainViewport();
                var inFront = _viewport.WorldToScreen(sum / count, out var p, out _);
                if (inFront && view.Size.Y > 1)
                    aimY = Math.Clamp((p.Y - view.Pos.Y) / view.Size.Y, -1f, 2f);
            }
        }

        cam.Update(away, aimY);
    }

    private void DrawCameraControls(Dictionary<string, LiveBone> bones, float s)
    {
        if (!_plugin.CameraAllowed) return;
        var cam = _plugin.Camera;
        (string Label, float Angle, string Tip)[] views =
        {
            (Loc.T("Front"), 0f, Loc.T("Look at the face from the front.")),
            (Loc.T("¾"), MathF.PI / 4, Loc.T("Three-quarter view from your character's left. Right-click: from the right.")),
            (Loc.T("Side"), MathF.PI / 2, Loc.T("The profile, from your character's left. Right-click: from the right.")),
            (Loc.T("Back"), MathF.PI, Loc.T("From behind.")),
        };
        for (var i = 0; i < views.Length; ++i)
        {
            if (i > 0)
                ImGui.SameLine(0, 4 * s);
            if (ImGui.Button(views[i].Label + "##view" + i))
                TurnView(views[i].Angle, bones);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                TurnView(-views[i].Angle, bones);
            Tip(views[i].Tip);
        }

        var zoom = cam.Zoom;
        ImGui.SetNextItemWidth(Math.Max(90 * s, Math.Min(150 * s, ImGui.GetContentRegionAvail().X)));
        if (ImGui.SliderFloat("##focuszoom", ref zoom, 1f, 8f, zoom < 1.02f ? Loc.T("zoom: normal") : Loc.T("zoom %.1f ×")))
        {
            cam.Begin();
            cam.Zoom = zoom;
            if (cam.On && zoom > 1.01f && _aimGroup is null)
                _aimGroup = _zone is not null && FaceGroups.Contains(_zone) ? _zone : "face";
        }

        if (ImGui.IsItemDeactivatedAfterEdit() && cam.On)
        {
            if (cam.Zoom > 1.01f)
                cam.Centre();
            else
            {
                _aimGroup = null;
                cam.Uncentre();
            }
        }

        Tip(Loc.T("Closer than the game's closest view (the lens gets narrower, the camera stays where it is, so nothing is cut off). The area you picked is brought to the middle of the screen."));

        if (ImGui.Button(Loc.T("Frame face") + "##frame"))
            FocusOn("face", bones, true);
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            FocusOn("face", bones, false);
        Tip(Loc.T("Fit the face to the screen. Right-click to keep the current angle."));
        ImGui.SameLine(0, 4 * s);
        if (ImGui.Button(Loc.T("Save view") + "##remember"))
            cam.RememberView();
        Tip(Loc.T("Remember this angle, distance and zoom until you reset the camera or stop editing."));
        ImGui.SameLine(0, 4 * s);
        ImGui.BeginDisabled(!cam.HasSavedView);
        if (ImGui.Button(Loc.T("Recall") + "##recall") && cam.RecallView())
            _aimGroup = null;
        ImGui.EndDisabled();
        Tip(Loc.T("Return to the saved camera view without changing the sculpt."));

        var follow = Config.FocusOnZone;
        if (ImGui.Checkbox(Loc.T("Go to the area I pick"), ref follow))
        {
            Config.FocusOnZone = follow;
            _plugin.SaveConfig();
        }

        Tip(Loc.T("Clicking an area on the map turns the camera to it and zooms in. Untick it to keep the camera where you put it."));
        ImGui.SameLine();
        var hat = _hatHidden;
        if (ImGui.Checkbox(Loc.T("Hide my hat"), ref hat))
            SetHatHidden(hat);
        Tip(Loc.T("Takes your headgear off on your screen while you sculpt (like the game's own setting). It comes back when you stop."));

        if (cam.On)
        {
            if (ImGui.SmallButton(Loc.T("Normal camera") + "##camoff"))
            {
                _aimGroup = null;
                cam.End();
            }

            Tip(Loc.T("Zoom and view height go back to how the game had them."));
        }

        Wrapped(Theme.Faint, Loc.T("You keep turning and zooming with the mouse as always. Move the camera outside the highlighted area."));
        if (Config.TestLine)
            ImGui.TextColored(Theme.Faint, "camera: " + cam.State);
    }

    private bool _hatWasHidden;
    private LocalActor? _hatActor;

    /// <summary> Hides the headgear on your screen, or puts it back as it was before (not if you had it hidden yourself). </summary>
    private unsafe void SetHatHidden(bool hidden)
    {
        if (hidden == _hatHidden)
            return;
        if (hidden) _hatActor = Sculptor.Actor;
        var address = _hatActor is { } actor && _plugin.SameCharacter(actor) ? actor.Address : 0;
        if (address == nint.Zero)
        {
            _hatHidden = false;
            return;
        }

        try
        {
            var data = &((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)address)->DrawData;
            if (hidden)
            {
                _hatWasHidden = data->IsHatHidden;
                if (!_hatWasHidden)
                    data->HideHeadgear(0, true);
            }
            else if (!_hatWasHidden)
                data->HideHeadgear(0, false);

            _hatHidden = hidden;
            if (!hidden) _hatActor = null;
        }
        catch (Exception ex)
        {
            _hatHidden = false;
            _plugin.Log.Warning($"Forma: could not {(hidden ? "hide" : "show")} the headgear: {ex.Message}");
        }
    }

    // ---- tiny steps for the part you hold ----

    private void DrawNudge(LiveBone bone, Dictionary<string, LiveBone> bones, float s)
    {
        var direct = Modes.Mode == EditorMode.Direct;
        if (!direct)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Muted, Loc.T("Tiny steps:"));
        }
        var dir = Vector2.Zero;
        (FontAwesomeIcon Icon, Vector2 Way, ImGuiKey Key)[] arrows =
        {
            (FontAwesomeIcon.ArrowLeft, new Vector2(-1, 0), ImGuiKey.LeftArrow),
            (FontAwesomeIcon.ArrowUp, new Vector2(0, -1), ImGuiKey.UpArrow),
            (FontAwesomeIcon.ArrowDown, new Vector2(0, 1), ImGuiKey.DownArrow),
            (FontAwesomeIcon.ArrowRight, new Vector2(1, 0), ImGuiKey.RightArrow),
        };
        foreach (var (icon, way, k) in arrows)
        {
            if (!direct || k != ImGuiKey.LeftArrow) ImGui.SameLine(0, 3 * s);
            if (Icons.Button(icon, "nudge" + k))
                dir = way;
        }

        Tip(Loc.T("Move the selection by one step in screen space."));
        ImGui.SameLine();
        var step = Config.NudgeStep;
        ImGui.SetNextItemWidth(direct ? -1 : 90 * s);
        if (ImGui.SliderFloat("##nudgestep", ref step, 0.05f, 2f, "%.2f mm", ImGuiSliderFlags.AlwaysClamp) && float.IsFinite(step))
            Config.NudgeStep = step;
        if (ImGui.IsItemDeactivatedAfterEdit())
            _plugin.SaveConfig();
        Tip(Loc.T("How far one step goes."));

        if (dir != Vector2.Zero) NudgeSelection(bone, dir);
    }
    private (long Revision, Guid Layer, string Name, Vector2 Dir, int Depth) _nudgeTarget;

    private void NudgeSelection(LiveBone bone, Vector2 dir, int depth = 0)
    {
        if (!Sculptor.CanChange(bone.Name) || Sculptor.InGesture || Camera(AtSkin(bone).World) is not { } cam)
            return;
        var way3 = depth == 0 ? cam.Pixels(dir * 10f) : cam.Away * depth;
        if (!float.IsFinite(way3.LengthSquared()) || way3.LengthSquared() < 1e-12f)
            return;
        // Key repeat is one undo step. A new selection, layer, direction, or
        // intervening edit (including Undo) must always start a fresh step.
        var revision = Sculptor.Revision;
        var repeat = (DateTime.UtcNow - _lastNudge).TotalSeconds <= .8 &&
            _nudgeTarget == (revision, Sculptor.Layer.Id, bone.Name, dir, depth);
        if (!repeat) Sculptor.BeginGesture("Tiny steps");
        try
        {
            ApplyMove(Weights(bone, null), ToModel(Vector3.Normalize(way3) * (Math.Clamp(Config.NudgeStep, 0.05f, 2f) / 1000f)));
        }
        finally { if (!repeat) Sculptor.EndGesture(); }
        if (revision == Sculptor.Revision) return;
        _lastNudge = DateTime.UtcNow;
        _nudgeTarget = (Sculptor.Revision, Sculptor.Layer.Id, bone.Name, dir, depth);
    }

    // When the model is unavailable, keep the same map filter and cycling
    // behaviour as the mesh path. Only an explicit wheel choice should stick.
    private LiveBone? PickGlow(List<(LiveBone Bone, Vector2 At)> shown, Vector2 mouse, float s)
    {
        var filter = new SurfaceFilter(Prefs);
        var near = shown.Select(x => (x.Bone, Distance: Vector2.Distance(x.At, mouse)))
            .Where(x => x.Distance < 22 * s && filter.Allows(x.Bone.Name)).OrderBy(x => x.Distance).ToList();
        _stack.Clear();
        if (near.Count == 0)
        {
            _surfacePick = null;
            return null;
        }

        if (AnatomyGroups.IsHeadRoot(near[0].Bone.Name))
        {
            int feature = near.FindIndex(x => AnatomyGroups.IsFeature(x.Bone.Name));
            if (feature > 0) (near[0], near[feature]) = (near[feature], near[0]);
        }
        var stack = near.Where(x => x.Distance <= near[0].Distance + 10f * s).Take(8).ToList();
        foreach (var item in stack) _stack.Add(item.Bone.Name);
        return stack[CycleTarget(mouse, s)].Bone;
    }
}
