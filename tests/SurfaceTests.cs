using System.Numerics;
using Forma;
using Forma.Model;
using System.Diagnostics;

internal static class SurfaceTests
{
    internal static void Run(Action<string, bool> check, string[] args)
    {
        DecodedMesh Quad(string name, float z) => new()
        {
            Positions = [-1, -1, z, 1, -1, z, 1, 1, z, -1, 1, z],
            Indices = [0, 1, 2, 0, 2, 3],
            BoneNames = [name, name + "R"],
            Weights = [1, 1, 1, 1],
            BoneIndices = [0, 1, 1, 0],
        };
        var rest = new[] { "Back", "BackR", "Front", "FrontR" }.ToDictionary(n => n, n => (Vector3.Zero, Quaternion.Identity));
        var pose = rest.ToDictionary(x => x.Key, x => new LiveBone(x.Key, default, Vector3.Zero, Quaternion.Identity));
        var picker = new SurfacePicker();
        check("both surface layers accepted", picker.Add(Quad("Back", 0), "body") && picker.Add(Quad("Front", 0.5f), "coat"));
        var ray = new SurfaceRay(new(-.5f, 0, 2), -Vector3.UnitZ);
        var hits = picker.Pick(ray, rest, pose);
        check("surface: depth order and alternative hit", hits.Count == 2 && hits[0].Primary == "Front" && hits[1].Primary == "Back");
        check("surface: barycentric weights and position", Math.Abs(hits[0].Weights[0].Weight - .75f) < 1e-5 && hits[0].Position == new Vector3(-.5f, 0, .5f));
        check("surface: miss, backwards and degenerate ray", picker.Pick(new(new(4, 4, 0), -Vector3.UnitZ), rest, pose).Count == 0
            && picker.Pick(ray with { Direction = Vector3.UnitZ }, rest, pose).Count == 0
            && picker.Pick(default, rest, pose).Count == 0);
        var patches = new List<SurfacePatch>();
        var smart = new Dictionary<string, float> { { "Front", 1 }, { "FrontR", .4f }, { "Back", 1 } };
        var contact = picker.Highlight(hits[0], rest, pose, smart, 2, patches);
        check("surface: neighboring triangles highlighted without bleeding to back layer", patches.Count == 2 &&
            contact == hits[0].Position && patches.All(p => p.A.Z == .5f && p.Weights.X == 1 && p.Weights.Y == .4f));
        picker.Highlight(hits[0], rest, pose, smart, .04f, patches);
        check("surface: small brush never tints an oversized triangle", patches.Count == 0);
        pose["Front"] = pose["Front"] with { Model = new(0, 0, .2f) };
        contact = picker.Highlight(hits[0], rest, pose, smart, 2, patches);
        check("surface: active highlight follows posed joint", contact is { } p && Math.Abs(p.Z - .65f) < .00001f &&
            patches.Count > 0 && patches.Any(patch => patch.A.Z > .6f || patch.B.Z > .6f || patch.C.Z > .6f));
        var shifted = picker.Pick(ray, rest, pose);
        check("surface: grabbing the weighted bone displaces the picked point", Math.Abs(shifted[0].Position.Z - .65f) < 1e-5f);
        pose.Remove("Front");
        check("surface: mismatched skeleton skips unbound triangles", picker.Pick(ray, rest, pose).Single().Primary == "Back");
        var bad = Quad("Bad", 0);
        bad.Indices[1] = 65535;
        check("surface: malformed triangles rejected", !picker.Add(bad, "invalid"));
        var broken = new LiveModel(0, "chara/broken.mdl", uint.MaxValue, 0, []);
        var noData = LiveSurface.Decode([broken], _ => [0, 1, 2], CancellationToken.None);
        check("surface: failed model produces no phantom geometry", noData.Models == 0 && noData.Failed == 1 && noData.Picker.MeshCount == 0 && noData.Anchors.Count == 0);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var didCancel = false;
        try { LiveSurface.Decode([broken], _ => throw new InvalidOperationException(), cancel.Token); }
        catch (OperationCanceledException) { didCancel = true; }
        check("surface: model refresh can cancel a stale decode", didCancel);
        var game = Array.IndexOf(args, "--game");
        var proof = Array.IndexOf(args, "--studio-proof");
        if (game >= 0) ProbeGame(args[game + 1], check, proof >= 0 ? args[proof + 1] : null);
        var faceList = Array.IndexOf(args, "--face-list");
        if (faceList >= 0) FacePickingTests.ProbeLocal(args[faceList + 1], check);
        var modelFolder = Array.IndexOf(args, "--models");
        if (modelFolder < 0) return;
        var paths = args.Skip(modelFolder + 1).TakeWhile(a => !a.StartsWith("--")).ToArray();
        check("real models provided", paths.Length > 0);
        foreach (var (path, ordinal) in paths.Select((path, i) => (path, i + 1)))
        {
            ProbeFile($"local-{ordinal:D2}", File.ReadAllBytes(path), check);
            var file = new LiveModel(ordinal, Path.GetFullPath(path), uint.MaxValue, 0, []);
            var result = LiveSurface.Decode([file], _ => throw new InvalidOperationException(), CancellationToken.None);
            check($"surface: direct local path {ordinal} loads with visible anchors", result.Models == 1 && result.Failed == 0 && result.Anchors.Count > 0 &&
                result.Anchors.Values.All(v => float.IsFinite(v.LengthSquared())));
        }
    }

    private static void ProbeGame(string root, Action<string, bool> check, string? proof)
    {
        using var game = new Lumina.GameData(root, new Lumina.LuminaOptions { CacheFileResources = false, LoadMultithreaded = false });
        EquipmentFitTests.Game(game, check, proof);
        ProbeTails(game, check);
        var samples = new List<string>();
        var races = new HashSet<string>();
        for (int i = 1; i <= 18; i++)
        {
            var id = "c" + i.ToString("00") + "01";
            foreach (var n in Enumerable.Range(1, 8).Concat(Enumerable.Range(101, 8)))
            {
                var f = $"f{n:D4}";
                var path = $"chara/human/{id}/obj/face/{f}/model/{id}{f}_fac.mdl";
                if (!game.FileExists(path)) continue;
                if (races.Add(id)) samples.Add(path);
                var model = new LiveModel(0, path, uint.MaxValue, 0, []);
                var face = LiveSurface.Decode([model], p => game.GetFile(p)?.Data, CancellationToken.None);
                FacePickingTests.Probe(id + f, face, check);
            }
            if (i is 1 or 2 or 11 or 16)
                foreach (var type in new[] { "top", "glv", "dwn", "sho" })
                {
                    var path = Enumerable.Range(0, 20).Select(n => "e" + n.ToString("0000"))
                        .Select(e => $"chara/equipment/{e}/model/{id}{e}_{type}.mdl").FirstOrDefault(f => game.FileExists(f));
                    if (path != null) samples.Add(path);
                }
        }
        check($"game archives: {races.Count} race/sex face models, {samples.Count - races.Count} garments", races.Count >= 16 && samples.Count - races.Count >= 4);
        foreach (var id in races)
        {
            var parts = samples.Where(path => Path.GetFileName(path).StartsWith(id, StringComparison.Ordinal))
                .Select((path, i) => new LiveModel(i, path, uint.MaxValue, 0, [])).ToList();
            var assembled = LiveSurface.Decode(parts, path => game.GetFile(path)?.Data, CancellationToken.None);
            check($"surface: {id} loads {parts.Count} active game slots using preview decoder", assembled.Models == parts.Count &&
                assembled.Failed == 0 && assembled.Anchors.Count > 0 && assembled.Picker.Triangles > 0 &&
                assembled.Anchors.Values.All(v => float.IsFinite(v.LengthSquared())));
        }
        foreach (var path in samples)
        {
            var file = game.GetFile(path) ?? throw new InvalidDataException(path);
            ProbeFile(Path.GetFileName(path), file.Data, check);
        }
    }

    private static void ProbeTails(Lumina.GameData game, Action<string,bool> check)
    {
        int samples = 0;
        foreach (var id in new[] { "c0701", "c0801", "c1301", "c1401", "c1501", "c1601" })
        {
            foreach (var type in new[] { "t0001", "t0002", "t0003", "t0004" })
            {
                var path = $"chara/human/{id}/obj/tail/{type}/model/{id}{type}_til.mdl";
                if (!game.FileExists(path)) continue;
                var data = game.GetFile(path)!.Data;
                ProbeFile(Path.GetFileName(path),data,check);
                var meshes = ModelDecode.DecodeLod0(MdlFile.Read(data));
                var joints = new HashSet<string>();
                foreach (var mesh in meshes)
                    for (int w=0; w<mesh.Weights.Length; ++w)
                    {
                        if (mesh.Weights[w] <= 0 || mesh.BoneIndices[w] >= mesh.BoneNames.Length) continue;
                        var name=mesh.BoneNames[mesh.BoneIndices[w]];
                        if (TailChain.Named(name)) joints.Add(name);
                    }
                var model = new LiveModel(0,path,uint.MaxValue,0,[]);
                var result = LiveSurface.Decode([model], p => game.GetFile(p)?.Data, CancellationToken.None);
                check($"game tail {id}{type}: {string.Join(",",joints.Order())}, selectable surface",
                    joints.Count >= 2 && joints.All(n => AnatomyGroups.GroupOf(n) == "tail") &&
                    result.Models == 1 && result.Picker.Triangles > 0 && result.Anchors.Keys.Any(joints.Contains) &&
                    result.TailWeights != null && joints.SetEquals(result.TailWeights.Keys) &&
                    result.TailWeights.Values.All(w => w > 0 && w <= 1));
                ++samples;
            }
        }
        check($"game tails: {samples} meshes with real skin weights", samples >= 4);
    }

    private static void ProbeFile(string tag, byte[] data, Action<string, bool> check)
    {
        var clock = Stopwatch.StartNew();
        var meshes = ModelDecode.DecodeLod0(MdlFile.Read(data));
        var picker = new SurfacePicker();
        foreach (var m in meshes) picker.Add(m, "test");
        var rest = meshes.SelectMany(m => m.BoneNames).Where(n => n.Length > 0).Distinct().ToDictionary(n => n, n => (Vector3.Zero, Quaternion.Identity));
        var pose = rest.ToDictionary(x => x.Key, x => new LiveBone(x.Key, default, Vector3.Zero, Quaternion.Identity));
        var rays = new List<SurfaceRay>();
        foreach (var mesh in meshes.Where(m => m.Weights.Length > 0))
        {
            Vector3 V(int i) => new(mesh.Positions.AsSpan(3 * mesh.Indices[i], 3));
            for (int i = 0; i < mesh.Indices.Length - 2 && rays.Count < 80; i += 3 * Math.Max(1, mesh.Indices.Length / 210))
            {
                var a = V(i); var b = V(i + 1); var c = V(i + 2);
                var dir = Vector3.Cross(b - a, c - a);
                if (dir.LengthSquared() < 1e-17f) continue;
                dir = Vector3.Normalize(dir);
                rays.Add(new((a + b + c) / 3 + dir * .1f, -dir));
            }
        }
        var ms = clock.Elapsed.TotalMilliseconds;
        clock.Restart();
        var got = 0;
        var tested = 0L;
        foreach (var ray in rays)
        {
            var h = picker.Pick(ray, rest, pose);
            if (h.Count > 0 && h[0].Distance < .101f && Math.Abs(h[0].Weights.Sum(w => w.Weight) - 1) < 1e-3) got++;
            tested += picker.Tested;
        }
        Console.WriteLine($"MODEL {tag} {picker.MeshCount} meshes {picker.Vertices} vertices {picker.Triangles} tris | {got}/{rays.Count} | load {ms:F1} ms | mean {clock.Elapsed.TotalMilliseconds / Math.Max(1, rays.Count):F3} ms, {tested / Math.Max(1, rays.Count)} triangles");
        check($"model rays {tag}", rays.Count > 0 && got >= .95f * rays.Count && picker.Unmatched == 0);
        ProbePose(tag, meshes, picker, pose, check);
    }

    private static void ProbePose(string tag, IEnumerable<DecodedMesh> meshes, SurfacePicker picker,
        Dictionary<string, LiveBone> pose, Action<string, bool> check)
    {
        // Cross-check against independent point-by-point skinning using quaternion
        // transforms. The picking implementation uses matrices and block culling.
        var random = new Random(7742);
        float R(float max) => (random.NextSingle() * 2 - 1) * max;
        Vector3 V(float max) => new(R(max), R(max), R(max));
        var bind = pose.Keys.ToDictionary(n => n, n => (Position: new Vector3(0, 1.3f, 0) + V(.08f),
            Rotation: Quaternion.CreateFromYawPitchRoll(R(.7f), R(.7f), R(.7f))));
        int rays = 0, passed = 0, occluded = 0;
        var clock = Stopwatch.StartNew();
        for (int frame = 0; frame < 4; frame++)
        {
            var common = Quaternion.CreateFromYawPitchRoll(.1f * frame, .12f * frame, -.05f * frame);
            foreach (var (name, rest) in bind)
            {
                var joint = pose[name];
                pose[name] = joint with
                {
                    Model = Vector3.Transform(rest.Position, common) + V(.0015f),
                    ModelRotation = common * rest.Rotation * Quaternion.CreateFromYawPitchRoll(R(.018f), R(.01f), R(.02f)),
                    ModelScale = Vector3.One + V(.04f)
                };
            }
            var all = new List<(Vector3 A, Vector3 B, Vector3 C, Vector3 N)>();
            var targets = new List<(Vector3 Point, Vector3 Normal)>();
            foreach (var m in meshes.Where(mesh => mesh.Weights.Length > 0 && mesh.Indices.Length >= 3))
            {
                var slots = m.Weights.Length / m.VertexCount;
                Vector3 Point(int index)
                {
                    int vertex = m.Indices[index];
                    var input = new Vector3(m.Positions.AsSpan(vertex * 3, 3));
                    var result = Vector3.Zero;
                    float total = 0;
                    for (int i = vertex * slots; i < (vertex + 1) * slots; i++)
                    {
                        if (m.Weights[i] <= 0 || m.BoneIndices[i] >= m.BoneNames.Length) continue;
                        var name = m.BoneNames[m.BoneIndices[i]];
                        if (!bind.TryGetValue(name, out var rest)) continue;
                        var next = pose[name];
                        var local = Vector3.Transform(input - rest.Position, Quaternion.Inverse(rest.Rotation));
                        result += (Vector3.Transform(local * next.ModelScale, next.ModelRotation) + next.Model) * m.Weights[i];
                        total += m.Weights[i];
                    }
                    return total >= .75f ? result / total : new(float.NaN);
                }
                var verts = Enumerable.Range(0, m.Indices.Length).Select(Point).ToArray();
                for (int i = 0; i < verts.Length - 2; i += 3)
                {
                    var normal = Vector3.Cross(verts[i + 1] - verts[i], verts[i + 2] - verts[i]);
                    if (normal.LengthSquared() > 1e-22f)
                        all.Add((verts[i], verts[i + 1], verts[i + 2], Vector3.Normalize(normal)));
                }
                for (int sample = 0; sample < 8; sample++)
                {
                    int n = random.Next(m.Indices.Length / 3) * 3;
                    var a = Point(n); var b = Point(n + 1); var c = Point(n + 2);
                    var normal = Vector3.Cross(b - a, c - a);
                    if (!(normal.LengthSquared() > 1e-14f)) continue;
                    normal = Vector3.Normalize(normal);
                    var point = a * .25f + b * .35f + c * .4f;
                    targets.Add((point, normal));
                }
            }
            foreach (var (point, normal) in targets)
            {
                var origin = point + normal * .00025f;
                var actual = picker.Pick(new(origin, -normal), bind, pose);
                rays++;
                // The targeted triangle may be covered by e.g. eyelids or a second
                // clothing shell. Check the nearest surface of the entire posed
                // model against an independent, unculled plane/edge reference.
                float nearest = float.MaxValue;
                Vector3 expected = default;
                foreach (var (a, b, c, n) in all)
                {
                    float dot = Vector3.Dot(n, -normal);
                    if (Math.Abs(dot) < 1e-8f) continue;
                    float distance = Vector3.Dot(a - origin, n) / dot;
                    if (distance <= 0 || distance >= nearest) continue;
                    var p = origin - normal * distance;
                    if (Vector3.Dot(Vector3.Cross(b - a, p - a), n) < 0 ||
                        Vector3.Dot(Vector3.Cross(c - b, p - b), n) < 0 ||
                        Vector3.Dot(Vector3.Cross(a - c, p - c), n) < 0) continue;
                    nearest = distance;
                    expected = p;
                }
                if (nearest < .00024f) occluded++;
                if (actual.Count > 0 && Vector3.Distance(expected, actual[0].Position) < .00001f &&
                    Math.Abs(actual[0].Weights.Sum(w => w.Weight) - 1) < 1e-4 && Vector3.Dot(-normal, actual[0].Normal) <= 1e-5f)
                    passed++;
                else if (rays - passed < 3)
                    Console.WriteLine($"Mismatch {tag} expected {nearest:R} got {actual.FirstOrDefault()?.Distance:R}");
            }
        }
        Console.WriteLine($"POSE {tag} | {passed}/{rays} | {occluded} occluded | reference + pick {clock.Elapsed.TotalMilliseconds / Math.Max(1, rays):F3} ms");
        check($"posed model rays {tag}", rays > 0 && passed == rays);
    }
}
