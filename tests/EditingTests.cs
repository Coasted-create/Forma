using System.Numerics;
using Dalamud.Bindings.ImGui;
using Forma;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class EditingTests
{
    private static bool Close(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < .00001f;
    private static bool Turn(Vector3 a, Vector3 b) => Math.Abs(Quaternion.Dot(SculptMath.ToQuaternion(a), SculptMath.ToQuaternion(b))) > .99999f;

    internal static void Run(Action<string, bool> check, string root)
    {
        var config = new Configuration();
        config.Migrate();
        var modes = new EditorModeManager(config);
        var tools = new[] {Tools.Surface|Tools.Smart,Tools.Multi|Tools.Points,Tools.Multi|Tools.Points|Tools.Gizmo|Tools.Expert,
            Tools.Brush|Tools.Surface,Tools.Sliders,Tools.Multi|Tools.Sliders|Tools.Gizmo|Tools.Surface|Tools.Smart};
        var defaults = KeyChord.Defaults();
        foreach (var mode in Enum.GetValues<EditorMode>())
        {
            modes.Switch(mode);
            modes.Preferences.Sensitivity = 1 + .1f * (int)mode;
            check("mode: " + mode + " tool set and number binding", modes.Active == tools[(int)mode] &&
                (int)defaults[(EditorAction)mode].Key == (int)ImGuiKey.Key1 + (int)mode);
        }
        modes.Preferences.Custom = Tools.Gizmo;
        check("custom: standalone gizmo offers bone picker", modes.Has(Tools.Gizmo) && modes.Has(Tools.Expert));
        modes.Preferences.Custom = Tools.Gizmo | Tools.Surface | Tools.Sliders;
        modes.Preferences.FaceSlidersOnly = true;
        check("custom: rotation axes, face sliders and direct selection", !modes.Has(Tools.Points) && modes.Has(Tools.Surface) && modes.Has(Tools.Sliders));
        config.DefaultMode = EditorMode.Sculpt;
        modes.Start();
        check("mode: last selection remembered", modes.Mode == EditorMode.Custom);
        config.RememberMode = false;
        modes.Start();
        check("mode: personal default takes priority", modes.Mode == EditorMode.Sculpt && !modes.Preferences.FaceSlidersOnly);
        var saved = JsonConvert.DeserializeObject<Configuration>(JsonConvert.SerializeObject(config))!;
        saved.Migrate();
        check("mode: independent settings survive settings serialization", Enum.GetValues<EditorMode>().All(k =>
            saved.For(k).Sensitivity == 1 + .1f * (int)k) && saved.For(EditorMode.Custom).FaceSlidersOnly && saved.LastMode == config.LastMode);
        var filtered = new Configuration();
        filtered.For(EditorMode.Direct).Groups = FacePickingTests.FaceOnly().Groups;
        filtered.For(EditorMode.Sculpt).Groups = ["nose"];
        filtered.For(EditorMode.Points).Groups.Clear();
        var restored = JsonConvert.DeserializeObject<Configuration>(JsonConvert.SerializeObject(filtered))!;
        restored.Migrate();
        check("mode: reloading Whole face, nose-only and empty filters does not re-enable the head",
            restored.For(EditorMode.Direct).Groups.SetEquals(filtered.For(EditorMode.Direct).Groups) &&
            restored.For(EditorMode.Sculpt).Groups.SetEquals(["nose"]) &&
            restored.For(EditorMode.Points).Groups.Count == 0 &&
            restored.For(EditorMode.Custom).Groups.SetEquals(ModeSettings.DefaultGroups));
        var key = new KeyChord(ImGuiKey.A, true, false, true);
        check("keys: exact chord, modifier-only holds and disabled binding", key.Matches(true, false, true, true) &&
            !key.Matches(true, true, true, true) && !key.Matches(false, false, true, true) && !key.Matches(true, false, true, false) &&
            new KeyChord(ImGuiKey.None, Shift: true).Matches(true, true, false, false, true) && !default(KeyChord).Matches(false, false, false, true));
        saved.Bindings[EditorAction.Direct] = key;
        saved.Bindings[EditorAction.Points] = key;
        saved.Bindings[EditorAction.Precision] = new((ImGuiKey)987654);
        saved.For(EditorMode.Custom).Radius = float.NaN;
        saved.For(EditorMode.Custom).LockedAxes = 63;
        saved.LastMode = (EditorMode)9999;
        saved.Speed = float.PositiveInfinity;
        saved.Migrate();
        check("keys: remap, collision and invalid key migration", saved.Bindings[EditorAction.Direct] == key && saved.Bindings[EditorAction.Points] == default &&
            saved.Bindings[EditorAction.Precision] == defaults[EditorAction.Precision]);
        check("migration: invalid values repaired", saved.LastMode == EditorMode.Direct && saved.Speed == 1 &&
            saved.For(EditorMode.Custom).Radius == .04f && saved.For(EditorMode.Custom).LockedAxes == 7);
        var stable = true;
        foreach (float pitch in new[] { 90, -90, 89.999f, -89.999f, 91, -91, 180, 0 })
            for (int yaw = -180; yaw <= 180; yaw += 15)
                for (int roll = -180; roll <= 180; roll += 15)
                {
                    var v = new Vector3(yaw, pitch, roll);
                    stable &= Turn(v, SculptMath.ToEuler(SculptMath.ToQuaternion(v)));
                }
        check("precision: 5000 rotations including both pitch singularities", stable);

        var host = new TestEnvironment(Path.Combine(root, "editing"));
        using var e = new Sculptor(config, host);
        if (!e.Start()) throw new InvalidOperationException(e.Note);
        var bone = e.Live["j_f_eye_l"];
        const string twin = "j_f_eye_r";
        var nose = e.Live["j_f_hana"];
        var hip = e.Live["j_kosi"];
        var before = e.Document.Snapshot();
        e.BeginGesture("Direct");
        for (int i = 0; i < 20; i++) e.MoveModel(bone, new(.0001f, 0, 0));
        modes.Switch(EditorMode.Precision);
        e.EndGesture();
        var after = e.Document.Snapshot();
        check("history: one gesture for twenty direct edits", e.History.Count == 1 && after != before);
        check("mirror: lateral delta is reversed", Close(e.Get(bone.Name).Move, new(.002f, 0, 0)) && Close(e.Get(twin).Move, new(-.002f, 0, 0)));
        e.Undo();
        check("history: shared undo after mode switch", e.Document.Snapshot() == before && e.CanRedo);
        e.Redo();
        check("history: shared redo", e.Document.Snapshot() == after);
        e.BeginGesture("Sculpt");
        e.Scale(bone.Name, new(1.2f));
        e.CancelGesture();
        check("history: cancel restores full layer state", e.Document.Snapshot() == after && e.History.Count == 1);
        e.Undo();
        e.BeginGesture("Points");
        e.EndGesture();
        check("history: click without changes keeps redo", e.CanRedo && !e.CanUndo);
        e.Set(twin, new(.002f, .001f, 0), new(4, 5, 6), new(.8f, 1, 1));
        e.SetMirrored(bone, Vector3.Zero, Vector3.Zero, new(1.2f, 1, 1));
        var preserved = e.Get(twin);
        check("precision: scale retains asymmetric opposite offset and rotation", preserved.Move == new Vector3(.002f, .001f, 0) &&
            preserved.Turn == new Vector3(4, 5, 6) && Close(preserved.Size, new(.96f, 1, 1)));
        e.ResetLayer();
        config.AsymmetricRegions.Add(AnatomyGroups.GroupOf(bone.Name));
        e.MoveModel(bone, new(.001f, 0, 0));
        check("mirror: opt out by region", e.Get(twin).Move == Vector3.Zero && e.Get(bone.Name).Move.X > 0 && e.Mirrors(hip.Name));
        config.AsymmetricRegions.Clear();
        e.ResetLayer();
        e.Locked.Add(bone.Name);
        e.MoveModel(bone, new(.001f, 0, 0));
        e.TurnModel(bone, Vector3.UnitY, .02f);
        e.ScaleModel(bone, new(.1f));
        e.Scale(bone.Name, new(1.1f));
        check("mask: locked source cannot accidentally edit its twin", !e.HasChanges);
        e.Locked.Clear();
        e.Locked.Add(twin);
        e.MoveModel(bone, new(.001f, 0, 0));
        check("mask: locked opposite side not written", e.Get(bone.Name).Move.X > 0 && e.Get(twin).Move.X == 0);
        e.ResetLayer();
        e.Locked.Clear();
        e.SetSlider("eyes", .2f);
        var previous = TransformValue.Read(e.Compose()[twin]);
        e.Locked.Add(twin);
        e.SetSlider("eyes", 1);
        var changed = e.Compose();
        check("mask: previous slider influence held only on protected side", TransformValue.Read(changed[twin]) == previous &&
            TransformValue.Read(changed[bone.Name]) != previous);
        e.Locked.Clear();
        check("mask: no jump when unmasking", TransformValue.Read(e.Compose()[twin]) == previous);
        e.SetSlider("eyes", 0);
        check("mask: next adjustment clears held value", !e.HasChanges);
        var eyeSlider = Sculptor.Sliders.First(s => s.Key == "eyes");
        e.Symmetry = false;
        e.SetSlider("eyes", .75f, EditSide.Left);
        e.SetSlider("eyes", -.35f, EditSide.Right);
        var asym = e.Compose();
        check("sliders: independently edit and inspect left and right", TransformValue.Read(asym[bone.Name]).Size.X > 1 &&
            TransformValue.Read(asym[twin]).Size.X < 1 && e.SliderDisplay(eyeSlider, EditSide.Left) == .75f &&
            e.SliderDisplay(eyeSlider, EditSide.Right) == -.35f && e.IsEdited(twin));
        check("sliders: one-sided values survive sharing", JToken.DeepEquals(asym, e.Compose(LayerDocument.Parse(e.Document.Snapshot()))));
        e.SetSlider("eyes", 0, EditSide.Left);
        check("sliders: reset just one side", !e.IsEdited(bone.Name) && e.IsEdited(twin));
        e.Symmetry = true;
        e.SetSlider("eyes", 0, EditSide.Left);
        check("sliders: symmetry re-enabled rejoins sides on next edit", !e.HasChanges);
        var selection = new[] { bone.Name, twin, nose.Name };
        e.ApplyNumbers(bone, new(new(.001f, .002f, .003f), new(4, 6, 8), new(1.1f, 1.2f, 1.3f)), selection, 1, false);
        var numeric = e.Get(bone.Name);
        check("precision: X lock applies to motion, pitch and size on multiple selections", numeric.Move == new Vector3(0, .002f, .003f) &&
            numeric.Turn == new Vector3(4, 0, 8) && numeric.Size == new Vector3(1, 1.2f, 1.3f) && e.Get(nose.Name) == numeric);
        check("precision: selected twins transformed just once", Close(e.Get(twin).Size, numeric.Size));
        var angle = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        var posed = bone with { ModelRotation = angle };
        check("precision: local, body and world axes", Close(e.Axis(posed, 0, AxisSpace.Local, angle), Vector3.UnitY) &&
            Close(e.Axis(posed, 0, AxisSpace.World, angle), -Vector3.UnitY) &&
            Close(e.Axis(bone, 0, AxisSpace.Body, angle), Vector3.UnitX));
        var options = new ModeSettings { Space = AxisSpace.World, LockedAxes = 5 };
        check("precision: constraint projected in world frame", Close(e.Constrain(posed, Vector3.One, options, angle), Vector3.UnitX));
        e.ResetLayer();
        e.ScaleAxis(bone, new(.1f), options, angle);
        check("precision: locked axis scaling accounts for actor rotation", Close(e.Get(bone.Name).Size, new(MathF.Exp(.1f), 1, 1)));
        e.ResetLayer();
        e.Set(nose.Name, new(9f), new(160f), new(20f));
        check("limits: natural facial motion, rotation and scale", e.AtLimit(nose.Name) &&
            e.Get(nose.Name).Move.Length() < .0071f && e.Get(nose.Name).Turn.X <= 25 && e.Get(nose.Name).Size.X <= 1.6f);
        config.Natural = false;
        e.Set(nose.Name, new(9f), new(260f), new(120f));
        check("limits: hard safety with natural limits off", e.Get(nose.Name) == (Vector3.One, new Vector3(180), new Vector3(6)));
        e.Set(nose.Name, new(float.NaN), Vector3.Zero, Vector3.One);
        check("limits: reject nonfinite edit", e.Get(nose.Name).Move == Vector3.One);
        config.Natural = true;
        e.ResetLayer();
        var weights = SmartSculptService.Weights(hip, e.Live, [new("j_kosi", .75f), new("iv_shiri_l", .25f)], .55f, true);
        check("smart: anatomical neighbors and triangle weights", weights[hip.Name] == 1 && weights["iv_shiri_l"] is > 0 and < 1 &&
            weights.ContainsKey("j_sebo_a") && !weights.ContainsKey("n_root"));
        var only = SmartSculptService.Weights(hip, e.Live, null, .7f, false, selection);
        check("points: exact multi-selection without spread", only.Count == 4 && only.Values.All(w => w == 1));
        check("smart: mirrored pairs de-duplicated by greatest weight", SmartSculptService.Unique(
            new Dictionary<string, float> { { bone.Name, .25f }, { twin, .75f } }, e.Live, e.Mirrors).Single() == (e.Live[twin], .75f));
        check("brush: soft edge, hard center and boundary", BrushEngine.Falloff(.5f, 1, 0) == .5f && BrushEngine.Falloff(.5f, 1, .6f) == 1 &&
            BrushEngine.Falloff(1, 1, 1) == 0 && BrushEngine.Falloff(0, 0, 0) == 0);
        var brush = new ModeSettings { Strength = .8f, Radius = .035f };
        var painted = BrushEngine.Weights(nose, nose.Model, e.Live, new Dictionary<string, Vector3>(), brush, [new(hip.Name, .24f)]);
        check("brush: falloff includes geometry distant from pivot", painted[nose.Name] == 1 && painted.ContainsKey("j_f_uhana") &&
            painted[hip.Name] == .24f && !painted.ContainsKey("n_root"));
        var target = new Dictionary<string, float> { { bone.Name, 1 } };
        void Stroke(BrushTool tool)
        {
            brush.Brush = tool;
            BrushEngine.Stroke(e, brush, target, new(.001f, 0, 0), .04f);
        }
        Stroke(BrushTool.Mask);
        Stroke(BrushTool.Inflate);
        check("brush: symmetric mask protects both sides", e.Locked.SetEquals([bone.Name, twin]) && !e.HasChanges);
        Stroke(BrushTool.Unmask);
        Stroke(BrushTool.Pull);
        check("brush: symmetric pull and unmask", e.Locked.Count == 0 && e.Get(bone.Name).Move.X > 0 && e.Get(twin).Move.X < 0);
        Stroke(BrushTool.Inflate);
        check("brush: inflate", e.Get(bone.Name).Size.X > 1);
        Stroke(BrushTool.Shrink);
        check("brush: shrink reverses inflation", Close(e.Get(bone.Name).Size, Vector3.One));
        var length = e.Get(bone.Name).Move.Length();
        Stroke(BrushTool.Smooth);
        check("brush: smooth isolated influence toward neutral", e.Get(bone.Name).Move.Length() < length);
        e.ResetLayer();
        e.EvolveStart(new HashSet<string> { "nose", "eyes" }, 1, 4);
        check("variations: first set", e.Evolving && e.EvolveCount == 4 && e.EvolveRound == 1);
        e.EvolveShow(2);
        var chosen = e.Layer.Hand.DeepClone();
        e.EvolvePick();
        check("variations: next generation", e.EvolveCount == 4 && e.EvolveRound == 2);
        e.EvolveAgain();
        e.EvolveEnd(false);
        check("variations: cancel retains last explicit choice", !e.Evolving && JToken.DeepEquals(chosen, e.Layer.Hand));
        e.ResetLayer();
        var tree = e.Live.ToDictionary();
        tree["a"] = bone with { Name = "a", Parent = "b" };
        tree["b"] = bone with { Name = "b", Parent = "a" };
        tree["orphan"] = bone with { Name = "orphan", Parent = "missing" };
        var ordered = BodyTree.Order(tree, _ => true);
        check("hierarchy: full coverage including cycle and extra bones", ordered.Count == tree.Count && ordered.Select(x => x.Bone.Name).Distinct().Count() == tree.Count);
        foreach (var name in SculptBones.Table.Keys)
        {
            if (tree.ContainsKey(name)) continue;
            var at = new Vector3(name.EndsWith("_r") ? -.02f : .02f, 1.59f, .08f);
            tree[name] = new(name, at, at, Quaternion.Identity);
        }
        e.Live = tree;
        check("sliders: unique identifiers and working presets", Sculptor.Sliders.Select(x => x.Key).Distinct().Count() == Sculptor.Sliders.Length &&
            Sculptor.Presets.All(p => p.Moves.All(m => Sculptor.Sliders.Any(s => s.Key == m.Slider))));
        foreach (var slider in Sculptor.Sliders)
        {
            e.SetSlider(slider.Key, 1);
            var evaluated = e.EvaluateLayer(e.Layer);
            var effect = evaluated.Properties().Any(p => TransformValue.Read(p.Value) != TransformValue.Identity);
            check("slider: " + slider.Key + " changes at least one bone on reference rig", effect);
            e.SetSlider(slider.Key, 0);
        }
        check("sliders: reset returns to baseline", !e.HasChanges);
        e.Stop();
    }
}
