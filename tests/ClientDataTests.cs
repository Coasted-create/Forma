using System.Numerics;
using System.Text;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;
using GameCamera = FFXIVClientStructs.FFXIV.Client.Game.Camera;
using Forma;

/// <summary>Actual SDK memory layouts, synthetic data owned entirely by this test process. No native game call.</summary>
internal static unsafe class ClientDataTests
{
    internal static void Run(Action<string, bool> check, string root)
    {
        var host = new PluginSmokeTests.Host(Path.Combine(root, "structures"));
        var logger = (IPluginLog)host.Get(typeof(IPluginLog));
        var hooks = (IGameInteropProvider)host.Get(typeof(IGameInteropProvider));
        using var speed = new AnimationSpeed(hooks, logger, false);
        speed.Hold(0, .5f);
        check("client: unavailable timelines do not acquire an animation hook", !speed.CanHold && !speed.Listening && speed.Held == 0 && !host.Calls.Any(c => c.StartsWith("Hook")));
        var original = default(GameCamera);
        original.DirH = .15f;
        original.DirV = -.07f;
        original.Distance = 6;
        original.MinFoV = .45f;
        original.MaxFoV = 1.2f;
        original.FoV = .85f;
        original.TiltOffset = .02f;
        var replacement = default(GameCamera);
        nint pointer = (nint)(&original);
        bool inUse = true;
        using var camera = new FocusCamera(logger, active => active && !inUse ? 0 : pointer);
        camera.Begin();
        camera.Zoom = 5;
        camera.TurnTo(1, .12f);
        camera.Centre();
        camera.Update(Vector3.UnitZ, .7f);
        check("client: focus changes only test camera lens and angles", camera.On && Math.Abs(original.MinFoV - .24f) < .00001f &&
            original.FoV == original.MinFoV && original.DirH != .15f && original.DirV != -.07f);
        original.Distance = 2; original.TiltOffset = .38f;
        inUse = false;
        camera.End();
        check("client: camera restores all seven fields when no longer active", !camera.On && camera.Zoom == 1 &&
            original.DirH == .15f && original.DirV == -.07f && original.Distance == 6 && original.MinFoV == .45f &&
            original.MaxFoV == 1.2f && original.FoV == .85f && original.TiltOffset == .02f);
        inUse = true;
        camera.Begin();
        pointer = (nint)(&replacement);
        camera.End();
        check("client: replaced camera is untouched", !camera.On && replacement.FoV == 0 && replacement.MinFoV == 0 && replacement.Distance == 0);
        camera.Begin();
        check("client: invalid camera range cannot start focus", !camera.On);

        var skeleton = default(Skeleton);
        check("client: absent skeleton", SculptBones.Read(0, out _, out _).Count == 0 && SculptBones.ReadRest(0, true).Count == 0 &&
            SculptBones.ReadReferencePose(&skeleton, true).Count == 0);
        var partials = stackalloc PartialSkeleton[2];
        new Span<PartialSkeleton>(partials, 2).Clear();
        skeleton.PartialSkeletons = partials;
        skeleton.PartialSkeletonCount = 2;
        skeleton.Transform.Position = new(7, 3, 1);
        skeleton.Transform.Scale = new(2, 2, 2);
        skeleton.Transform.Rotation = new(0, 0, 0, 1);
        const int count = 7;
        var names = stackalloc byte[count * 32];
        var bones = stackalloc hkaBone[count];
        var parents = stackalloc short[count];
        var local = stackalloc hkQsTransformf[count];
        var posed = stackalloc hkQsTransformf[count];
        var labels = new[] { "j_kosi", "j_kao", "j_kao", "j_f_hana", "extra_l", "cycle", "bad" };
        var parentIndices = new short[] { -1, 0, -1, 0, 1, 3, 0 };
        for (int i = 0; i < count; i++)
        {
            bones[i] = default;
            var bytes = new Span<byte>(names + i * 32, 32);
            bytes.Clear();
            Encoding.UTF8.GetBytes(labels[i], bytes);
            bones[i].Name.StringAndFlag = names + i * 32;
            parents[i] = parentIndices[i];
            local[i] = default;
            local[i].Rotation.W = 1;
            local[i].Scale.X = local[i].Scale.Y = local[i].Scale.Z = 1;
            local[i].Translation.Y = i == 0 ? 1 : i == 1 ? .6f : 0;
            local[i].Translation.Z = i == 3 ? .1f : 0;
            local[i].Translation.X = i == 4 ? .075f : 0;
            posed[i] = local[i];
            if (i >= 1) posed[i].Translation.Y = 1.6f;
        }
        local[6].Rotation.W = 0;
        posed[6].Translation.Z = float.NaN;
        posed[4].Scale.X = 1.15f;
        var rigs = stackalloc hkaSkeleton[2];
        var poses = stackalloc hkaPose[2];
        for (int part = 0; part < 2; part++)
        {
            int offset = part == 0 ? 0 : 2, length = part == 0 ? 2 : 5;
            rigs[part] = default;
            rigs[part].Bones.Data = bones + offset;
            rigs[part].ParentIndices.Data = parents + offset;
            rigs[part].ReferencePose.Data = local + offset;
            rigs[part].Bones.Length = rigs[part].ParentIndices.Length = rigs[part].ReferencePose.Length = length;
            poses[part] = default;
            poses[part].Skeleton = &rigs[part];
            poses[part].ModelPose.Data = posed + offset;
            poses[part].ModelPose.Length = length;
            partials[part].HavokPoses[0] = (ulong)(&poses[part]);
        }
        var rest = SculptBones.ReadReferencePose(&skeleton, true);
        var plain = SculptBones.ReadReferencePose(&skeleton, false);
        check("client: head inherits matching attachment across partial skeletons", rest.Count == 4 && rest["j_f_hana"].Position == new Vector3(0, 1.6f, .1f) &&
            rest["extra_l"].Position == new Vector3(.075f, 1.6f, .1f) && plain["j_f_hana"].Position.Y == 0);
        check("client: reference pose rejects cyclic parent and zero rotation", !rest.ContainsKey("cycle") && !rest.ContainsKey("bad"));
        var rig = SculptBones.ReadPose(&skeleton, out var rotation, out var scale);
        check("client: world position, local parent, extra bone, scale and invalid joint",
            rig["j_kosi"].World == new Vector3(7, 5, 1) && rig["j_f_hana"].Parent == "j_kao" &&
            rig["extra_l"].Parent == "j_f_hana" && rig["extra_l"].ModelScale.X == 1.15f && !rig.ContainsKey("bad") &&
            scale == new Vector3(2) && rotation == Quaternion.Identity);
        skeleton.PartialSkeletonCount = 33;
        check("client: outlandish partial count rejected", SculptBones.ReadPose(&skeleton, out _, out _).Count == 0 &&
            SculptBones.ReadReferencePose(&skeleton, true).Count == 0);
        skeleton.PartialSkeletonCount = 2;
        skeleton.Transform.Scale = new(1, 0, 1);
        check("client: non-invertible world transform rejected", SculptBones.ReadPose(&skeleton, out _, out _).Count == 0);
    }
}
