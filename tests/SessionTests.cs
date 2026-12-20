using Forma;
using System.Numerics;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json;

internal static class SessionTests
{
    public static void Run(Action<string, bool> check, string root)
    {
        var config = new Configuration { Frozen = true };
        config.Migrate();
        var host = new TestEnvironment(Path.Combine(root, "play"));
        var ipc = host.Ipc;
        var json = ipc.Json;
        using var e = new Sculptor(config, host);
        long now = Environment.TickCount64;
        void Tick(long interval = 60) => e.Update(now += interval);
        check("session: open local player", e.Start());
        Tick();
        check("session: no initial write, requested freeze only", host.Speed == 0 && ipc.Sent.Count == 0);
        e.Checkpoint("Hips");
        e.SetSlider("hips", 1);
        Tick();
        var output = ShapeCodec.Baseline(ipc.Sent.Last());
        check("session: baseline flags preserved and hip group edited", (bool)output["j_kosi"]!["PropagateScale"]! &&
            (float)output["j_kosi"]!["Scaling"]!["X"]! > 1.1 && output["iv_shiri_l"] != null && output["iv_shiri_r"] != null && json == ipc.Json);
        e.SetSlider("hips", .8f);
        Tick(2);
        check("session: previews throttled to 20 Hz", ipc.Sent.Count == 1);
        Tick();
        check("session: pending changes delivered", ipc.Sent.Count == 2);
        e.ShowOriginal = true; Tick();
        check("session: before removes only leased preview", ipc.Temporary == null && ipc.Deleted.Last() == ipc.Issued.Last() && !e.Editable);
        e.ShowOriginal = false; Tick();
        check("session: after restores preview", ipc.Temporary != null && e.Editable);
        var saved = e.Save("A");
        check("session: explicit save", saved != null && !e.Unkept);
        e.AddLayer("Details");
        e.Checkpoint("Nose");
        e.SetSlider("nose", .9f);
        Tick();
        e.Compare = saved;
        Tick();
        check("session: A/B is non-destructive", ShapeCodec.Baseline(ipc.Sent.Last())["j_f_hana"] == null && e.Compose()["j_f_hana"] != null);
        e.Compare = null;
        Tick();
        check("session: A/B release resumes draft", ShapeCodec.Baseline(ipc.Sent.Last())["j_f_hana"] != null);
        e.SetSlider("nose", .6f);
        Tick(2000);
        var draft = e.Document.Snapshot();
        var newProcess = new PresetRepository(host.StorageRoot, Provider.Player.ContentId);
        check("session: crash recovery without a close", newProcess.Draft?.Document == draft);
        e.Stop();
        check("session: stop restores effects and leased profile", !e.Active && ipc.Temporary == null && host.Released > 0 && host.Speed == 1);
        check("session: saved document restored by choice", e.Start(true) && e.Document.Snapshot() == draft);
        e.Stop();
        check("session: default restart is clean", e.Start() && !e.HasChanges);
        e.Load(saved!, true);
        check("session: combine appends independent layers", e.Document.Layers.Count == 2 && e.Compose()["iv_shiri_l"] != null);
        e.Undo();
        check("session: undo combine", !e.HasChanges);
        e.Load(saved!);
        e.SetSlider("eyes", 1);
        var update = e.Save("A", saved);
        check("session: previous preset revision retained", update!.Revision == 2 && update.Versions.Count == 1 &&
            ShapeCodec.ParseObject(update.Versions[0].Output)["j_f_eye_l"] == null);
        var code = e.ExportCode(update);
        var imported = e.ImportCode(code);
        check("session: Forma sharing and non-overwriting names", imported!.Name == "A 2" && imported.Document == update.Document);
        var foreignDoc = LayerDocument.Empty();
        (TransformValue.Identity with { Move = new(.001f, 0, 0) }).Write(foreignDoc.Current.Hand, "custom_earring_l");
        foreignDoc.Current.Sliders["ears"] = .8f;
        var fromMod = new SculptShape { Name = "Other body", Document = foreignDoc.Snapshot() };
        var report = e.Compatibility(fromMod);
        check("session: missing mod bone and inactive ear slider reported before applying", report.MissingBones.SequenceEqual(["custom_earring_l"]) &&
            report.MissingSliders.SequenceEqual(["ears"]) && e.Compose(foreignDoc)["custom_earring_l"] == null &&
            foreignDoc.Current.Hand["custom_earring_l"] != null && foreignDoc.Current.Sliders["ears"] == .8f);
        var activeDoc = e.Document.Snapshot();
        var wornBefore = e.Library.Worn;
        var previewBefore = ipc.Sent.Count;
        check("compatibility: converting a completely unsupported preset creates no empty copy",
            e.CompatibleCopy(fromMod, new Dictionary<string,string>()) == null);
        foreignDoc.Masks.Add("custom_earring_l");
        foreignDoc.Masks.Add("j_kosi");
        foreignDoc.Current.Locked = true;
        foreignDoc.Current.Sliders.Add("eyes", .2f);
        var mixed = new SculptShape { Name = "Mixed", Document = foreignDoc.Snapshot(), Tags = "style" };
        var migrated = e.CompatibleCopy(mixed, new Dictionary<string,string> { ["custom_earring_l"] = "j_f_eye_l" });
        var compatible = LayerDocument.Parse(migrated!.Document);
        check("compatibility: mapped manual transforms, masks, sliders, metadata and layer lock survive",
            compatible.Current.Hand["j_f_eye_l"] != null && compatible.Masks.SetEquals(["j_f_eye_l","j_kosi"]) &&
            compatible.Current.Sliders.Count == 1 && compatible.Current.Sliders["eyes"] == .2f && compatible.Current.Locked &&
            migrated.Tags == mixed.Tags && migrated.Id != mixed.Id && e.Compatibility(migrated).MissingBones.Length == 0);
        check("compatibility: no collision, no rewrites, no live changes",
            e.CompatibleCopy(mixed, new Dictionary<string,string> { ["custom_earring_l"] = "j_kosi" }) == null &&
            mixed.Document == foreignDoc.Snapshot() && e.Document.Snapshot() == activeDoc && e.Library.Worn == wornBefore &&
            ipc.Sent.Count == previewBefore);
        var skeleton = new Dictionary<string, LiveBone>
        {
            ["a"] = new("a", default, default, Quaternion.Identity) { Parent = "b" },
            ["b"] = new("b", default, default, Quaternion.Identity) { Parent = "a" },
            ["j_f_eye_l"] = new("j_f_eye_l", default, default, default) { Parent = "missing" }
        };
        var diagnostics = RigHealth.Inspect(skeleton);
        check("compatibility: skeleton loop, missing parent, invalid transform and lost mirror",
            diagnostics.Cycles.Length == 1 && diagnostics.Orphans.SequenceEqual(["j_f_eye_l"]) &&
            diagnostics.Invalid.Length == 1 && diagnostics.MissingMirrors.Contains("j_f_eye_l"));
        check("compatibility: model hints use known labels and distinguish Rue XB from Rue",
            BodyMods.InAll(["suffix/Rue XB/option", "BIBO+ skin", "unrecognized"]).SequenceEqual(["RueXB","Bibo+"]));
        int before = ipc.Sent.Count;
        var cp = e.ImportCode(e.ExportTemplate("B"));
        check("session: import is local only", cp != null && cp.Document.Length == 0 && before == ipc.Sent.Count);
        e.Load(cp!);
        var final = TransformValue.Read(e.Compose()["j_kosi"]);
        check("session: importing absolute template rebases, avoids doubled profile", Math.Abs(final.Size.X - TransformValue.Read(ShapeCodec.ParseObject(cp!.Output)["j_kosi"]).Size.X) < .0001f);
        e.BeginBlend(null);
        e.SetBlend(1);
        check("session: blending toward initial state is a layer", Math.Abs(TransformValue.Read(e.Compose()["j_kosi"]).Size.X - 1.1f) < .0001f && e.Document.Layers.Count == 2);
        e.EndBlend();
        e.Undo();
        check("session: blend undo retains previous layers", e.Document.Layers.Count == 1);
        var currentDoc = e.Document.Snapshot();
        check("session: explicit wear only, editing document remains open", e.Wear(saved!) && currentDoc == e.Document.Snapshot());
        e.Stop(); Tick(1200);
        check("session: explicit wear persists per character", ipc.Temporary != null && !e.Active);
        e.Emergency(); Tick(1500);
        check("session: emergency removes and disarms wear", ipc.Temporary == null && e.Library.Worn == null);
        e.Start();
        e.SetSlider("nose", 1);
        Tick();
        var previous = ipc.Temporary;
        var other = Guid.NewGuid();
        ipc.Temporary = other;
        e.SetSlider("nose", .95f);
        Tick();
        check("session: conflict closes and preserves foreign ID", !e.Active && !ipc.Deleted.Contains(other) && ipc.Temporary == other && ipc.Deleted.Last() == previous);
        ipc.Temporary = null;
        check("session: can resume after conflict", e.Start());
        e.SetSlider("nose", .5f);
        Tick();
        ipc.Local = Provider.Player with { ContentId = 99 };
        Tick();
        check("session: character switch at same address", !e.Active && ipc.Temporary == null && host.Speed == 1);
        check("session: alternate character has isolated library", e.Start() && e.Library.Shapes.Count == 0 && e.Store.Draft == null);
        e.SetSlider("hips", 1);
        Tick();
        ipc.RemoveCode = 255;
        e.Stop();
        check("session: failed cleanup visible", e.CleanupPending);
        ipc.RemoveCode = 0;
        Tick(2500);
        check("session: cleanup after reconnect", ipc.Temporary == null && !e.CleanupPending);
        check("session: no persistence API writes", ipc.Json == json && ipc.Deleted.All(ipc.Issued.Contains));
        check("session: no storage errors", host.Errors.Count == 0);
        var freshSession = new TestEnvironment(Path.Combine(root, "reset"));
        var repo = new PresetRepository(freshSession.StorageRoot, Provider.Player.ContentId);
        repo.Data.Worn = repo.Add(new SculptShape { Name = "Worn", Output = ShapeCodec.ParseObject(ipc.Json)["Bones"]!.ToString() }).Id;
        repo.Save();
        using var early = new Sculptor(config, freshSession);
        early.Emergency();
        early.Update(Environment.TickCount64 + 2000);
        check("session: reset before first tick also disarms saved wear", early.WornShape() == null &&
            new PresetRepository(freshSession.StorageRoot, Provider.Player.ContentId).Data.Worn == null && freshSession.Ipc.Sent.Count == 0);
        if (!early.Start()) throw new InvalidDataException(early.Note);
        var count = early.Library.Shapes.Count;
        var invalid = new JObject();
        (TransformValue.Identity with { Size = new(1, 0, 1) }).Write(invalid, "j_kosi");
        check("session: invalid relative scale never reaches gallery", early.ImportCode(ShapeCodec.Template("flat", invalid)) == null &&
            early.Library.Shapes.Count == count && early.Active && early.Preview.Owned == null);
    }
}
