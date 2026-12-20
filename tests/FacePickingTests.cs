using System.Numerics;
using Forma;
using Forma.Model;

internal static class FacePickingTests
{
    internal static readonly (string Name, string Group)[] Landmarks =
    [
        ("j_f_eyepuru_l", "eyes"), ("j_f_eyepuru_r", "eyes"),
        ("j_f_mmayu_l", "brows"), ("j_f_mmayu_r", "brows"),
        ("j_f_uhana", "nose"), ("j_f_hana_l", "nose"), ("j_f_hana_r", "nose"),
        ("j_f_hoho_l", "cheeks"), ("j_f_hoho_r", "cheeks"),
        ("j_f_ulip_01_l", "lips"), ("j_f_ulip_01_r", "lips"),
        ("j_f_dlip_01_l", "lips"), ("j_f_dlip_01_r", "lips"), ("j_f_dago", "jaw")
    ];
    private static readonly (string Name, string Group)[] LegacyLandmarks =
    [
        ("j_f_eye_l", "eyes"), ("j_f_eye_r", "eyes"),
        ("j_f_umab_l", "eyes"), ("j_f_umab_r", "eyes"), ("j_f_dmab_l", "eyes"), ("j_f_dmab_r", "eyes"),
        ("j_f_mayu_l", "brows"), ("j_f_mayu_r", "brows"),
        ("j_f_hana", "nose"), ("j_f_memoto", "nose"),
        ("j_f_hoho_l", "cheeks"), ("j_f_hoho_r", "cheeks"),
        ("j_f_ulip_b", "lips"), ("j_f_dlip_b", "lips"), ("j_ago", "jaw")
    ];

    internal static ModeSettings FaceOnly() => new()
    {
        Groups = ["lips", "eyes", "brows", "nose", "cheeks", "jaw", "face"], Spread = .03f
    };

    internal static DecodedMesh Layer(float y, float z, string name, float strength = 1, string extra = "j_kao")
        => new()
        {
            Positions = [-.14f, y - .14f, z, .14f, y - .14f, z, .14f, y + .14f, z, -.14f, y + .14f, z],
            Indices = [0, 1, 2, 0, 2, 3], BoneNames = [name, extra],
            BoneIndices = [0, 1, 0, 1, 0, 1, 0, 1],
            Weights = [strength, 1-strength, strength, 1-strength, strength, 1-strength, strength, 1-strength]
        };

    internal static void ProbeLocal(string list, Action<string, bool> check)
    {
        var seen = new HashSet<string>();
        foreach (var entry in File.ReadLines(list).Where(s => !string.IsNullOrWhiteSpace(s)))
        {
            var path = Path.GetFullPath(entry.Trim());
            if (!path.EndsWith("_fac.mdl", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Expected a face MDL.");
            using var input = File.OpenRead(path);
            if (!seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)))) continue;
            var model = new LiveModel(0, path, uint.MaxValue, 0, []);
            var result = LiveSurface.Decode([model], _ => throw new InvalidOperationException(), CancellationToken.None);
            Probe($"local-{seen.Count:D3}", result, check);
        }
        check($"face: {seen.Count} distinct local face files", seen.Count > 0);
    }

    // The sample locations come from the decoded model in its own coordinate system,
    // before picking. Check anatomy, side, and lip row, not just ray intersection.
    internal static void Probe(string tag, LiveSurface.Result model, Action<string, bool> check)
    {
        var points = model.Anchors;
        var rest = points.Keys.Concat(SculptBones.Table.Keys).Distinct().ToDictionary(n => n, n => (points.GetValueOrDefault(n), Quaternion.Identity));
        var pose = rest.ToDictionary(x => x.Key, x => new LiveBone(x.Key, x.Value.Item1, x.Value.Item1, Quaternion.Identity));
        var filter = FaceOnly();
        var defaults = new ModeSettings();
        var landmarks = points.ContainsKey("j_f_eyepuru_l") ? Landmarks : LegacyLandmarks;
        var samples = landmarks.Where(x => points.ContainsKey(x.Name)).ToArray();
        if (samples.Length == 0) { check($"face: {tag} has known landmarks", false); return; }
        var front = samples.Max(x => points[x.Name].Z);
        var middle = samples.Average(x => points[x.Name].Y);
        foreach (bool covered in new[] { false, true })
        {
            if (covered && !model.Picker.Add(Layer(middle, front + .012f, "j_kao"), "hair")) throw new InvalidDataException();
            int passed = 0, blocked = 0;
            foreach (var (name, group) in samples)
            {
                var point = points[name];
                var ray = new SurfaceRay(point + Vector3.UnitZ, -Vector3.UnitZ);
                var hits = model.Picker.Pick(ray, rest, pose);
                if (hits.Count > 0 && hits[0].Primary == "j_kao") blocked++;
                var target = SurfaceTargets.Rank(hits, ray, Vector3.UnitZ, pose, points, filter).FirstOrDefault();
                var auto = SurfaceTargets.Rank(hits, ray, Vector3.UnitZ, pose, points, defaults).FirstOrDefault();
                bool ok = target.Name != null && target.Name == auto.Name && AnatomyGroups.GroupOf(target.Name) == group
                    && (!(name.EndsWith("_l") || name.EndsWith("_r")) || target.Name.EndsWith(name[^2..], StringComparison.Ordinal))
                    && (group != "lips" || target.Name[4] == name[4])
                    && (target.Hit?.Part == "face" || target.Hit == null && hits.Any(h => h.Part == "face" &&
                        h.Weights.All(w => w.Weight < SurfaceTargets.MinWeight || !AnatomyGroups.IsFeature(w.Name))));
                if (ok) passed++;
                else Console.WriteLine($"MISS {tag} cover={covered} {name} -> {target.Name} / {auto.Name} part={target.Hit?.Part} | " +
                    string.Join(" ", hits.Take(3).Select(h => h.Primary + ":" + ((h.Distance - 1) * 1000).ToString("F1"))));
            }
            Console.WriteLine($"FACE {tag} {(covered ? "covered" : "clear")} | {passed}/{samples.Length} | {blocked} head-first");
            check($"face: {tag}, {(covered ? "with head overlay" : "uncovered")}, default and face-only",
                passed == samples.Length && samples.Length == landmarks.Length && (!covered || blocked == samples.Length));
        }
    }

    internal static void Run(Action<string, bool> check)
    {
        const string nose = "j_f_hana", head = "j_kao", face = "j_f_face";
        var pose = new Dictionary<string, LiveBone>();
        void Joint(string name, float x, float y, float z)
        {
            var p = new Vector3(x, y, z);
            pose[name] = new(name, p, p, Quaternion.Identity);
        }
        Joint(head, 0, 1.6f, 0);
        Joint(face, 0, 1.6f, .05f);
        Joint(nose, 0, 1.58f, .12f);
        Joint("j_f_uhana", 0, 1.595f, .112f);
        Joint("j_f_dago", 0, 1.52f, .083f);
        Joint("j_te_l", 0, 1.58f, .17f);
        Joint("j_kubi", 0, 1.45f, .01f);
        Joint("j_f_ulip_01_l", .004f, 1.554f, .101f);
        Joint("j_f_dlip_01_l", .004f, 1.546f, .098f);
        Joint("j_f_hoho_l", .041f, 1.575f, .084f);
        Joint("j_f_hoho_r", -.041f, 1.575f, .084f);
        Joint("j_f_eye_l", .032f, 1.61f, .09f);
        Joint("j_f_eye_r", -.032f, 1.61f, .09f);
        Joint("j_f_mmayu_l", .032f, 1.625f, .09f);
        Joint("j_f_miken_01_r", -.032f, 1.625f, .09f);
        Joint("j_f_hagukiup", 0, 1.55f, .076f);
        var rest = pose.ToDictionary(x => x.Key, x => (x.Value.Model, x.Value.ModelRotation));
        var skin = new Dictionary<string, Vector3>();
        var mapped = FaceOnly();
        var defaults = new ModeSettings();
        var aim = new SurfaceRay(new(0, 1.58f, 2), -Vector3.UnitZ);
        var picker = new SurfacePicker();
        var front = Layer(1.58f, .142f, head);
        var back = Layer(1.58f, .12f, nose, .16f);
        picker.Add(front, "hair");
        picker.Add(back, "face");
        var hits = picker.Pick(aim, rest, pose);
        List<SurfaceTarget> Pick(ModeSettings settings) => SurfaceTargets.Rank(hits, aim, Vector3.UnitZ, pose, skin, settings);
        var choices = Pick(defaults);
        check("face: a hair card and a face with the same dominant head remain separate", hits.Count == 2 &&
            hits.All(h => h.Primary == head) && hits[0].Part == "hair" && hits[1].Part == "face");
        check("face: nose gets its actual triangle, head remains a manual alternative", choices.Count == 2 &&
            choices[0].Name == nose && choices[0].Hit == hits[1] && choices[1].Name == head);
        check("face: map excludes whole head and preserves feature", Pick(mapped) is [{ Name: nose, Hit.Part: "face" }]);
        check("face: nose filter never drags the whole head", Pick(new() { Groups = ["nose"] }) is [{ Name: nose }]);
        check("face: unrelated area is blocked", Pick(new() { Groups = ["arms"] }).Count == 0);
        check("face: hidden weights excluded", Pick(new() { Groups = ["nose"], Hidden = [nose] }).Count == 0);
        check("face: modern and older brows are separate from eyelids",
            new[] { "j_f_mmayu_l", "j_f_miken_01_l", "j_f_mayu_r", "j_f_dmiken_l" }.All(n => AnatomyGroups.GroupOf(n) == "brows") &&
            AnatomyGroups.GroupOf("j_f_mabdn_01_l") == "eyes");
        var smart = SmartSculptService.Weights(pose[nose], pose, [new(head, .46f), new(face, .21f), new(nose, .16f),
            new("j_f_hoho_l", .13f), new("j_kubi", .04f)], 1, true);
        check("face: full smart spread stays on nose controls", smart.Count == 2 && smart[nose] == 1 && smart["j_f_uhana"] > 0);
        var brush = BrushEngine.Weights(pose[nose], pose[nose].Model, pose, skin, new() { Radius = .25f },
            [new(head, .5f), new(face, .25f), new("j_kubi", .25f)]);
        check("face: even a large brush avoids head, face root and neck", !brush.ContainsKey(head) &&
            !brush.ContainsKey(face) && !brush.ContainsKey("j_kubi") && brush[nose] == 1);
        picker.Add(Layer(1.58f, .17f, "j_te_l"), "body");
        hits = picker.Pick(aim, rest, pose);
        check("face: raised hand stays in front", Pick(defaults).First().Name == "j_te_l" && Pick(mapped).Count == 0);
        var stacked = new SurfacePicker();
        stacked.Add(front, "hair");
        stacked.Add(Layer(1.58f, .133f, "j_te_l"), "body");
        stacked.Add(back, "face");
        hits = stacked.Pick(aim, rest, pose);
        check("face: a hand between hair and nose blocks the fallback", Pick(mapped).Count == 0);
        var rootPicker = new SurfacePicker();
        rootPicker.Add(Layer(1.58f, .12f, face), "face");
        var edgeRay = aim with { Origin = aim.Origin with { X = .12f } };
        hits = rootPicker.Pick(edgeRay, rest, pose);
        check("face: the whole-face filter cannot move the face root on an empty edge",
            SurfaceTargets.Rank(hits, edgeRay, Vector3.UnitZ, pose, skin, mapped).Count == 0 &&
            SurfaceTargets.Rank(hits, edgeRay, Vector3.UnitZ, pose, skin, new() { Groups = ["face"] }) is [{ Name: face }]);
        var oneMesh = new SurfacePicker();
        oneMesh.Add(new DecodedMesh
        {
            Positions = [.. front.Positions, .. back.Positions],
            Indices = [.. front.Indices, .. back.Indices.Select(i => (ushort)(i+4))],
            BoneNames = back.BoneNames, BoneIndices = [.. front.BoneIndices.Select(i => (byte)(1-i)), .. back.BoneIndices],
            Weights = [.. front.Weights, .. back.Weights]
        }, "extra");
        hits = oneMesh.Pick(aim, rest, pose);
        check("face: same-mesh overlay does not erase the skin beneath", hits.Count == 2 && Pick(mapped) is [{ Name: nose, Hit.Part: "extra" }]);
        var rigid = new SurfacePicker();
        rigid.Add(front, "hair");
        var samples = pose.Values.Where(b => AnatomyGroups.IsFeature(b.Name)).ToList();
        foreach (var b in samples)
        {
            var ray = new SurfaceRay(b.Model + Vector3.UnitZ, -Vector3.UnitZ * 4);
            var result = SurfaceTargets.Rank(rigid.Pick(ray, rest, pose), ray, Vector3.UnitZ, pose, skin, mapped);
            check($"face: rigid hit resolves {b.Name} at its landmark without tinting the card",
                result.Count == 1 && result[0].Name == b.Name && result[0].Hit == null);
        }
        hits = rigid.Pick(aim, rest, pose);
        check("face: projected nose ignores unrelated internal bones", Pick(mapped) is [{ Name: nose, Hit: null }]);
        skin[nose] = new(.034f, 1.58f, .12f);
        skin["j_f_uhana"] = new(.034f, 1.595f, .112f);
        var moved = aim with { Origin = aim.Origin with { X = .034f } };
        check("face: projection follows the animated skin location", Pick(new() { Groups = ["nose"] }).Count == 0 &&
            SurfaceTargets.Rank(rigid.Pick(moved, rest, pose), moved, Vector3.UnitZ, pose, skin, mapped) is [{ Name: nose }]);
        skin.Clear();
        var backRay = new SurfaceRay(new(0, 1.58f, -2), Vector3.UnitZ);
        check("face: no projection through the back of the head", SurfaceTargets.Rank(rigid.Pick(backRay, rest, pose),
            backRay, Vector3.UnitZ, pose, skin, mapped).Count == 0);
        var outside = new SurfaceRay(aim.Origin with { X = .12f }, -Vector3.UnitZ);
        hits = rigid.Pick(outside, rest, pose);
        check("face: hair outside the landmarks stays available as head with no face-only grab",
            SurfaceTargets.Rank(hits, outside, Vector3.UnitZ, pose, skin, mapped).Count == 0 &&
            SurfaceTargets.Rank(hits, outside, Vector3.UnitZ, pose, skin, defaults) is [{ Name: head }]);
        check("face: a clean miss never acquires an anchor", SurfaceTargets.Rank([], aim, Vector3.UnitZ, pose, skin, mapped).Count == 0);

        // A turned, tilted and scaled character must use its current world-facing
        // direction and its actual eye separation, even when zoom changes.
        foreach (float scale in new[] { .65f, 1f, 1.65f })
        {
            var turn = Quaternion.CreateFromYawPitchRoll(2.2f, -.3f, .22f);
            var forward = Vector3.Transform(Vector3.UnitZ, turn);
            var center = pose[head].Model;
            Vector3 Move(Vector3 p) => center + Vector3.Transform((p - center) * scale, turn);
            var posed = pose.ToDictionary(p => p.Key, p => p.Value with
            {
                Model = Move(p.Value.Model), ModelRotation = turn, ModelScale = new(scale)
            });
            bool ok = true;
            foreach (float zoom in new[] { .22f, 1f, 5f })
            foreach (var b in samples)
            {
                var point = posed[b.Name].Model;
                var origin = center + forward * (zoom + scale * .15f);
                var ray = new SurfaceRay(origin, point - origin);
                var target = SurfaceTargets.Rank(rigid.Pick(ray, rest, posed), ray, forward, posed, skin, mapped).FirstOrDefault();
                ok &= target.Name == b.Name;
            }
            check($"face: realigned fallback respects camera distance and posed head scale {scale}", ok);
        }
    }
}
