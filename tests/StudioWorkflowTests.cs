using System.Numerics;
using Forma;
using Newtonsoft.Json.Linq;

internal static class StudioWorkflowTests
{
    internal static void Run(Action<string, bool> check, string root)
    {
        var config = new Configuration { AssistantStyle = "Cute\n" + new string('a', 170) };
        config.Migrate();
        check("style: bounded single line", config.AssistantStyle.Length == 160 && !config.AssistantStyle.Contains('\n'));
        var host = new TestEnvironment(Path.Combine(root, "workflow"));
        using var e = new Sculptor(config, host);
        if (!e.Start()) throw new InvalidOperationException(e.Note);
        const string left = "j_f_eye_l", right = "j_f_eye_r", nose = "j_f_hana";
        var rest = e.Live;
        var baseline = e.Compose();
        e.SetSlider("nosewide", .46f);
        e.SetSlider("eyehigh", .67f);
        var first = e.Compose();
        var full = e.Save("A");
        var shape = e.SaveFeature("Nose only", "nose")!;
        check("library: partial snapshot contains exactly intended controls", shape.Feature == "nose" &&
            shape.Document == "" && ShapeCodec.ParseObject(shape.Output).Properties().All(x => AnatomyGroups.GroupOf(x.Name) == "nose"));
        var exported = ShapeCodec.Read(e.ExportCode(shape));
        check("library: Forma clipboard preserves scope", exported.Feature == shape.Feature && exported.Output == shape.Output);
        bool failed = false;
        try { FeatureLibrary.Validate("nose", first.ToString(), ""); }
        catch (InvalidDataException) { failed = true; }
        check("library: reject mismatched feature in stored or shared shapes", failed);
        e.ResetAll();
        e.SetSlider("eyes", -.3f);
        e.SetSlider("waist", .5f);
        var prior = e.Compose();
        check("library: scoped comparison leaves other features unchanged",
            JToken.DeepEquals(e.ComparisonOutput(shape)[left], prior[left]) && JToken.DeepEquals(prior, e.Compose()));
        var snapshot = e.Document.Snapshot();
        check("library: mix half of the nose with current head", e.MixFeature(full!, "nose", .5f) &&
            Math.Abs(TransformValue.Read(e.Compose()[nose]).Size.X - MathF.Sqrt(TransformValue.Read(first[nose]).Size.X)) < 1e-5f &&
            JToken.DeepEquals(prior[left], e.Compose()[left]) && JToken.DeepEquals(prior["j_sebo_a"], e.Compose()["j_sebo_a"]));
        e.Undo();
        check("library: mixing is a single undo", e.Document.Snapshot() == snapshot);
        e.ProtectFeature("nose", true);
        check("library: masks prevent partial import", !e.MixFeature(shape, "nose", 1) && e.Locked.Contains(nose));
        e.Undo();
        e.Load(exported);
        check("library: loading a feature appends, preserves other edits", e.Document.Layers.Count == 2 &&
            JToken.DeepEquals(e.Compose()[left], prior[left]) && Math.Abs(TransformValue.Read(e.Compose()[nose]).Size.X - TransformValue.Read(first[nose]).Size.X) < 1e-5f);
        e.SetSlider("nosewide", -.18f);
        e.Save("Nose only", shape);
        var previous = FeatureLibrary.Older(shape, shape.Versions.Single());
        check("library: previous version retains area and reports changed controls",
            previous.Feature == "nose" && previous.Revision == 1 && FeatureLibrary.Changes(previous.Output, shape.Output).Contains(nose));
        var read = new PresetRepository(host.StorageRoot, Provider.Player.ContentId).Data.Shapes.First(x => x.Id == shape.Id);
        check("library: scoped revisions survive restart", read.Feature == "nose" && read.Versions.Single().Output == previous.Output);

        e.ResetAll();
        e.Update(long.MaxValue / 2);
        var current = new Vector2[]{new(0,0), new(64,0), new(0,4), new(32,4), new(0,12), new(48,12)};
        var target = current.Select(x => x * 2 + new Vector2(30, 21)).ToArray();
        check("reference: scaling and translation make no difference", ReferenceFit.Suggest(ReferenceFit.Face, target, current).Count == 0);
        target[3].X -= 6;
        target[5].X += 50;
        var changes = ReferenceFit.Suggest(ReferenceFit.Face, target, current);
        check("reference: narrows nose and caps mouth width", changes.Count == 2 && changes[0].Amount < 0 && changes[1].Amount == .65f);
        check("reference: body uses separate calibration", ReferenceFit.Suggest(ReferenceFit.Body, target, current)[0].Key == "shoulders");
        check("reference: skips invalid measurements", ReferenceFit.Suggest(ReferenceFit.Face, [new(float.NaN, 0), new(4), new(2), new(12)], current).Count == 0);
        var revision = e.Revision;
        check("reference: stale captures rejected", !e.FitReference(changes, .5f, revision - 1));
        check("reference: only approved sliders on new layer", e.FitReference(changes, .5f, revision) &&
            e.Layer.Sliders["mouth"] > 0 && e.Layer.Strength == .5f && e.Layer.Sliders["nosewide"] < 0);
        e.Undo();
        e.ProtectFeature("nose", true);
        e.Update(long.MaxValue / 2 + 300);
        check("reference: masks block full proposal without partial changes", !e.FitReference(changes, .5f, e.Revision) && !e.HasChanges);
        e.Undo();

        var sample = new ExpressionSample();
        var spots = new Dictionary<string, Vector3> { ["j_f_mabup_01_l"] = new(0, .009f, 0), ["j_f_mabdn_01_l"] = Vector3.Zero };
        sample.Measure(spots);
        spots["j_f_mabup_01_l"] = new(0, .001f, 0);
        sample.Measure(spots);
        check("review: detects lid movement across samples", sample.Result().Samples == 2 && sample.Result().RangesMm["leftLids"].SequenceEqual([1f, 9f]));
        e.Set(left, new(.0069f,0,0), Vector3.Zero, Vector3.One);
        var report = e.AnalyzeShape();
        check("review: ignores baseline, warns close to limits and flags one-sided changes",
            report.AsymmetricPairs.Contains(left) && report.NearLimits.Contains(left) && !report.NearLimits.Contains("j_kosi") && report.SpansMm["eyes"] == 64);
        e.Set(right, new(-.0069f,0,0), Vector3.Zero, Vector3.One);
        check("review: mirrored changes not flagged", e.AnalyzeShape().AsymmetricPairs.Length == 0);
        foreach (var label in new[] {"B","C","D"}) { e.AddLayer(label); e.SetSlider("nosewide", .05f); }
        check("review: stacking counts visible contributions", e.AnalyzeShape().Stacked.Any(n => n.StartsWith(nose + " ×3")));
        e.Layer.Visible = false;
        check("review: hidden contributions excluded", e.AnalyzeShape().Stacked.Length == 0);

        static BenchMesh Triangle(string kind, Vector3 a, Vector3 b, Vector3 c) => new() { Kind = kind, Triangles = [0,1,2], Now = [a,b,c] };
        var body = Triangle("body", new(0,0,0), new(2,0,0), new(0,2,0));
        var hair = Triangle("hair", new(.4f,.3f,-1), new(.4f,.3f,1), new(-1,-1,0));
        var far = Triangle("far", new(3,3,3), new(4,4,4), new(5,5,5));
        var crossed = IntersectionReview.Scan([body,hair,far], default);
        check("review: finds non-coplanar crossings, excludes separated surfaces", crossed.Pairs.Single() == new ContactPair("body","hair",1));
        check("review: coplanar contact is not clipping", IntersectionReview.Scan([body,body], default).Pairs.Length == 0);
        var gear=Triangle("body",hair.Now[0],hair.Now[1],hair.Now[2]);
        gear.Slot=1;
        body.Slots=1;
        body.BoneIndices=[0,0,0];body.Weights=[1,1,1];
        foreach(var (bone,area) in new[]{("j_mune_l","chest"),("j_kosi","hips"),("j_sebo_a","waist"),
            ("j_asi_a_r","thighs"),("n_sippo_a","tail")})
        {
            body.BoneNames=[bone];
            var contact=IntersectionReview.Scan([body,gear,hair],default);
            check("review: slot and dominant skin region "+area,contact.Regions.Single()==new ContactRegion(area,1,1));
        }
        var plane = Triangle("body", new(-.2f,.9f,0), new(.2f,.9f,0), new(0,1.1f,.12f));
        var width = ProjectionReview.Measure([plane], e.Live, e.Rest, default).Single(r => r.Region == "hips");
        check("review: four widths from one plane across posed triangles", width.Front == 200 && width.Side == 0 &&
            Math.Abs(width.Left45 - 141.4f) < .1f && width.Left45 == width.Right45);
        var canceled = false;
        try { IntersectionReview.Scan([body,hair], new CancellationToken(true)); }
        catch (OperationCanceledException) { canceled = true; }
        check("review: cancellation releases scan", canceled);

        e.ResetAll();
        var opts = new ModeSettings { Radius = .15f, Reach = BrushReach.Feature };
        check("isolate: select a whole eyelid and exclude the lower lid and opposite side",
            HighlightRegion.IsolatedMatch("j_f_mabup_01_l","j_f_mabup_02out_l") &&
            !HighlightRegion.IsolatedMatch("j_f_mabup_01_l","j_f_mabdn_01_l") &&
            !HighlightRegion.IsolatedMatch("j_f_mabup_01_l","j_f_mabup_01_r"));
        check("isolate: upper lip across both sides and exact mod bone fallback",
            HighlightRegion.IsolatedMatch("j_f_ulip_01_l","j_f_ulip_02_r") &&
            !HighlightRegion.IsolatedMatch("j_f_ulip_01_l","j_f_dlip_01_l") &&
            !HighlightRegion.IsolatedMatch("extraA","extraB"));
        check("isolate: body, fingers, accessory and sided mod detail",
            HighlightRegion.IsolatedMatch("j_asi_a_l", "iv_daitai_phys_l") &&
            !HighlightRegion.IsolatedMatch("j_asi_a_l", "j_asi_b_l") &&
            !HighlightRegion.IsolatedMatch("j_ude_a_l", "j_ude_b_l") &&
            !HighlightRegion.IsolatedMatch("j_ude_a_l", "iv_nitoukin_r") &&
            HighlightRegion.IsolatedMatch("j_hito_a_r", "iv_hito_c_r") &&
            !HighlightRegion.IsolatedMatch("j_hito_a_r", "iv_asi_hito_a_r") &&
            !HighlightRegion.IsolatedMatch("j_hito_a_l", "j_naka_a_l") &&
            !HighlightRegion.IsolatedMatch("iv_asi_a_l", "j_hito_a_l"));
        var groups = BoneGroup.Normalize([new(" Area# ", [nose,nose,"n_root","bad/part",left,"mod"]), new("area", [right])]);
        opts.Hidden.Add(left);
        opts.FocusGroup = groups.Single().Available(rest, opts);
        var focused = new SurfaceFilter(opts);
        check("group: normalize, filter to rig and preserve hidden points",
            groups[0].Name == "Area" && groups[0].Bones.Length == 3 && opts.FocusGroup.SetEquals([nose]) &&
            focused.Allows(nose) && !focused.Allows(left) && !focused.Allows(right) &&
            !Newtonsoft.Json.JsonConvert.SerializeObject(opts).Contains("FocusGroup"));
        opts.Hidden.Clear();
        opts.FocusGroup = null;
        var ramp = Enumerable.Range(0,101).Select(k => BrushEngine.Falloff(k / 100f, 1, .2f, 1)).ToArray();
        check("brush: smooth weight edge and monotone ramp", ramp[20] == 1 && ramp[100] == 0 &&
            ramp[99] < BrushEngine.Falloff(.99f,1,.2f) && ramp.SequenceEqual(ramp.OrderDescending()));
        opts.Brush = BrushTool.Inflate;
        var blend = new Dictionary<string, float> { [nose] = .2f };
        var previousStroke = new Dictionary<string, float> { [nose] = 1, [left] = 1 };
        BrushEngine.Stabilize(blend, previousStroke, left, nose, opts, .02f);
        check("brush: entering a new feature never blends across it", blend[nose] == .2f);
        BrushEngine.Stabilize(blend, previousStroke, nose, nose, opts, .02f);
        check("brush: same-feature changes smooth without trailing off the brush", blend.Count == 1 && blend[nose] is > .2f and < 1);
        var weights = BrushEngine.Weights(rest[nose], rest[nose].Model, rest, new Dictionary<string,Vector3>(), opts,
            [new(left, .5f), new("j_kosi",1f)]);
        check("brush: feature confines nose despite skin bleed", weights.Count >= 3 && weights.Keys.All(k => AnatomyGroups.GroupOf(k)=="nose"));
        opts.Reach = BrushReach.Connected;
        opts.Radius = .35f;
        weights = BrushEngine.Weights(rest["j_sebo_c"], rest["j_sebo_c"].Model, rest, new Dictionary<string,Vector3>(), opts, null);
        check("brush: connected joints follow, unrelated eyes stay out", weights.ContainsKey("j_sebo_b") && !weights.ContainsKey(left));
        var one = new Dictionary<string,float> { [left]=1 };
        opts.Brush = BrushTool.Pinch;
        BrushEngine.Stroke(e, opts, one, default, .02f, rest[left].Model - new Vector3(.02f,0,.01f), Vector3.UnitZ);
        check("brush: pinch is tangential and mirrored", e.Get(left).Move.X < 0 && e.Get(right).Move.X > 0 && e.Get(left).Move.Z == 0);
        opts.Brush = BrushTool.Relax;
        var was = e.Get(left).Move;
        BrushEngine.Stroke(e, opts, one, default, .02f);
        check("brush: relax eases manual deltas", e.Get(left).Move.Length() < was.Length());
        opts.Brush = BrushTool.Spread;
        BrushEngine.Stroke(e, opts, one, default, .02f, rest[left].Model - new Vector3(.02f,0,.01f), Vector3.UnitZ);
        check("brush: spread reverses pinch", e.Get(left).Move.X > 0);

        e.ResetAll();
        var group = Guid.NewGuid();
        var v1 = new EditLayer { Name = "Assistant · One", VariantGroup = group, Sliders = new() { ["eyes"] = .1f } };
        var v2 = new EditLayer { Name = "Assistant · Two", VariantGroup = group, Visible = false, Sliders = new() { ["nose"] = .2f } };
        e.Document.Add(v1); e.Document.Add(v2);
        e.ProtectFeature("eyes", true);
        check("variants: masked outgoing controls protect the group", !e.ChooseVariation(v2) && v1.Visible);
        e.ProtectFeature("eyes", false);
        check("variants: switch to one visible layer", e.ChooseVariation(v2) && !v1.Visible && v2.Visible && e.Layer == v2);
        e.Undo();
        check("variants: undo restores previous alternatives", e.Document.Layers.Single(x => x.Id == v1.Id).Visible);
        var options = e.Save("Variants")!;
        e.Load(options, true);
        var duplicate = e.Document.Layers.Last();
        check("variants: combined groups independent, active layer remains usable",
            e.Editable && duplicate.VariantGroup != group && e.ChooseVariation(duplicate) && e.Document.Layers.Single(x => x.Id == v1.Id).Visible);
        e.ResetAll();
        check("workflow: base preserved after all tools", JToken.DeepEquals(baseline, e.Compose()) && host.Errors.Count == 0);
    }
}
