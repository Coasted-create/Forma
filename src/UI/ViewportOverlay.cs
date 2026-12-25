using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Forma;

public sealed partial class SculptWindow
{
    private readonly record struct Target(LiveBone Bone, Vector2 At, GrabKind Kind = GrabKind.Dot, int Axis = 0, SurfaceHit? Hit = null);
    private Dictionary<string, float> _stroke = [];
    private string? _brushAnchor;
    private Vector2 _stackAt;
    private SurfaceHit? _dragHit;
    private readonly List<SurfacePatch> _highlights = new(160);
    private readonly SurfaceHighlight _highlight = new();
    private readonly RegionMask _regionMask = new();
    private RegionProjection? _regionProjection;
    private Func<Vector3, Vector2?>? _projectForMask;
    private readonly Dictionary<Vector3, Vector2> _projected = new(200);
    private Vector3 _origin;
    private bool _rightMoved, _skipStroke;
    private bool _requestedContext;
    private Vector3 World(Vector3 model) => _origin + Vector3.Transform(model * _rootScale, _rootRotation);
    private List<(LiveBone Bone, Vector2 At)> ProjectPoints(Dictionary<string, LiveBone> bones, float radius)
    {
        var centre = Config.HideFarSide ? HeadCentre(bones) : null;
        var away = centre is { } head ? Camera(head)?.Away : null;
        var shown = new List<(LiveBone Bone, Vector2 At)>();
        var gap = radius * radius * 2.85f;
        foreach (var b in bones.Values.Where(b => Shown(b.Name) && HighlightRegion.IsolatedMatch(_isolated, b.Name))
            .OrderByDescending(b => _selection.Contains(b.Name)).ThenBy(b => b.Name.Length))
        {
            var bone = Sculptor.Tail?.Contains(b.Name) == true ? b : AtSkin(b);
            if (!_viewport.WorldToScreen(bone.World, out var at)) continue;
            if (!_selection.Contains(bone.Name) && centre is { } mid && away is { } dir && IsFace(bone.Name))
            {
                var outwards = bone.World - mid;
                if (outwards.LengthSquared() > 1e-8f && Vector3.Dot(Vector3.Normalize(outwards), dir) > .35f) continue;
            }
            if (Modes.Has(Tools.Points) && shown.Any(o => Vector2.DistanceSquared(at, o.At) < gap))
            {
                var placed = false;
                for (var ring = 1; ring <= 3 && !placed; ring++)
                    foreach (var step in Beside)
                    {
                        var test = at + step * (radius * 1.8f * ring);
                        if (shown.Any(o => Vector2.DistanceSquared(test, o.At) < gap)) continue;
                        at = test;
                        placed = true;
                        break;
                    }
                if (!placed && !_selection.Contains(bone.Name)) continue;
            }
            shown.Add((bone, at));
        }
        return shown;
    }

    private Target? SurfaceUnderMouse(Dictionary<string, LiveBone> bones, Vector2 mouse, float s)
    {
        var view = ImGui.GetMainViewport();
        var cursor = mouse - view.Pos;
        if (cursor.X < 0 || cursor.Y < 0 || cursor.X >= view.Size.X || cursor.Y >= view.Size.Y) return null;
        _surface.Fallback = false;
        if (_surface.Current is { Picker.MeshCount: > 0 } && Sculptor.ByRestPose &&
            _viewport.ModelRay(cursor, _origin, _rootRotation, _rootScale) is { } ray)
        {
            var hits = _surface.Pick(ray, Sculptor);
            // Confirm the physical hits against the current viewport before ranking.
            hits.RemoveAll(hit => !_viewport.WorldToScreen(World(hit.Position), out var projected) ||
                !(Vector2.DistanceSquared(projected, mouse) <= 25 * s * s));
            var forward = Sculptor.BodyToSeen(bones["j_kao"], Vector3.UnitZ);
            var choices = SurfaceTargets.Rank(hits, ray, forward, bones, _skin, Prefs);
            if (_isolated != null) choices.RemoveAll(c => !HighlightRegion.IsolatedMatch(_isolated, c.Name));
            if (choices.Count > 0)
            {
                _stack.Clear();
                foreach (var target in choices) _stack.Add(target.Name);
                var choice = choices[CycleTarget(mouse, s)];
                return new(bones[choice.Name], mouse, Hit: choice.Hit);
            }
            // A filtered or obscured region cannot be resurrected by point picking.
            // Never fill a gap in a fully decoded mesh.
            if (hits.Count > 0 || _surface.Current.Failed == 0 && _surface.Current.Picker.Unmatched == 0)
            {
                _stack.Clear();
                _surfacePick = null;
                return null;
            }
        }
        _surface.Fallback = true;
        var shown = ProjectPoints(bones, 5 * s);
        return PickGlow(shown, mouse, s) is { } point ? new(point, mouse) : null;
    }

    private int CycleTarget(Vector2 mouse, float s)
    {
        if (Vector2.DistanceSquared(mouse, _stackAt) > 25 * s * s) _surfacePick = null;
        var index = _surfacePick == null ? 0 : _stack.IndexOf(_surfacePick);
        if (index < 0) { _surfacePick = null; index = 0; }
        var wheel = ImGui.GetIO().MouseWheel;
        if (wheel != 0 && _stack.Count > 1 && Held(EditorAction.CycleHit))
        {
            index = (index + (wheel > 0 ? -1 : 1) + _stack.Count) % _stack.Count;
            _surfacePick = _stack[index];
            _stackAt = mouse;
        }
        return index;
    }

    private Target? HandleUnderMouse(Gizmo gizmo, Vector2 mouse, float s)
    {
        if (Vector2.Distance(mouse, gizmo.Centre) < 8 * s) return null;
        var best = float.MaxValue;
        Target? target = null;
        for (var a = 0; a < 3; a++)
        {
            if ((Prefs.LockedAxes & (1 << a)) != 0) continue;
            if (gizmo.TipUsable[a])
            {
                var d = MathF.Min(Vector2.Distance(mouse, gizmo.Tip[a]) - 5 * s, DistanceToSegment(mouse, gizmo.Centre, gizmo.Tip[a]));
                if (d < 5 * s && d < best) { best = d; target = new(gizmo.Bone, mouse, GrabKind.Arrow, a); }
            }
            var ring = NearestOnRing(gizmo.Ring[a], mouse).Distance;
            if (ring < 4.5f * s && ring < best - 1f) { best = ring; target = new(gizmo.Bone, mouse, GrabKind.Ring, a); }
        }
        return target;
    }
    private Dictionary<string, float> Weights(LiveBone primary, SurfaceHit? hit)
    {
        var weights = Modes.Has(Tools.Brush)
            ? BrushEngine.Weights(primary, hit?.Position ?? _skin.GetValueOrDefault(primary.Name, primary.Model), Sculptor.Live, _skin, Prefs, hit?.Weights)
            : SmartSculptService.Weights(primary, Sculptor.Live, hit?.Weights, Prefs.Spread,
                Modes.Has(Tools.Smart) && Prefs.Smart, _joinGroup && Prefs.FocusGroup?.Contains(primary.Name) == true ? Prefs.FocusGroup :
                    Modes.Has(Tools.Multi) && _selection.Contains(primary.Name) ? _selection : null,
                skin: _skin, locked: Sculptor.Locked);
        bool linked = Modes.Has(Tools.Brush) ? Prefs.Reach == BrushReach.Connected &&
            Prefs.Brush is not (BrushTool.Mask or BrushTool.Unmask) : Modes.Has(Tools.Smart) && Prefs.Smart;
        if (linked && Prefs.MuscleGroups)
            MuscleChains.Join(primary, Sculptor.Live, weights, Sculptor.Locked, Prefs.Spread);
        if ((Modes.Has(Tools.Surface) || Prefs.FocusGroup != null) && weights.Count > 1)
        {
            var filter = new SurfaceFilter(Prefs);
            foreach (var name in weights.Keys)
                if (name != primary.Name && (!filter.Allows(name) || !HighlightRegion.IsolatedMatch(_isolated, name))) weights.Remove(name);
        }
        // A curled tip can touch the back or the legs. Surface strokes stay on
        // the chosen side of that boundary, even with a large brush radius.
        if (Sculptor.Tail is { } chain && Modes.Has(Tools.Surface))
        {
            bool tail = chain.Contains(primary.Name);
            foreach (var name in weights.Keys.ToArray())
                if (chain.Contains(name) != tail) weights.Remove(name);
        }
        return weights;
    }
    private void ApplyMove(Dictionary<string, float> weights, Vector3 delta)
    {
        foreach (var (bone, weight) in SmartSculptService.Unique(weights, Sculptor.Live, Sculptor.Mirrors))
            if (Sculptor.CanChange(bone.Name))
                Sculptor.SculptMove(bone, Sculptor.Constrain(bone, delta * weight, Prefs, _rootRotation), Prefs.ProtectJoints && Modes.Has(Tools.Smart) && Prefs.Smart);
    }
    private void ApplyScale(Dictionary<string, float> weights, Vector3 amount)
    {
        foreach (var (bone, weight) in SmartSculptService.Unique(weights, Sculptor.Live, Sculptor.Mirrors))
        {
            if (!Sculptor.CanChange(bone.Name)) continue;
            if (Prefs.RadialTail && amount.X == amount.Y && amount.X == amount.Z && Sculptor.Tail?.Contains(bone.Name) == true)
                Sculptor.ThickenTail(bone.Name,amount.X*weight,Prefs.LockedAxes);
            else Sculptor.ScaleAxis(bone, amount * weight, Prefs, _rootRotation);
        }
    }
    private void ApplyTurn(Dictionary<string, float> weights, Vector3 axis, float angle)
    {
        foreach (var (bone, weight) in SmartSculptService.Unique(weights, Sculptor.Live, Sculptor.Mirrors))
            if (Sculptor.CanChange(bone.Name)) Sculptor.TurnModel(bone, Sculptor.Constrain(bone, axis, Prefs, _rootRotation), angle * weight);
    }

    private void DrawHandles(Dictionary<string, LiveBone> bones, float s)
    {
        ContextMenu(bones);
        var io = ImGui.GetIO();
        var mouse = io.MousePos;
        var draw = ImGui.GetBackgroundDrawList();
        var root = bones["j_kosi"];
        _origin = root.World - Vector3.Transform(root.Model * _rootScale, _rootRotation);
        var radius = 5 * s * Config.DotSize;
        var points = Modes.Has(Tools.Points) ? ProjectPoints(bones, radius) : [];
        var gizmo = Modes.Has(Tools.Gizmo) && _selected != null && (Prefs.FocusGroup == null || new SurfaceFilter(Prefs).Allows(_selected)) &&
            bones.TryGetValue(_selected, out var selected) &&
            (_dragging == null || _dragKind != GrabKind.Dot) ?
                BuildGizmo(Sculptor.Tail?.Contains(selected.Name) == true ? selected : AtSkin(selected), s) : null;
        var over = ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem | ImGuiHoveredFlags.AllowWhenBlockedByPopup);
        var ours = _grabMin is { } min && mouse.X >= min.X && mouse.Y >= min.Y && mouse.X <= min.X + _grabSize.X && mouse.Y <= min.Y + _grabSize.Y;
        var free = (!over || ours) && !ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows) && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup)
            && !ImGui.IsAnyItemActive() && !io.WantTextInput && !_viewport.Hidden && !_viewport.OverGameUi && !_viewport.TextInput;
        Target? target = null;
        if (_dragging != null && bones.TryGetValue(_dragging, out var grabbed))
        {
            target = new(Sculptor.Tail?.Contains(grabbed.Name) == true ? grabbed : AtSkin(grabbed), mouse, _dragKind, _dragAxis, _dragHit);
            if (Modes.Has(Tools.Brush) && Prefs.Brush != BrushTool.Pull && _dragKind == GrabKind.Dot && !_turning)
            {
                var fresh = SurfaceUnderMouse(bones, mouse, s);
                if (fresh is { } hover)
                {
                    var flowing = Weights(hover.Bone, hover.Hit);
                    BrushEngine.Stabilize(flowing, _stroke, _brushAnchor, hover.Bone.Name, Prefs, io.DeltaTime);
                    _stroke = flowing;
                    _brushAnchor = hover.Bone.Name;
                    target = hover;
                }
                else { _stroke.Clear(); _brushAnchor = null; }
            }
        }
        else if (free)
        {
            if (gizmo != null) target = HandleUnderMouse(gizmo, mouse, s);
            if (target == null && points.Count > 0)
            {
                float best = radius * radius * 5.5f;
                foreach (var point in points)
                {
                    var d = Vector2.DistanceSquared(point.At, mouse);
                    if (d < best) { target = new(point.Bone, point.At); best = d; }
                }
            }
            if (target == null && Modes.Has(Tools.Surface)) target = SurfaceUnderMouse(bones, mouse, s);
        }
        if (TailSelected && points.Count > 0 && Sculptor.Tail is { } tail)
        {
            Vector2? prior = null;
            foreach (var joint in tail.Joints)
            {
                var match = points.Find(p => p.Bone.Name == joint.Name);
                if (match.Bone.Name == null) { prior=null; continue; }
                if (prior is { } p) draw.AddLine(p,match.At,Theme.U32(Theme.Accent,.72f),1.6f*s);
                prior=match.At;
            }
        }
        foreach (var (bone, at) in points)
        {
            var name = bone.Name;
            bool hot = target?.Bone.Name == name;
            var color = Sculptor.Locked.Contains(name) ? Theme.Warn : _selection.Contains(name) ? Theme.Accent :
                Sculptor.IsEdited(name) ? Theme.Good : new Vector4(.89f, .92f, 1, .85f);
            draw.AddCircleFilled(at, hot ? radius * 1.65f : radius, Theme.U32(Theme.Bg, .88f));
            draw.AddCircleFilled(at, hot ? radius * 1.25f : radius * .68f, Theme.U32(color));
            if (_selection.Contains(name) || Sculptor.Locked.Contains(name))
                draw.AddCircle(at, radius * 1.55f, Theme.U32(color), 0, 1.4f * s);
        }
        if (gizmo != null) DrawGizmo(draw, gizmo, target is { Kind: not GrabKind.Dot } g ? (g.Kind, g.Axis) : null, s);
        _grabHovered = false;
        if (target is not { } current)
        {
            if (_dragging != null) EndStroke(false);
            _grabMin = null;
            return;
        }
        // Hovering a whole feature needs no Smart Sculpting or brush edit weights.
        var weights = _dragging != null ? _stroke : Modes.Has(Tools.Brush) || io.MouseWheel != 0
            ? Weights(current.Bone, current.Hit) : null;
        if (current.Kind == GrabKind.Dot && Modes.Has(Tools.Surface))
        {
            var color = Sculptor.Locked.Contains(current.Bone.Name) ? Theme.Warn : Theme.Accent;
            if (Modes.Has(Tools.Brush)) PreviewBrush(current, weights!, draw, color, s);
            else if (Config.HighlightOpacity > 0) PreviewRegion(current, draw, color, s);
        }
        // A small transparent input region prevents camera movement only over a usable handle.
        var box = new Vector2(MathF.Max(radius * 4, 24 * s));
        _grabSize = box;
        var position = _dragging != null || current.Kind != GrabKind.Dot || current.Hit != null ? mouse - box / 2 : current.At - box / 2;
        _grabMin = position;
        ImGui.SetNextWindowPos(position);
        ImGui.SetNextWindowSize(box);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        var open = ImGui.Begin("##FormaGrab", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollWithMouse);
        try
        {
            if (!open) return;
            ImGui.InvisibleButton("##hit", box, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
            _grabHovered = ImGui.IsItemHovered() || ImGui.IsItemActive();
            if (_grabHovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.IsItemActivated())
            {
                _dragKind = current.Kind;
                _dragAxis = current.Axis;
                _dragHit = current.Hit;
                _turning = ImGui.IsMouseDown(ImGuiMouseButton.Right);
                _rightTravel = 0;
                _rightMoved = false;
                _skipStroke = false;
                var multi = Modes.Has(Tools.Multi) && (Prefs.MultiSelect || Held(EditorAction.AddSelection));
                if (_dragKind == GrabKind.Dot)
                {
                    if (multi && !_turning) Select(current.Bone.Name, true);
                    else if (!_selection.Contains(current.Bone.Name)) Select(current.Bone.Name, false);
                    else _selected = current.Bone.Name;
                }
                _dragging = current.Bone.Name;
                _brushAnchor = current.Bone.Name;
                _stroke = Weights(current.Bone, current.Hit);
                _grabOffset = (current.Hit?.Position ?? current.Bone.Model) - current.Bone.Model;
                if (_plugin.CameraAllowed && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                {
                    FocusOn(GroupOf(current.Bone.Name), bones, true);
                    _skipStroke = true;
                }
                if (!_turning && !_skipStroke && Sculptor.Editable) Sculptor.BeginGesture(Modes.Mode.ToString());
            }
            if (_dragging != null)
            {
                var held = ImGui.IsMouseDown(_turning ? ImGuiMouseButton.Right : ImGuiMouseButton.Left);
                if (held && ImGui.IsItemActive())
                {
                    if (!_skipStroke && Sculptor.Editable) Stroke(current, gizmo,
                        ImGui.IsItemActivated() ? Vector2.Zero : io.MouseDelta, mouse, io.DeltaTime);
                }
                else
                {
                    if (_turning && !_rightMoved)
                    {
                        _context = _dragging;
                        _requestedContext = true;
                    }
                    EndStroke(false);
                }
            }
            if (ImGui.IsItemHovered() && _dragging == null)
            {
                if (io.MouseWheel != 0 && !Held(EditorAction.CycleHit) && Sculptor.Editable)
                {
                    if ((DateTime.UtcNow - _lastWheelCheckpoint).TotalSeconds > .55) Sculptor.Checkpoint("Scale");
                    _lastWheelCheckpoint = DateTime.UtcNow;
                    if (!_selection.Contains(current.Bone.Name)) Select(current.Bone.Name, false);
                    var amount = io.MouseWheel * .03f * Prefs.Sensitivity;
                    ApplyScale(weights!, current.Kind == GrabKind.Arrow ? Axes[current.Axis] * amount : new Vector3(amount));
                }
                if (Config.ShowHints)
                {
                    var name = current.Bone.Name;
                    var label = Modes.Has(Tools.Expert) ? Label(name) + " · " + name :
                        Modes.Mode == EditorMode.Direct ? FeatureLabel.For(name) ?? RegionTitle(name) : RegionTitle(name);
                    var detail = current.Kind switch
                    {
                        GrabKind.Arrow => Loc.T("Drag along the axis. Scroll to resize."),
                        GrabKind.Ring => Loc.T("Drag to rotate around the axis."),
                        _ when _stack.Count > 1 && Modes.Has(Tools.Surface) && _stack.Contains(current.Bone.Name) => Loc.F("{0} + wheel · cycle overlapping areas", Config.Bindings[EditorAction.CycleHit]),
                        _ => _plugin.CameraAllowed ? Loc.T("Right-click for options · double-click to focus") : Loc.T("Right-click for options")
                    };
                    ImGui.SetTooltip(label + "\n" + detail);
                }
            }
        }
        finally { ImGui.End(); ImGui.PopStyleVar(2); }
    }

    private Vector2? ProjectForMask(Vector3 model)
    {
        if (_regionProjection is { } projection) return projection.Project(model);
        return _viewport.WorldToScreen(World(model), out var at, out _) && float.IsFinite(at.LengthSquared()) ? at : null;
    }

    private void PreviewRegion(Target current, ImDrawListPtr draw, Vector4 color, float s)
    {
        var sample = _skin.GetValueOrDefault(current.Bone.Name, current.Bone.Model);
        _regionProjection = _plugin.GameCompatible ? _viewport.CaptureRegion(_origin, _rootRotation, _rootScale, sample) : null;
        // A ray in model space divides by scale. Depth is a dot product and
        // requires the transpose of the world transform, multiplying by scale.
        var direction = _regionProjection?.Direction ??
            (_viewport.ModelRay(ImGui.GetMainViewport().Size * .5f, _origin, _rootRotation, _rootScale)?.Direction ?? default)
            * _rootScale * _rootScale;
        var picker = Sculptor.ByRestPose ? _surface.Current?.Picker : null;
        var region = HighlightRegion.For(current.Bone.Name);
        _projectForMask ??= ProjectForMask;
        if (_regionMask.Build(picker, region, current.Hit, new SurfaceFilter(Prefs), Sculptor.Rest, Sculptor.Live,
            _skin, direction, _projectForMask))
        {
            HighlightOverlay.Draw(draw, _regionMask.Corner, _regionMask.Step, _regionMask.Width, _regionMask.Height,
                _regionMask.Pixels, Theme.U32(color, Config.HighlightOpacity));
        }
        else if (!_regionMask.Occluded && _projectForMask(sample) is { } anchor)
        {
            // A single landmark cannot establish an outline. Mark the control itself.
            draw.AddCircle(anchor, 4 * s, Theme.U32(color, Config.HighlightOpacity), 24, 1.5f * s);
        }
    }

    private void PreviewBrush(Target current, Dictionary<string, float> weights, ImDrawListPtr draw, Vector4 color, float s)
    {
        var reach = Prefs.Radius;
        var at = current.At;
        var world = current.Bone.World;
        _highlights.Clear();
        if (current.Hit is { } hit && _surface.Current is { } surface && Config.HighlightOpacity > 0)
        {
            // Re-evaluate the exact contact on the posed mesh, including during a drag.
            if (surface.Picker.Highlight(hit, Sculptor.Rest, Sculptor.Live, weights, reach, _highlights) is { } center)
            {
                world = World(center);
                if (!_viewport.WorldToScreen(world, out at)) return;
            }
        }
        var ppm = PixelsPerMetre(world) * .7071f * (_rootScale.Length() / MathF.Sqrt(3));
        if (!float.IsFinite(ppm) || ppm <= 0 || !float.IsFinite(at.LengthSquared())) return;
        var radius = Math.Clamp(ppm * reach, 4 * s, 1200 * s);
        if (Config.HighlightOpacity > 0 && _highlight.Begin(at, radius))
        {
            _projected.Clear();
            foreach (var patch in _highlights)
            {
                if (Screen(patch.A, out var a) && Screen(patch.B, out var b) && Screen(patch.C, out var c))
                    _highlight.Add(a, b, c, patch.Weights);
            }
            var alpha = _highlight.Finish(Prefs.Hardness, true);
            HighlightOverlay.Draw(draw, _highlight.Corner, _highlight.Step, alpha, Theme.U32(color, Config.HighlightOpacity));
        }
        draw.AddCircle(at, radius, Theme.U32(color, .95f), 64, 1.4f * s);
        draw.AddCircle(at, MathF.Max(1f, radius * Prefs.Hardness), Theme.U32(color, .45f), 48, s);

        bool Screen(Vector3 vertex, out Vector2 point)
        {
            if (_projected.TryGetValue(vertex, out point)) return true;
            // Keep vertices just outside the viewport so the visible part doesn't pop.
            if (!_viewport.WorldToScreen(World(vertex), out point, out _) || !float.IsFinite(point.LengthSquared())) return false;
            _projected.Add(vertex, point);
            return true;
        }
    }

    private void Stroke(Target target, Gizmo? gizmo, Vector2 pixels, Vector2 mouse, float dt)
    {
        var delta = pixels * Prefs.Sensitivity * (Held(EditorAction.Fine) ? .1f : 1f);
        var bone = target.Bone;
        if (_turning)
        {
            _rightTravel += pixels.Length();
            if (_rightTravel < 4) return;
            if (!_rightMoved) Sculptor.BeginGesture("Rotate");
            _rightMoved = true;
            if (Camera(bone.World) is { } cam) ApplyTurn(_stroke, ToModel(cam.Away), delta.X * .01f);
            return;
        }
        if (_dragKind == GrabKind.Arrow && gizmo != null)
        {
            var axis = gizmo.Tip[_dragAxis] - gizmo.Centre;
            if (axis.LengthSquared() < 1) return;
            var amount = Vector2.Dot(delta, axis) / axis.LengthSquared();
            if (Prefs.Operation == Operation.Scale) ApplyScale(_stroke, Axes[_dragAxis] * amount * .35f);
            else ApplyMove(_stroke, ToModel(gizmo.World[_dragAxis] * gizmo.Length * amount));
            return;
        }
        if (_dragKind == GrabKind.Ring && gizmo != null)
        {
            var ring = gizmo.Ring[_dragAxis];
            int i = NearestOnRing(ring, mouse).Index;
            var tangent = ring[i + 1] - ring[i];
            if (tangent.LengthSquared() < 1e-4f) return;
            var angle = Vector2.Dot(delta, Vector2.Normalize(tangent)) / MathF.Max(Vector2.Distance(mouse, gizmo.Centre), 12 * Theme.S);
            ApplyTurn(_stroke, Sculptor.Axis(bone, _dragAxis, Prefs.Space, _rootRotation), angle);
            return;
        }
        if (pixels == Vector2.Zero && !Modes.Has(Tools.Brush)) return;
        if (Camera(bone.World) is not { } view) return;
        Vector3 motion;
        if (Held(EditorAction.Depth))
        {
            // At high magnification a fixed depth step can dwarf the visible drag.
            var step = .0004f;
            if (Modes.Mode == EditorMode.Direct && AnatomyGroups.IsFeature(bone.Name))
                step = Math.Min(step, view.Pixels(Vector2.UnitY).Length());
            motion = ToModel(view.Away) * (-delta.Y * step);
        }
        else motion = ToModel(view.Pixels(delta));
        if (Modes.Has(Tools.Brush))
        {
            BrushEngine.Stroke(Sculptor, Prefs, _stroke, motion, dt * (Held(EditorAction.Fine) ? .1f : 1f),
                target.Hit?.Position ?? _skin.GetValueOrDefault(bone.Name, bone.Model), target.Hit?.Normal, _skin, _rootRotation);
            return;
        }
        switch (Prefs.Operation)
        {
            case Operation.Scale:
                ApplyScale(_stroke, new Vector3((delta.X - delta.Y) * .005f));
                break;
            case Operation.Rotate:
                ApplyTurn(_stroke, ToModel(view.Away), (delta.X - delta.Y) * .009f);
                break;
            default:
                if (Prefs.BendTail && Sculptor.Tail?.Contains(bone.Name) == true &&
                    (!Modes.Has(Tools.Multi) || _selection.Count <= 1))
                {
                    Sculptor.BendTail(bone.Name,motion,Prefs,_rootRotation);
                    break;
                }
                // A lateral pull on a central torso joint widens the silhouette instead of pulling the spine sideways.
                if (Modes.Has(Tools.Smart) && Prefs.Smart && bone.Name is "j_kosi" or "j_sebo_a" or "j_sebo_b" or "j_sebo_c")
                {
                    var horizontal = Sculptor.Axis(bone, 0, AxisSpace.Body, _rootRotation);
                    var dx = Vector3.Dot(motion, horizontal);
                    var side = Vector3.Dot(_grabOffset, horizontal);
                    if (Math.Abs(side) > .012f)
                    {
                        ApplyScale(_stroke, new Vector3(MathF.Sign(side) * dx * 4, 0, 0));
                        motion -= dx * horizontal;
                    }
                }
                ApplyMove(_stroke, motion);
                break;
        }
    }
    private Vector3 _grabOffset;

    private void EndStroke(bool cancel)
    {
        if (cancel) Sculptor.CancelGesture(); else Sculptor.EndGesture();
        _dragging = null;
        _turning = false;
        _stroke.Clear();
        _dragHit = null;
        _grabMin = null;
    }

    private void ContextMenu(Dictionary<string, LiveBone> bones)
    {
        if (_requestedContext) { ImGui.OpenPopup("##regionOptions"); _requestedContext = false; }
        if (!ImGui.BeginPopup("##regionOptions")) return;
        try
        {
            if (_context == null || !bones.ContainsKey(_context)) return;
            var name = _context;
            ImGui.TextColored(Theme.Accent, RegionTitle(name));
            if (_plugin.CameraAllowed && ImGui.MenuItem(Loc.T("Focus area"))) FocusOn(GroupOf(name), bones, true);
            if (ImGui.MenuItem(Sculptor.Locked.Contains(name) ? Loc.T("Unmask") : Loc.T("Mask")))
            {
                Sculptor.Checkpoint("Mask");
                Sculptor.SetLocked(name, !Sculptor.Locked.Contains(name));
            }
            if (ImGui.MenuItem(Loc.T("Reset part")))
            {
                Sculptor.Checkpoint("Reset part");
                Sculptor.ResetBone(name);
            }
            if (Modes.Has(Tools.Points) && ImGui.MenuItem(Loc.T("Hide point")))
            {
                SetDotHidden(name, true);
            }
            if (ImGui.MenuItem(Loc.T("Precision"))) { Select(name, false); Switch(EditorMode.Precision); }
        }
        finally { ImGui.EndPopup(); }
    }
}
