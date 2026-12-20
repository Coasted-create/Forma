using System.Numerics;
using Forma;

internal static class AssistantEditTests
{
    internal static void Run(Action<string, bool> check)
    {
        var scratch = Directory.CreateTempSubdirectory("Forma-assistant-");
        try
        {
            var host = new TestEnvironment(scratch.FullName);
            var config = new Configuration { Symmetry = false };
            using var editor = new Sculptor(config, host);
            const string left = "j_f_eye_l", right = "j_f_eye_r", nose = "j_f_hana";
            var change = new AssistantBone(left, new(1, 2, 0), new(10, 4, 3), new(5, -4, 0), true);
            var request = new AssistantEdit("Eyes and nose", new() { ["nose"] = .25f }, [change]);
            AssistantEdit Bone(AssistantBone bone) => new("Detail", [], [bone]);
            void Reject(string reason, AssistantEdit edit)
            {
                var before = editor.Document.Snapshot();
                var state = (editor.Revision, editor.History.Count, editor.CanRedo, editor.InGesture, host.Ipc.Sent.Count);
                var error = editor.ApplyAssistant(edit);
                check("assistant: reject " + reason + " atomically", !string.IsNullOrWhiteSpace(error) &&
                    before == editor.Document.Snapshot() &&
                    state == (editor.Revision, editor.History.Count, editor.CanRedo, editor.InGesture, host.Ipc.Sent.Count));
            }
            Reject("inactive session", request);
            if (!editor.Start()) throw new InvalidOperationException(editor.Note);
            var original = host.Ipc.Json;
            editor.Set(right, new(.0002f, 0, 0), default, Vector3.One);
            var initial = editor.Document.Snapshot();
            var revision = editor.Revision;
            var error = editor.ApplyAssistant(request);
            check("assistant: one mixed request adds one editable layer and one undo record",
                error == null && editor.Layer.Name == "Assistant · Eyes and nose" && editor.Layer.Editable &&
                editor.Document.Layers.Count == 2 && editor.History.Count == 1 && editor.Revision == revision + 1 &&
                editor.SliderValue("nose") == .25f && editor.Layer.Hand.Count == 2 && host.Ipc.Sent.Count == 0);
            var after = editor.Document.Snapshot();
            var pair = editor.Get(right);
            check("assistant: explicit mirror uses mm, local yaw/pitch/roll and percentage deltas",
                Vector3.Distance(pair.Move, new(-.001f, .002f, 0)) < 1e-7f &&
                Vector3.Distance(pair.Turn, new(-10, 4, -3)) < .0001f &&
                Vector3.Distance(pair.Size, new(1.05f, .96f, 1)) < .00001f && !config.Symmetry);
            editor.Update(Environment.TickCount64 + 100);
            check("assistant: temporary preview preserves baseline and existing asymmetric offset",
                host.Ipc.Sent.Count == 1 && host.Ipc.Temporary != null && host.Ipc.Json == original &&
                Math.Abs(TransformValue.Read(editor.Compose()[right]).Move.X + .0008f) < 1e-7f);
            editor.Undo();
            check("assistant: one undo restores selected layer and previous values", initial == editor.Document.Snapshot());
            CheckRefinement(check, scratch.FullName);
            Reject("duplicate bone", request with { Bones = [change with { Mirror = false }, change] });
            Reject("overlapping mirror target", request with { Bones = [change, change with { Name = right }] });
            Reject("missing mirror", Bone(change with { Name = nose }));
            Reject("unavailable bone", Bone(change with { Name = "missing" }));
            Reject("invalid title", request with { Title = "bad##id" });
            Reject("empty edit", new("Empty", [], []));
            Reject("identity transform", Bone(new(nose, default, default, default, false)));
            Reject("excessive facial movement", Bone(change with { MoveMm = new(5.1f, 0, 0) }));
            Reject("excessive body movement", Bone(change with { Name = "j_te_l", MoveMm = new(0, -21, 0) }));
            Reject("oversized rotation", Bone(change with { TurnDeg = new(0, 16, 0) }));
            Reject("oversized scaling", Bone(change with { ScalePct = new(0, 0, -21) }));
            Reject("nonfinite movement", Bone(change with { MoveMm = new(float.NaN) }));
            Reject("invalid slider", request with { Sliders = new() { ["nose"] = 1.1f } });
            Reject("nonfinite slider", request with { Sliders = new() { ["nose"] = float.PositiveInfinity } });
            Reject("unavailable slider", request with { Sliders = new() { ["ears"] = .1f } });
            Reject("unknown slider", request with { Sliders = new() { ["missing"] = .1f } });
            editor.Locked.Add(right);
            Reject("masked mirror", request);
            editor.Locked.Clear();
            editor.Locked.Add("j_f_hana_r");
            Reject("one protected slider target", request);
            editor.Locked.Clear();
            editor.BeginGesture("Direct");
            Reject("concurrent drag", request);
            editor.EndGesture();
            editor.ShowOriginal = true;
            Reject("original view", request);
            editor.ShowOriginal = false;
            host.Ipc.Local = null;
            Reject("changed actor", request);
            host.Ipc.Local = Provider.Player;
            editor.Redo();
            check("assistant: failures preserve redo of the entire mixed layer", after == editor.Document.Snapshot());
            editor.Undo();
            config.Symmetry = true;
            var single = Bone(new(left, new(0, 5, 0), default, default, false));
            check("assistant: explicitly unilateral delta leaves symmetry preference intact",
                editor.ApplyAssistant(single) == null && editor.Layer.Hand.Count == 1 && config.Symmetry);
            Reject("combined request exceeding natural limit", single);
            var other = Guid.NewGuid();
            host.Ipc.Temporary = other;
            Reject("lost preview lease", request);
            editor.Stop(false);
            check("assistant: foreign preview survives stop", host.Ipc.Temporary == other && host.Ipc.Json == original);
        }
        finally
        {
            if (scratch.Parent?.FullName == Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) &&
                scratch.Name.StartsWith("Forma-assistant-", StringComparison.Ordinal) && scratch.LinkTarget == null)
                scratch.Delete(true);
        }
    }

    private static void CheckRefinement(Action<string, bool> check, string root)
    {
        var host = new TestEnvironment(Path.Combine(root, "refine"));
        using var e = new Sculptor(new Configuration { Natural = false }, host);
        if (!e.Start()) throw new InvalidOperationException(e.Note);
        const string left = "j_f_eye_l", right = "j_f_eye_r";
        AssistantEdit Nose(string title, float n) => new(title, new() { ["nose"] = n }, []);
        void Reject(string name, AssistantEdit edit)
        {
            var before = e.Document.Snapshot();
            var state = (e.Revision, e.History.Count, e.CanRedo, e.AssistantGrantRevision);
            check("refine: rejects " + name, e.ApplyAssistant(edit) != null && e.Document.Snapshot() == before &&
                state == (e.Revision, e.History.Count, e.CanRedo, e.AssistantGrantRevision));
        }
        var original = e.Document.Snapshot();
        Reject("ordinary layer", Nose("No", .2f) with { LayerId = e.Layer.Id });
        var seed = Nose("Gentle", .25f) with
        {
            Bones = [new(left, new(.342567f, .156783f, 0), new(1, 2, 0), new(.45f, -1.32f, 0), true)]
        };
        check("refine: new assistant grant is scoped to the exact layer", e.ApplyAssistant(seed) == null &&
            e.AssistantManaged(e.Layer) && e.AssistantManaged(LayerDocument.Parse(e.Document.Snapshot()).Current));
        var id = e.Layer.Id;
        var hand = e.Layer.Hand.ToString();
        var step = Nose("A bit softer", -.08f) with { LayerId = id, Relative = true };
        Reject("relative without id", step with { LayerId = null });
        Reject("relative replacement", step with { Replace = true });
        Reject("relative change above a quarter", step with { Sliders = new() { ["nose"] = -.26f } });
        check("designer: relative refinement changes the existing layer in place",
            e.ApplyAssistant(step) == null && Math.Abs(e.SliderValue("nose") - .17f) < .00001f && e.Layer.Id == id && e.Layer.Hand.ToString() == hand);
        e.Undo();
        var pair = new DesignerPair();
        pair.Add("face", [1]); pair.Add("face", [2]); pair.Add("face", [3]);
        check("designer: compare first with most recent matching shot", pair.Before!.Jpeg[0] == 1 && pair.After!.Jpeg[0] == 3);
        pair.Add("body", [4]);
        check("designer: new scope clears comparison", pair.Before.Jpeg[0] == 4 && pair.After == null);
        var config = new Configuration { PreferredIntensity = 220, Briefs = [new("Name##", "Elegant", "Nose", 2), new("NAME", "B", "C", 100)] };
        config.Migrate();
        check("designer: preference bounds and duplicate names", config.PreferredIntensity == 100 &&
            config.Briefs.Single() == new DesignBrief("Name", "Elegant", "Nose", 5));
        var patch = Nose("Correction", -.2f) with { LayerId = id };
        check("refine: in-place absolute values preserve hand transforms and layer identity",
            e.ApplyAssistant(patch) == null && e.Layer.Id == id && e.Layer.Hand.ToString() == hand &&
            e.SliderValue("nose") == -.2f && e.Document.Layers.Count == 2 && e.History.Count == 2);
        e.Undo();
        check("refine: undo retains the previous content grant", e.SliderValue("nose") == .25f && e.AssistantManaged(e.Layer));
        var weight = new AssistantEdit("Reduce", [], [], id, .25f);
        e.Locked.Add(right);
        Reject("weight change on protected target", weight);
        Reject("replacement dropping protected target", patch with { Replace = true });
        check("refine: unrelated patch keeps protected controls", e.ApplyAssistant(patch) == null && e.Layer.Hand.ToString() == hand);
        e.Locked.Clear();
        check("refine: layer strength is absolute", e.ApplyAssistant(weight) == null && e.Layer.Strength == .25f);
        check("refine: mute and re-enable without an extra layer", e.ApplyAssistant(weight with { Strength = 0 }) == null &&
            e.Editable && e.ApplyAssistant(weight with { Strength = .7f }) == null && e.Layer.Strength == .7f);
        check("refine: full replace removes omitted adjustments", e.ApplyAssistant(patch with { Replace = true }) == null &&
            e.Layer.Hand.Count == 0 && e.Layer.Strength == .7f);
        e.Layer.Locked = true;
        e.SelectLayer(e.Document.Layers[0].Id);
        Reject("locked layer", weight);
        e.Document.Layers[1].Locked = false;
        e.SelectLayer(id);
        e.SetSlider("nose", .4f);
        Reject("a later manual adjustment", weight);
        e.Layer.Name = "Codex · Earlier";
        Reject("legacy name alone", weight);
        check("refine: local consent re-enables the specific legacy layer", e.AllowAssistantRefinement(id) &&
            e.ApplyAssistant(weight) == null && e.Layer.Strength == .25f);
        var shape = e.Save("Imported")!;
        e.Load(shape);
        Reject("direct overwrite on reloaded document", weight);
        e.Restore(original);
        var good = Nose("A", .35f);
        var better = Nose("B", -.25f);
        AssistantEdit Group(params AssistantEdit[] alternatives) => new("Compare", [], [], Variants: alternatives);
        Reject("invalid second variant", Group(good, Nose("Bad", 1.1f)));
        Reject("identical options", Group(good, good with { Title = "Other" }));
        var steps = e.History.Count;
        check("refine: independent variants are one transaction", e.ApplyAssistant(Group(good, better)) == null &&
            e.History.Count == steps + 1 && e.Document.Layers.Count == 3 && e.Layer == e.Document.Layers[1] &&
            e.Layer.Visible && !e.Document.Layers[2].Visible && e.Layer.VariantGroup != null &&
            e.Layer.VariantGroup == e.Document.Layers[2].VariantGroup);
        var choose = new AssistantEdit("Choose B", [], [], e.Document.Layers[2].Id, Choose: true);
        e.Document.Layers[2].Locked = true;
        Reject("protected alternative", choose);
        e.Document.Layers[2].Locked = false;
        e.Document.Layers[0].VariantGroup = e.Layer.VariantGroup;
        Reject("ambiguous variant group", choose);
        e.Document.Layers[0].VariantGroup = null;
        e.Locked.Add("j_f_hana");
        Reject("switch involving masked controls", choose);
        e.Locked.Clear();
        var initial = e.Document.Snapshot();
        check("refine: choose another without stacking", e.ApplyAssistant(choose) == null &&
            e.Layer.Sliders["nose"] == -.25f && !e.Document.Layers[1].Visible && e.Document.Layers[2].Visible);
        e.Undo();
        check("refine: undo selection returns to first option", e.Document.Snapshot() == initial);
        e.Undo();
        check("refine: undo creation removes all alternatives", e.Document.Snapshot() == original);
        e.Symmetry = false;
        e.SetSlider("eyes", 1.1f, EditSide.Left);
        var catalog = new Newtonsoft.Json.Linq.JObject();
        e.DescribeAssistantLayers(catalog);
        check("refine: report independent slider values even with global zero",
            (float?)catalog["perControlSliderRanges"]?["eyes"]?[0] == 0 &&
            (float?)catalog["perControlSliderRanges"]?["eyes"]?[1] == 1.1f);
        Reject("excessive aggregate on only one side", new("More", new() { ["eyes"] = .5f }, []));
        check("refine: allow a small correction on an asymmetric slider",
            e.ApplyAssistant(new("Less", new() { ["eyes"] = -.1f }, [])) == null);
        e.Restore(original);
        check("refine: first facial change allowed", e.ApplyAssistant(Nose("Test", 1)) == null);
        Reject("excessive aggregate even with manual limits off", Nose("More", .6f));
        Reject("excessive multi-axis displacement even with manual limits off", new("Shift", [],
            [new(left, new(5, 5, 5), default, default, false)]));
        e.DisableChat();
        check("refine: disconnect revokes grants", !e.AssistantManaged(e.Layer));
    }
}
