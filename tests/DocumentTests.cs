using System.Numerics;
using Forma;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class DocumentTests
{
    internal static void Run(Action<string, bool> check, string root)
    {
        static bool Reject(Action bad)
        {
            try { bad(); return false; }
            catch (Exception e) when (e is InvalidDataException or JsonException or NotSupportedException or FormatException or ArgumentException or OverflowException) { return true; }
        }
        var doc = LayerDocument.Empty();
        var bottom = doc.Current;
        var moved = new TransformValue(new(.01f, 0, 0), new(30, 0, 0), new(1.44f));
        moved.Write(bottom.Hand, "j_kosi");
        var top = new EditLayer { Name = "Twist", Strength = .5f };
        var turn = new TransformValue(new(0, .01f, 0), new(0, 20, 0), new(.81f));
        turn.Write(top.Hand, "j_kosi");
        doc.Add(top);
        var baseline = new JObject();
        var orig = new TransformValue(new(.002f, 0, 0), Vector3.Zero, new(1.2f, 1, 1));
        orig.Write(baseline, "j_kosi");
        baseline["j_kosi"]!["PropagateTranslation"] = true;
        var copy = baseline.DeepClone();
        JObject Compose(bool natural = false) => LayerComposer.Compose(baseline, doc.Layers, l => l.Hand, _ => true, natural);
        TransformValue Value() => TransformValue.Read(Compose()["j_kosi"]);
        var total = Value();
        check("layers: additive offsets, exponential size blending", Vector3.Distance(total.Move, new(.012f, .005f, 0)) < .000001f &&
            Vector3.Distance(total.Size, orig.Size * 1.44f * .9f) < .00001f);
        check("layers: profile flags and input preserved", JToken.DeepEquals(copy, baseline) && (bool)Compose()["j_kosi"]!["PropagateTranslation"]!);
        top.Visible = false;
        check("layers: hidden layer skipped", !top.Editable && Math.Abs(Value().Move.Y) < .00001f);
        top.Visible = true;
        top.Strength = 0;
        check("layers: zero strength skipped", !top.Editable && Math.Abs(Value().Move.Y) < .00001f);
        top.Strength = .5f;
        top.Locked = true;
        check("layers: lock preserves contribution and prevents destructive operations", !top.Editable && !doc.Remove(top.Id) &&
            !doc.Move(top.Id, -1) && !doc.Move(bottom.Id, 1) && Value() == total);
        top.Locked = false;
        check("layers: order affects noncommuting rotations", doc.Move(top.Id, -1) && Math.Abs(Quaternion.Dot(SculptMath.ToQuaternion(total.Turn),
            SculptMath.ToQuaternion(Value().Turn))) < .99999f);
        check("layers: active selection survives reorder and removal", doc.Selected == top.Id && doc.Remove(top.Id) && doc.Selected == bottom.Id && !doc.Remove(bottom.Id));
        var all = LayerDocument.Empty();
        for (int i = 1; i < LayerDocument.Limit; i++) all.Add(new() { Id = all.Current.Id });
        check("layers: 32 layers and distinct IDs", all.Layers.Select(x => x.Id).Distinct().Count() == LayerDocument.Limit && !all.Add(new()));
        var snapshot = all.Snapshot();
        check("layers: round-trip and exact active layer", LayerDocument.Parse(snapshot).Snapshot() == snapshot);
        var mutated = ShapeCodec.ParseObject(snapshot);
        mutated["Layers"]![0]!["Strength"] = 1.001;
        check("layers: reject strength beyond 100 percent", Reject(() => LayerDocument.Parse(mutated.ToString())));
        mutated["Layers"]![0]!["Strength"] = .9;
        mutated["Layers"]![0]!["Id"] = mutated["Layers"]![1]!["Id"];
        check("layers: reject duplicate IDs", Reject(() => LayerDocument.Parse(mutated.ToString())));
        var legacyLayer = new JObject { ["h"] = bottom.Hand, ["s"] = new JObject { { "hips", .6 } } };
        var migrated = LayerDocument.Parse(legacyLayer.ToString());
        check("layers: migrate single-layer data", migrated.Version == 2 && migrated.Current.Sliders["hips"] == .6f &&
            TransformValue.Read(migrated.Current.Hand["j_kosi"]) == moved);
        var abusive = new JObject { ["ChildScaling"] = TransformValue.Json(new(-200, 512, 0)), ["ChildScaleIndependent"] = true };
        bottom.Hand["j_kosi"]!["Options"] = abusive;
        var children = TransformValue.Vec(Compose()["j_kosi"]!["ChildScaling"], 1);
        check("layers: independent child scale gets hard safety limits", children == new Vector3(.05f, 6, .05f));
        check("layers: natural limits apply to child scale", TransformValue.Vec(Compose(true)["j_kosi"]!["ChildScaling"], 1).Y <= 1.5f);
        bottom.Hand["j_kosi"]!.Value<JObject>()!.Remove("Options");
        var absolute = Compose();
        var delta = LayerComposer.Difference("Difference", baseline, absolute);
        var applied = LayerComposer.Compose(baseline, [delta], l => l.Hand, _ => true, false);
        var a = TransformValue.Read(absolute["j_kosi"]);
        var b = TransformValue.Read(applied["j_kosi"]);
        check("layers: absolute template converted relative to existing base", Vector3.Distance(a.Move, b.Move) < .00001f &&
            Vector3.Distance(a.Size, b.Size) < .00001f && Math.Abs(Quaternion.Dot(SculptMath.ToQuaternion(a.Turn), SculptMath.ToQuaternion(b.Turn))) > .99999f);
        var preset = new SculptShape { Name = "Änderung", Document = doc.Snapshot(), Output = absolute.ToString(Formatting.None) };
        var legacy = new JObject { ["n"] = "Sculpt+", ["h"] = new JObject(), ["s"] = new JObject(), ["o"] = absolute };
        var legacyShape = ShapeCodec.Read("SCULPT1:" + SculptMath.Pack(legacy.ToString()));
        check("storage: old Sculpt+ result transferable", legacyShape.Name == "Sculpt+" && legacyShape.Output == preset.Output);
        var round = ShapeCodec.Read(ShapeCodec.Share(preset));
        check("storage: Forma sharing transfers editable document", round.Document == preset.Document && round.Output == preset.Output);
        var raw = new JObject { ["Name"] = "Template", ["Bones"] = absolute };
        for (int i = 4; i <= 7; i++)
        {
            raw["Version"] = i;
            var parsed = ShapeCodec.Read(SculptMath.Pack((char)i + raw.ToString(Formatting.None)));
            check("storage: supported Customize+ header " + i, parsed.Output == preset.Output);
        }
        var set = new Dictionary<string, string>
        {
            ["truncated archive"] = "FORMA2:AAAA",
            ["unknown format"] = "garbage",
            ["non-object"] = "[]",
            ["empty template"] = "{\"Bones\":{}}",
            ["duplicate key"] = "{\"Bones\":{\"j_kao\":{},\"j_kao\":{}}}",
            ["excess depth"] = new string('[', 40) + new string(']', 40),
            ["trailing data"] = raw + " {}",
            ["invalid flags"] = "{\"Bones\":{\"test\":{\"PropagateScale\":\"true\"}}}",
            ["invalid bone name"] = "{\"Bones\":{\"../test\":{}}}",
            ["conflicting children"] = "{\"Bones\":{\"test\":{\"ChildScaleIndependent\":true,\"ChildScalingIndependent\":false}}}",
            ["invalid vector"] = "{\"Bones\":{\"test\":{\"Scaling\":{\"Y\":null}}}}",
            ["infinite component"] = "{\"Bones\":{\"test\":{\"Translation\":{\"Y\":1e100}}}}",
            ["nonfinite component"] = "{\"Bones\":{\"test\":{\"Translation\":{\"Y\":NaN}}}}",
            ["unrecognized field"] = "{\"Bones\":{\"test\":{\"$type\":\"object\"}}}",
            ["out of range component"] = "{\"Bones\":{\"test\":{\"Translation\":{\"Y\":513}}}}",
            ["header discrepancy"] = SculptMath.Pack("\u0006" + raw),
            ["future template"] = SculptMath.Pack("\u0008" + raw),
            ["future document"] = "FORMA2:" + SculptMath.Pack("{\"Version\":19,\"Bones\":{}}"),
            ["oversized inflated document"] = "FORMA2:" + SculptMath.Pack(new string('x', ShapeCodec.MaxChars + 1)),
        };
        foreach (var (name, text) in set) check("storage: reject " + name, Reject(() => ShapeCodec.Read(text)));
        var history = new UndoRedoService();
        for (int i = 0; i < 116; i++) history.Push(i.ToString(), "Step");
        var current = history.Undo("116", 10);
        check("history: bounded 100 entries with multi-step undo", history.Past.Count == 90 && current == "106");
        for (int i = 0; i < 10; i++) current = history.Redo(current);
        check("history: redo in chronological order", current == "116" && !history.CanRedo);
        current = history.Undo(current);
        history.Push(current, "Replacement");
        check("history: branch invalidates redo", !history.CanRedo);

        string folder = Path.Combine(root, "documents");
        var store = new PresetRepository(folder, 101);
        var lib = Path.Combine(store.DirectoryPath, "library.json");
        var draft = Path.Combine(store.DirectoryPath, "recovery.json");
        store.Add(preset);
        preset.Tags = "Höhe, Beine";
        preset.Category = "Körper";
        preset.Favorite = true;
        store.Data.Favorites.Add("hips");
        store.Data.Worn = preset.Id;
        store.Save();
        var reload = new PresetRepository(folder, 101);
        check("storage: favorites, tags, category, wearing belong to this character", reload.Data.Shapes.Single().Tags == preset.Tags &&
            reload.Data.Shapes.Single().Category == preset.Category && reload.Data.Shapes.Single().Favorite &&
            reload.Data.Favorites.Contains("hips") && reload.Data.Worn == preset.Id && new PresetRepository(folder, 102).Data.Shapes.Count == 0);
        store.Update(preset, preset.Document, preset.Output);
        var good = File.ReadAllText(lib + ".bak");
        File.WriteAllText(lib, "{");
        var repaired = new PresetRepository(folder, 101);
        check("storage: corrupt primary rescued with intact backup and evidence", repaired.Recovered && repaired.Data.Shapes.Count == 1 &&
            File.ReadAllText(lib) == good && File.ReadAllText(lib + ".bak") == good && Directory.GetFiles(store.DirectoryPath, "*.damaged").Length == 1);
        repaired.Save();
        check("storage: repair followed by save still has valid backup", File.ReadAllText(lib + ".bak") == good);
        var future = ShapeCodec.ParseObject(good);
        future["Version"] = 3;
        File.WriteAllText(lib, future.ToString());
        check("storage: never downgrade newer library by restoring old backup", Reject(() => new PresetRepository(folder, 101)) &&
            (int)ShapeCodec.ParseObject(File.ReadAllText(lib))["Version"]! == 3);
        var legacyEntry = new JObject { ["Name"] = "First", ["Hand"] = bottom.Hand, ["Sliders"] = new JObject { { "nose", .7 } } };
        var lib1 = new JObject { ["Version"] = 1, ["Shapes"] = new JArray(legacyEntry) };
        File.WriteAllText(lib, lib1.ToString());
        var first = new PresetRepository(folder, 101);
        check("storage: v1 library migrated in memory, no automatic overwrite", first.Data.Version == 2 &&
            LayerDocument.Parse(first.Data.Shapes.Single().Document).Current.Sliders["nose"] == .7f && (int)ShapeCodec.ParseObject(File.ReadAllText(lib))["Version"]! == 1);
        first.Save();
        for (int i = 0; i < 28; i++)
        {
            bottom.Name = "Edit " + i;
            first.Autosave(doc.Snapshot(), true);
        }
        check("storage: 24 automatic versions and latest draft", first.Data.History.Count == 24 && first.Draft?.Document == doc.Snapshot());
        File.WriteAllText(draft, "broken");
        var restored = new PresetRepository(folder, 101);
        check("storage: draft backup independent from library", restored.Recovered && LayerDocument.Parse(restored.Draft!.Document).Current.Name == "Edit 26" &&
            restored.Data.History.Count == 24);
        check("storage: oversized save does not disturb existing data", Reject(() => AtomicFile.Write(lib, "bad", 1)) &&
            new PresetRepository(folder, 101).Data.Shapes.Single().Name == "First");
        check("storage: pictures restricted to generated local names", PresetRepository.ValidPicture("shape-" + Guid.NewGuid().ToString("N") + ".jpg") &&
            !PresetRepository.ValidPicture("../shape-" + Guid.NewGuid().ToString("N") + ".jpg") && !PresetRepository.ValidPicture(@"C:\other\photo.jpg"));
        var entry = restored.Data.Shapes.Single();
        for (int i = 0; i < 23; i++) restored.Update(entry, doc.Snapshot(), preset.Output);
        check("storage: version limit retains twenty previous revisions", entry.Revision == 24 && entry.Versions.Count == 20 && entry.Versions[^1].Revision == 4);
        File.WriteAllText(lib, "bad");
        File.WriteAllText(lib + ".bak", "bad");
        check("storage: neither corrupt file overwritten with defaults", Reject(() => new PresetRepository(folder, 101)) && File.ReadAllText(lib) == "bad");
    }
}
