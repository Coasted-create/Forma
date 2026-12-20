using System.Numerics;
using Forma;
using Forma.Model;

internal static class EquipmentFitTests
{
    private const string Proxy = "chara/human/c0801/obj/body/b0003/model/c0801b0003_top.mdl";
    private static LiveModel Slot(int slot, string path) => new(slot, path, uint.MaxValue, 0, [])
        { Wearer = 801, EquipmentRace = EquipmentFit.ModelRace(path) };

    internal static void Basic(Action<string, bool> check)
    {
        check("studio fit: recognize equipment, accessory and connector slots without treating hair as gear",
            EquipmentFit.ModelRace(@"D:\renamed\C0201E6157_DWN.MDL") == 201 &&
            EquipmentFit.ModelRace("chara/accessory/a0013/model/c0101a0013_nek.mdl") == 101 &&
            EquipmentFit.ModelRace("c0201b0002_top.mdl") == 201 &&
            EquipmentFit.ModelRace("c0801h0001_hir.mdl") == 0 &&
            EquipmentFit.ModelRace("c0201e01_top.mdl") == 0 && EquipmentFit.ModelRace("short") == 0);
        check("studio fit: slot roles survive renamed mod files", Slot(3, "leg.mdl").Part == "body" &&
            Slot(10, "new.mdl").Part == "hair" && Slot(11, "other.mdl").Part == "face" &&
            Slot(12, "ear.mdl").Part == "body" && Slot(6, "charm.mdl").Part == "extra");
        int reads = 0;
        var result = LiveSurface.Decode([Slot(15, "renamed.mdl"), new(0, Proxy, uint.MaxValue, 0, [])],
            _ => { reads++; return null; }, default);
        check("studio fit: body proxy excluded before loading and never counted as a failure",
            reads == 0 && result.Failed == 0 && result.Models == 0 && result.Picker.MeshCount == 0 &&
            !Slot(13, "connector-a.mdl").IsBodyProxy && !Slot(14, "connector-b.mdl").IsBodyProxy);
        check("studio fit: corrupt deformer tables rejected safely", EquipmentFit.Read(null, 801) == null &&
            EquipmentFit.Read(new byte[25], 801) == null && EquipmentFit.Read([255, 0, 0, 0], 801) == null);
    }

    internal static void Game(Lumina.GameData game, Action<string, bool> check, string? proof)
    {
        byte[]? Load(string path) => game.GetFile(path)?.Data;
        var bytes = Load(EquipmentFit.GamePath)!;
        var fit = EquipmentFit.Read(bytes, 801)!;
        check("studio fit: c0801 accepts both parent and grandparent gear only",
            fit.Supports(201) && fit.Supports(101) && !fit.Supports(801) && !fit.Supports(701));
        var corrupt = bytes.ToArray();
        Array.Fill(corrupt, (byte)0, 4 + BitConverter.ToInt32(bytes) * 12, 8);
        check("studio fit: invalid tree or truncated PBD cannot leave a partial fit",
            EquipmentFit.Read(corrupt, 801) == null && EquipmentFit.Read(bytes[..900], 801) == null);
        var extras = new DecodedMesh
        {
            Positions = [0, 1.4f, 0, 0, 1.4f, 0, 0, 1.4f, 0], BoneNames = ["j_kubi", "mod_collar", "unknown"],
            BoneIndices = [0, 1, 2], Weights = [1, 1, 1]
        };
        fit.Apply(extras, 201, new Dictionary<string, string?> { ["mod_collar"] = "j_kubi" });
        check("studio fit: mod collar follows its parent while unbound points stay in place",
            extras.Positions[1] < 1.36f && extras.Positions[1] == extras.Positions[4] && extras.Positions[7] == 1.4f);

        var top = Slot(1, "chara/equipment/e0000/model/c0201e0000_top.mdl");
        var neck = Slot(13, "chara/human/c0801/obj/body/b0002/model/c0801b0002_top.mdl");
        var seams = Slot(14, "chara/human/c0201/obj/body/b0002/model/c0201b0002_top.mdl");
        var face = Slot(11, "chara/human/c0801/obj/face/f0001/model/c0801f0001_fac.mdl");
        var legs = Slot(3, "chara/equipment/e0000/model/c0201e0000_dwn.mdl");
        var boots = Slot(4, "chara/equipment/e0000/model/c0201e0000_sho.mdl");
        var hands = Slot(2, "chara/equipment/e0000/model/c0201e0000_glv.mdl");
        var proxy = Slot(15, Proxy);
        LiveModel[] slots = [top, hands, legs, boots, face, neck, seams, proxy];
        var scene = LiveSurface.Decode(slots, Load, default);
        var meshes = scene.Picker.StudioMeshes();
        check("studio fit: seven visible model slots, both connectors, no second body or head",
            scene.Models == 7 && scene.Failed == 0 && scene.Unfitted == 0 &&
            meshes.Select(m => m.Slot).Distinct().Order().SequenceEqual([1,2,3,4,11,13,14]));
        var plain = LiveSurface.Decode([top with { Wearer = 201 }], Load, default);
        static float Highest(IEnumerable<BenchMesh> list, int slot)
            => list.Where(m => m.Slot == slot).Max(m => m.Triangles.Max(i => m.Rest[i].Y));
        var originalY = Highest(plain.Picker.StudioMeshes(), 1);
        var collarY = Highest(meshes, 1);
        var neckY = Highest(meshes, 13);
        check($"studio fit: collar error in mm {Math.Abs(originalY - neckY) * 1000:F3} -> {Math.Abs(collarY - neckY) * 1000:F3}",
            originalY - neckY > .05f && Math.Abs(collarY - neckY) < .00001f);
        var fallback = LiveSurface.Decode([top], p => p == "mods/broken.pbd" ? [0] : Load(p), default, null, "mods/broken.pbd");
        check("studio fit: broken replacement falls back to the game palette", Highest(fallback.Picker.StudioMeshes(), 1) == collarY);
        var missing = LiveSurface.Decode([top], p => p == EquipmentFit.GamePath ? null : Load(p), default);
        check("studio fit: missing fit data is reported without losing the original garment",
            missing.Unfitted == 1 && Highest(missing.Picker.StudioMeshes(), 1) == originalY);
        var bareFace = LiveSurface.Decode([face], Load, default).Picker.StudioMeshes();
        check("studio fit: no double scaling on native face or connector", meshes.First(m => m.Slot == 11).Rest.SequenceEqual(bareFace.First().Rest) &&
            neckY == Highest(LiveSurface.Decode([neck], Load, default).Picker.StudioMeshes(), 13));
        var noProxy = LiveSurface.Decode(slots[..^1], Load, default);
        check("studio fit: proxy cannot change picks, anchors, studio or shape scans",
            scene.Picker.Triangles == noProxy.Picker.Triangles && scene.Anchors.SequenceEqual(noProxy.Anchors));
        var names = meshes.SelectMany(m => m.BoneNames).Distinct().ToArray();
        var live = names.ToDictionary(n => n, n => new LiveBone(n, default, default, Quaternion.Identity));
        var rest = names.ToDictionary(n => n, n => (Vector3.Zero, Quaternion.Identity));
        const string facePath = "chara/human/c0801/obj/face/f0001/material/mt_c0801f0001_fac_a.mtrl";
        var faceMaterial = MaterialFile.Read(Load(facePath)!, out _)!;
        var mdl = MdlFile.Read(Load(face.Path)!);
        var matched = mdl.Materials.Select(name => facePath.EndsWith(name, StringComparison.OrdinalIgnoreCase)
            ? new LiveMaterial(facePath, faceMaterial.Textures.ToArray()) : null).ToArray();
        var palette = StudioMaterials.Load([face with { Materials = matched }], Load, default);
        var preview = new BodyStudioRenderer(scene.Picker, _ => palette);
        var textured = preview.Render(new BodyStudioView(450,650,0,0,default,1,StudioPose.Current,
            StudioLighting.Soft,true,0), live, rest, default);
        var renderer = new BodyStudioRenderer(scene.Picker);
        var clay = renderer.Render(new BodyStudioView(450,650,0,0,default,1,StudioPose.Current,
            StudioLighting.Soft,true,0), live, rest, default);
        check("studio: archive face material and UVs change the rendered skin",
            palette.Count > 0 && textured.Textured > 0 && textured.Pixels.Where((v,i) => v != clay.Pixels[i]).Count() > 200);
        var comparison = new BodyStudioRenderer(noProxy.Picker);
        if (proof != null) Directory.CreateDirectory(proof);
        foreach (var (angle, name) in new[] { (0f, "front"), (-MathF.PI / 2, "side"), (MathF.PI, "back") })
        {
            var view = new BodyStudioView(450, 650, angle, 0, default, 1, StudioPose.Current,
                StudioLighting.Soft, true, (int)(angle * 10));
            var image = renderer.Render(view, live, rest, default);
            check($"studio fit: {name} has exactly the single-body pixels with proxy slot present",
                image.Omitted == 0 && image.Pixels.Where((_, i) => i % 4 == 0).Count(c => c != image.Pixels[0]) > 12000 &&
                image.Pixels.SequenceEqual(comparison.Render(view, live, rest, default).Pixels));
            if (proof != null) UiRenderer.SaveStudio(Path.Combine(proof, name + ".png"), image);
        }
    }
}
