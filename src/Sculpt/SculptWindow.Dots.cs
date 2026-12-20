// Modified for Forma, based on Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Forma;

/// <summary> The dots on the character: which ones show, how they are drawn, and what the mouse does with them. </summary>
public sealed partial class SculptWindow
{
    private static readonly string[] FaceGroups = { "lips", "eyes", "brows", "nose", "cheeks", "jaw", "teeth", "face" };
    private static readonly string[] BodyGroups = { "ears", "chest", "torso", "arms", "hands", "legs", "feet", "tail" };
    private static readonly string[] OtherGroups = { "hair", "clothes", "other" };

    private static string GroupOf(string bone) => AnatomyGroups.GroupOf(bone);

    private static string GroupLabel(string group)
        => group switch
        {
            "lips" => Loc.T("Lips"),
            "eyes" => Loc.T("Eyes"),
            "brows" => Loc.T("Brows"),
            "nose" => Loc.T("Nose"),
            "cheeks" => Loc.T("Cheeks"),
            "jaw" => Loc.T("Jaw"),
            "teeth" => Loc.T("Teeth, tongue"),
            "face" => Loc.T("Rest of the face"),
            "ears" => Loc.T("Ears"),
            "chest" => Loc.T("Chest"),
            "torso" => Loc.T("Torso, head"),
            "arms" => Loc.T("Arms"),
            "hands" => Loc.T("Fingers"),
            "legs" => Loc.T("Legs"),
            "feet" => Loc.T("Feet"),
            "tail" => Loc.T("Tail"),
            "hair" => Loc.T("Hair"),
            "clothes" => Loc.T("Clothes"),
            _ => Loc.T("Everything else"),
        };

    private HashSet<string> ShownGroups => Config.Dots;

    /// <summary> Where a dot may go when another part's dot is in its exact place: below, above, then to the sides. </summary>
    private static readonly Vector2[] Beside = { new(0, 1), new(0, -1), new(1, 0), new(-1, 0), new(1, 1), new(-1, 1), new(1, -1), new(-1, -1) };

    private bool Shown(string bone)
        => (Prefs.FocusGroup?.Contains(bone) ?? ShownGroups.Contains(GroupOf(bone))) && !Config.HiddenDots.Contains(bone);

    /// <summary> Hides or shows the dot of one part (and of its twin on the other side while both sides go together). </summary>
    private void SetDotHidden(string bone, bool hidden)
    {
        foreach (var name in new[] { bone, Sculptor.Mirrors(bone) ? SculptBones.MirrorOf(bone) : null })
        {
            if (name is null)
                continue;
            if (hidden)
                Config.HiddenDots.Add(name);
            else
                Config.HiddenDots.Remove(name);
        }

        if (hidden)
        {
            _selection.RemoveWhere(Config.HiddenDots.Contains);
            if (_selected != null && !_selection.Contains(_selected)) _selected = _selection.FirstOrDefault();
        }
        _plugin.SaveConfig();
    }

    private static bool IsFace(string bone)
        => Array.IndexOf(FaceGroups, GroupOf(bone)) >= 0;

    private static string Label(string bone)
        => SculptBones.Info(bone) is { } info ? Loc.T(info.Display) : bone;

    /// <summary> How parts show (glow or dots), the map to pick an area, and every area as a button for the rest. </summary>
    private void DrawDotFilter(Dictionary<string, LiveBone> bones, float s)
    {
        DrawMap(bones, s);

        ImGui.Spacing();
        if (ImGui.SmallButton(Loc.T("Face") + "##dotsface"))
            ShowOnly(FaceGroups);
        Tip(Loc.T("Only face controls."));
        ImGui.SameLine(0, 4 * s);
        if (ImGui.SmallButton(Loc.T("Body") + "##dotsbody"))
            ShowOnly(BodyGroups);
        Tip(Loc.T("Only body controls."));
        if (ImGui.SmallButton(Loc.T("All") + "##dotsboth"))
            ShowOnly(FaceGroups.Concat(BodyGroups).Concat(OtherGroups));
        ImGui.SameLine(0, 4 * s);
        if (ImGui.SmallButton(Loc.T("None") + "##dotsnone"))
            ShowOnly(Array.Empty<string>());
        if (Theme.Button(Loc.T("Workbench"), new Vector2(0, 0), _benchOpen ? Theme.Kind.Primary : Theme.Kind.Secondary, Dalamud.Interface.FontAwesomeIcon.Cube, true, "##bench"))
        {
            if (_benchOpen)
                CloseWorkbench();
            else
                _benchOpen = true;
        }

        Tip(Loc.T("A window with your head as a plain clay model: turn it freely, come as close as you like, and take hold of the skin itself. Your character in the game changes along."));

        var all = ImGui.TreeNodeEx(Loc.T("Every area as a button") + "###allareas", ImGuiTreeNodeFlags.SpanAvailWidth);
        Tip(Loc.T("Also the areas that are not on the map: teeth and tongue, hair, clothes, and what has no name."));
        if (all)
        {
            var width = ImGui.GetContentRegionAvail().X;
            var x = 0f;
            foreach (var group in FaceGroups.Concat(BodyGroups).Concat(OtherGroups))
            {
                var label = GroupLabel(group);
                var w = ImGui.CalcTextSize(label).X + ImGui.GetStyle().FramePadding.X * 2 + 6 * s;
                if (x > 0 && x + w > width)
                    x = 0;
                else if (x > 0)
                    ImGui.SameLine(0, 4 * s);
                x += w + 4 * s;

                var on = ShownGroups.Contains(group);
                ImGui.PushStyleColor(ImGuiCol.Button, on ? Theme.AccentDeep : Theme.Card);
                ImGui.PushStyleColor(ImGuiCol.Text, on ? new Vector4(1, 1, 1, 1) : Theme.Muted);
                if (ImGui.SmallButton(label + "##dots" + group))
                {
                    if (!ShownGroups.Remove(group))
                        ShownGroups.Add(group);
                    _plugin.SaveConfig();
                }

                ImGui.PopStyleColor(2);
                if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                    ShowOnly(new[] { group });
            }

            ImGui.TextColored(Theme.Faint, Loc.T("right-click a part: only that one"));
            ImGui.TreePop();
        }

        // single dots you hid
        if (Config.HiddenDots.Count > 0)
        {
            ImGui.TextColored(Theme.Faint, Loc.F("{0} single dot(s) hidden", Config.HiddenDots.Count));
            Tip(string.Join("\n", Config.HiddenDots.Select(Label).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Take(40)));
            ImGui.SameLine();
            if (ImGui.SmallButton(Loc.T("Show them again") + "##unhidedots"))
            {
                Config.HiddenDots.Clear();
                _plugin.SaveConfig();
            }

            if (Config.HiddenDots.Count > 0 && ImGui.TreeNode(Loc.T("Restore individual points")))
            {
                foreach (var name in Config.HiddenDots.OrderBy(Label).ToArray())
                    if (ImGui.Selectable(Label(name) + "##restore" + name))
                    {
                        Config.HiddenDots.Remove(name);
                        ShownGroups.Add(GroupOf(name));
                        _plugin.SaveConfig();
                    }
                ImGui.TreePop();
            }
        }
    }

    /// <summary>
    /// How many pixels a metre covers at a point (a perspective camera draws near things larger): comparing two points
    /// says which one is nearer to you, without knowing anything about the camera.
    /// </summary>
    private float PixelsPerMetre(Vector3 at)
    {
        var gui = _viewport;
        const float e = 0.03f;
        gui.WorldToScreen(at, out var p0);
        gui.WorldToScreen(at + new Vector3(e, 0, 0), out var px);
        gui.WorldToScreen(at + new Vector3(0, e, 0), out var py);
        gui.WorldToScreen(at + new Vector3(0, 0, e), out var pz);
        return MathF.Sqrt(Vector2.DistanceSquared(px, p0) + Vector2.DistanceSquared(py, p0) + Vector2.DistanceSquared(pz, p0)) / e;
    }

    /// <summary> A point inside the head, for telling the near half of the face from the far half (null: no head bone). </summary>
    private static Vector3? HeadCentre(Dictionary<string, LiveBone> bones)
    {
        if (!bones.TryGetValue("j_kao", out var head))
            return null;
        var sum = Vector3.Zero;
        var count = 0;
        foreach (var bone in bones.Values)
            if (IsFace(bone.Name))
            {
                sum += bone.World;
                count++;
            }

        if (count < 4)
            return null;
        var face = sum / count;
        // The face bones sit on the front of the face, the head bone further back at the base of the skull: a point at the
        // height of the face, a hand's width behind it, is inside the head whichever way it is turned.
        var back = (head.World - face) with { Y = 0 };
        if (back.LengthSquared() < 1e-6f)
            return null;
        var depth = MathF.Max(Vector3.Distance(head.World, face) * 0.75f, 0.03f);
        return face + Vector3.Normalize(back) * depth;
    }

    private enum GrabKind
    {
        Dot,
        Arrow,
        Ring,
    }

    private GrabKind _dragKind;
    private int _dragAxis;

    private static readonly Vector4[] AxisColours = { new(0.96f, 0.38f, 0.44f, 1f), new(0.47f, 0.86f, 0.52f, 1f), new(0.42f, 0.63f, 1f, 1f) };
    private static readonly Vector3[] Axes = { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ };

    private static string AxisName(int axis)
        => axis switch
        {
            0 => Loc.T("left and right"),
            1 => Loc.T("up and down"),
            _ => Loc.T("front and back"),
        };

    /// <summary>
    /// The arrows and rings on the part you hold: three directions of the model (side, up, front), each with an arrow to
    /// move along it and a ring to turn around it. Where things are on screen, for drawing and for the mouse.
    /// </summary>
    private sealed class Gizmo
    {
        public LiveBone Bone;
        public Vector2 Centre;
        public float Length;                       // of an arrow, in metres
        public readonly Vector3[] World = new Vector3[3]; // the three directions in the world
        public readonly Vector2[] Tip = new Vector2[3];
        public readonly bool[] TipUsable = new bool[3];
        public readonly Vector2[][] Ring = new Vector2[3][];
    }

    private Gizmo? BuildGizmo(LiveBone bone, float s)
    {
        var gui = _viewport;
        if (!gui.WorldToScreen(bone.World, out var centre))
            return null;
        var perMetre = PixelsPerMetre(bone.World);
        if (perMetre < 1f)
            return null;
        var gizmo = new Gizmo { Bone = bone, Centre = centre, Length = Math.Clamp(70f * s * 1.5f / perMetre, 0.004f, 0.8f) };
        for (var a = 0; a < 3; ++a)
            gizmo.World[a] = Vector3.Transform(Sculptor.Axis(bone, a, Prefs.Space, _rootRotation), _rootRotation); // the part's own side, up and front
        for (var a = 0; a < 3; ++a)
        {
            gui.WorldToScreen(bone.World + gizmo.World[a] * gizmo.Length, out gizmo.Tip[a]);
            // an arrow that points at you (or away) is a stub on screen: shown faintly, not for grabbing
            gizmo.TipUsable[a] = Vector2.Distance(gizmo.Tip[a], centre) >= 16f * s;

            // the ring around this direction lies in the plane of the other two; going round it is a turn the right-handed way
            var u = gizmo.World[(a + 1) % 3];
            var v = gizmo.World[(a + 2) % 3];
            const int steps = 40;
            var ring = new Vector2[steps + 1];
            for (var i = 0; i <= steps; ++i)
            {
                var angle = i * MathF.Tau / steps;
                gui.WorldToScreen(bone.World + (u * MathF.Cos(angle) + v * MathF.Sin(angle)) * gizmo.Length * 0.72f, out ring[i]);
            }

            gizmo.Ring[a] = ring;
        }

        return gizmo;
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var t = ab.LengthSquared() < 1e-6f ? 0f : Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f);
        return Vector2.Distance(p, a + ab * t);
    }

    private static (int Index, float Distance) NearestOnRing(Vector2[] ring, Vector2 p)
    {
        var best = 0;
        var bestD = float.MaxValue;
        for (var i = 0; i + 1 < ring.Length; ++i)
        {
            var d = DistanceToSegment(p, ring[i], ring[i + 1]);
            if (d < bestD)
            {
                bestD = d;
                best = i;
            }
        }

        return (best, bestD);
    }

    private void DrawGizmo(ImDrawListPtr draw, Gizmo gizmo, (GrabKind Kind, int Axis)? hot, float s)
    {
        for (var a = 0; a < 3; ++a)
        {
            if ((Prefs.LockedAxes & (1 << a)) != 0) continue;
            var colour = AxisColours[a];
            var ringHot = hot is { Kind: GrabKind.Ring } r && r.Axis == a;
            var ring = gizmo.Ring[a];
            var ringCol = Theme.U32(colour with { W = ringHot ? 1f : 0.55f });
            for (var i = 0; i + 1 < ring.Length; ++i)
                draw.AddLine(ring[i], ring[i + 1], ringCol, (ringHot ? 3f : 1.5f) * s);
        }

        for (var a = 0; a < 3; ++a)
        {
            if ((Prefs.LockedAxes & (1 << a)) != 0) continue;
            var colour = AxisColours[a];
            var arrowHot = hot is { Kind: GrabKind.Arrow } h && h.Axis == a;
            var usable = gizmo.TipUsable[a];
            var col = Theme.U32(colour with { W = usable ? 1f : 0.35f });
            draw.AddLine(gizmo.Centre, gizmo.Tip[a], Theme.U32(new Vector4(0, 0, 0, usable ? 0.5f : 0.2f)), (arrowHot ? 5.5f : 4f) * s);
            draw.AddLine(gizmo.Centre, gizmo.Tip[a], col, (arrowHot ? 3.5f : 2f) * s);
            draw.AddCircleFilled(gizmo.Tip[a], (arrowHot ? 7.5f : 5.5f) * s, Theme.U32(new Vector4(0, 0, 0, usable ? 0.55f : 0.2f)));
            if (Prefs.Operation == Operation.Scale)
                draw.AddRectFilled(gizmo.Tip[a] - new Vector2(5 * s), gizmo.Tip[a] + new Vector2(5 * s), col);
            else draw.AddCircleFilled(gizmo.Tip[a], (arrowHot ? 6f : 4f) * s, col);
        }
    }

    private Vector3 ToModel(Vector3 world)
        => Vector3.Transform(world, Quaternion.Inverse(_rootRotation)) / SafeScale(_rootScale);

    /// <summary>
    /// The part with its place moved onto the skin it moves (when the head's model is loaded and knows that part): the
    /// dot, the glow and the arrows then sit where you see the change, not on the point the part turns around.
    /// </summary>
    private LiveBone AtSkin(LiveBone bone)
        => _skin.TryGetValue(bone.Name, out var model)
            ? bone with { World = bone.World + Vector3.Transform((model - bone.Model) * _rootScale, _rootRotation) }
            : bone;

    /// <summary> Per frame: where each part's skin is, in the model's space (empty until the head is loaded). </summary>
    private readonly Dictionary<string, Vector3> _skin = new(StringComparer.Ordinal);

    private void SkinTick(Dictionary<string, LiveBone> bones)
    {
        _skin.Clear();
        if (!Config.SkinDots) return;
        if (_surface.Current is { } result)
            foreach (var (name, point) in result.Anchors)
                if (bones.TryGetValue(name, out var live) && Sculptor.Rest.TryGetValue(name, out var rest) &&
                    Vector3.Distance(rest.Position, point) < .25f)
                    _skin[name] = Bench.Carry(point, rest, live);

        // Full-body decoding already supplies face anchors on compatible rigs. Only
        // read the head separately for its workbench or as a fallback for missing anchors.
        if (!_benchOpen && (_surface.Loading || _skin.Keys.Any(IsFace))) return;
        _bench ??= new Workbench(_plugin);
        if (!_bench.Ready && !_bench.Loading && _bench.Problem.Length == 0)
            _bench.Load(Sculptor.Address);
        if (!_bench.Ready)
            return;
        foreach (var bone in bones.Values)
            if (_bench.SkinSpot(bone, out var model))
                _skin[bone.Name] = model;
    }

    /// <summary> How much of a drag a neighbour takes: 1 at the grabbed part, falling to 0 at the brush's edge. </summary>
    private float BrushWeight(LiveBone grabbed, LiveBone other, float brush)
    {
        if (brush <= 0 || IsFace(grabbed.Name) != IsFace(other.Name) || SculptBones.Info(other.Name) is not { Standard: true })
            return 0;

        // how far apart the two are: by the skin they move where that is known, else by the bones themselves
        var known = _skin.TryGetValue(grabbed.Name, out var a) & _skin.TryGetValue(other.Name, out var b);
        var d = known ? Vector3.Distance(a, b) : Vector3.Distance(grabbed.Model, other.Model);

        // Bones in the very same spot are not neighbours: they are different parts that turn around one point (every
        // eyelid part and the iris sit in the middle of the eye). Taking them along would move the whole eye as one.
        if (d >= brush || !known && d < 0.003f)
            return 0;
        var f = 1f - d / brush;
        return f * f;
    }

    /// <summary> Moves the grabbed part and, with a brush, its neighbours; twins follow mirrored. </summary>
    private void Drag(LiveBone grabbed, Vector3 model, Dictionary<string, LiveBone> bones, float brush)
    {
        if (brush <= 0)
        {
            Sculptor.MoveModel(grabbed, model);
            return;
        }

        // one side only (the twins are mirrored below), so a part and its twin are never both moved twice
        var side = MathF.Abs(grabbed.Model.X) < 0.002f ? 0 : MathF.Sign(grabbed.Model.X);
        var moved = new HashSet<string>(StringComparer.Ordinal);
        foreach (var bone in bones.Values)
        {
            var w = bone.Name == grabbed.Name ? 1f : BrushWeight(grabbed, bone, brush);
            if (w <= 0)
                continue;
            var twin = SculptBones.MirrorOf(bone.Name);
            if (Sculptor.Mirrors(bone.Name) && side != 0 && twin is not null && MathF.Sign(bone.Model.X) != side)
                continue;
            if (!moved.Add(bone.Name))
                continue;
            Sculptor.Nudge(bone, model * w);
            if (Sculptor.Mirrors(bone.Name) && twin is not null && bones.TryGetValue(twin, out var other) && moved.Add(twin))
                Sculptor.NudgeTwin(bone, other, model * w);
        }
    }

    private static Vector3 SafeScale(Vector3 v)
        => new(MathF.Abs(v.X) < 1e-4f ? 1 : v.X, MathF.Abs(v.Y) < 1e-4f ? 1 : v.Y, MathF.Abs(v.Z) < 1e-4f ? 1 : v.Z);

    /// <summary> How the screen relates to the world at one point, found by projecting small steps (no camera maths). </summary>
    private readonly record struct CameraAt(Vector2 Jx, Vector2 Jy, Vector2 Jz, Vector3 Away)
    {
        /// <summary> The move in the world that makes the point travel these pixels, staying in the plane you look at. </summary>
        public Vector3 Pixels(Vector2 pixels)
        {
            var a = Jx.X * Jx.X + Jy.X * Jy.X + Jz.X * Jz.X;
            var b = Jx.X * Jx.Y + Jy.X * Jy.Y + Jz.X * Jz.Y;
            var c = Jx.Y * Jx.Y + Jy.Y * Jy.Y + Jz.Y * Jz.Y;
            var det = a * c - b * b;
            if (MathF.Abs(det) < 1e-3f)
                return Vector3.Zero;
            var u = (c * pixels.X - b * pixels.Y) / det;
            var v = (-b * pixels.X + a * pixels.Y) / det;
            var d = new Vector3(Jx.X * u + Jx.Y * v, Jy.X * u + Jy.Y * v, Jz.X * u + Jz.Y * v);
            return d.Length() > 0.2f ? Vector3.Zero : d;
        }
    }

    private CameraAt? Camera(Vector3 at)
    {
        var gui = _viewport;
        const float e = 0.02f;
        // A visible patch can have its joint or derivative samples just
        // outside the viewport. Only points behind the camera are unusable.
        if (!gui.WorldToScreen(at, out var p0, out _) ||
            !gui.WorldToScreen(at + new Vector3(e, 0, 0), out var px, out _) ||
            !gui.WorldToScreen(at + new Vector3(0, e, 0), out var py, out _) ||
            !gui.WorldToScreen(at + new Vector3(0, 0, e), out var pz, out _) ||
            !float.IsFinite(p0.LengthSquared() + px.LengthSquared() + py.LengthSquared() + pz.LengthSquared()))
            return null;
        var jx = (px - p0) / e;
        var jy = (py - p0) / e;
        var jz = (pz - p0) / e;

        // the direction that does not move on screen is the line you look down; which way along it is "away" is told by
        // perspective: a step away makes things smaller
        var n = Vector3.Cross(new Vector3(jx.X, jy.X, jz.X), new Vector3(jx.Y, jy.Y, jz.Y));
        n = n.LengthSquared() < 1e-6f ? Vector3.UnitZ : Vector3.Normalize(n);
        if (PixelsPerMetre(at + n * 0.25f) > PixelsPerMetre(at))
            n = -n;
        return new CameraAt(jx, jy, jz, n);
    }
}
