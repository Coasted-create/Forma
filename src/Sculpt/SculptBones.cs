// Modified for Forma, based on Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.Havok.Animation.Rig;
using CsCharacterBase = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CharacterBase;
using CsGameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using CsSceneObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Object;

namespace Forma;

/// <summary> What is known about a bone by name: what to call it, which part of the body it belongs to, its twin. </summary>
public sealed record BoneInfo(string Name, string Display, string Family, bool Standard, string? Mirror);

/// <summary>
/// The bones of a character: the table of names (from Customize+, so the words match what you see there) and where each
/// one is right now, read from the game's skeleton.
/// </summary>
public static unsafe class SculptBones
{
    private static Dictionary<string, BoneInfo>? _table;

    public static IReadOnlyDictionary<string, BoneInfo> Table
    {
        get
        {
            if (_table is not null)
                return _table;
            var table = new Dictionary<string, BoneInfo>(StringComparer.Ordinal);
            using var stream = typeof(SculptBones).Assembly.GetManifestResourceStream("Forma.bones.csv");
            if (stream is not null)
            {
                using var reader = new StreamReader(stream);
                while (reader.ReadLine() is { } line)
                {
                    if (line.StartsWith('#'))
                        continue;
                    var p = line.Split(',');
                    if (p.Length < 7)
                        continue;
                    table[p[0]] = new BoneInfo(p[0], p[1], p[2], p[3] == "TRUE", p[6].Length > 0 ? p[6] : null);
                }
            }

            return _table = table;
        }
    }

    public static BoneInfo? Info(string bone)
        => Table.GetValueOrDefault(bone);

    /// <summary> The twin on the other side (from the table, else by the _l/_r ending). </summary>
    public static string? MirrorOf(string bone)
    {
        if (Info(bone)?.Mirror is { } m)
            return m;
        if (bone.EndsWith("_l", StringComparison.Ordinal))
            return bone[..^2] + "_r";
        if (bone.EndsWith("_r", StringComparison.Ordinal))
            return bone[..^2] + "_l";
        return null;
    }

    /// <summary>
    /// Where every bone is in the skeleton's rest pose (the pose the models are stored in), in the model's space. The
    /// face, hair and other parts are skeletons of their own that hang on a bone of the body's: with
    /// <paramref name="hang"/>, their first bone is put where the body's skeleton has the bone of that name.
    /// </summary>
    public static Dictionary<string, (Vector3 Position, Quaternion Rotation)> ReadRest(nint gameObject, bool hang)
    {
        return ReadReferencePose(SkeletonOf(gameObject), hang);
    }

    private static Skeleton* SkeletonOf(nint gameObject)
    {
        if (gameObject == 0) return null;
        var draw = ((CsGameObject*)gameObject)->DrawObject;
        return draw != null && ((CsSceneObject*)draw)->GetObjectType() == ObjectType.CharacterBase
            ? ((CsCharacterBase*)draw)->Skeleton : null;
    }

    internal static Dictionary<string, (Vector3 Position, Quaternion Rotation)> ReadReferencePose(Skeleton* skeleton, bool hang)
    {
        var result = new Dictionary<string, (Vector3, Quaternion)>(StringComparer.Ordinal);
        if (skeleton == null || skeleton->PartialSkeletons == null || skeleton->PartialSkeletonCount is <= 0 or > 32)
            return result;

        for (var i = 0; i < skeleton->PartialSkeletonCount; ++i)
        {
            var poses = skeleton->PartialSkeletons[i].HavokPoses;
            if (poses.Length == 0 || poses[0] == 0)
                continue;
            var havok = ((hkaPose*)poses[0])->Skeleton;
            if (havok == null || havok->Bones.Data == null || havok->ReferencePose.Data == null || havok->ParentIndices.Data == null)
                continue;
            var count = Math.Min(havok->Bones.Length, Math.Min(havok->ReferencePose.Length, havok->ParentIndices.Length));
            if (count <= 0 || count > 2048)
                continue;

            var position = new Vector3[count];
            var rotation = new Quaternion[count];
            var done = new bool[count];
            for (var b = 0; b < count; ++b)
                Place(b, 0);

            for (var b = 0; b < count; ++b)
            {
                var name = havok->Bones.Data[b].Name.String;
                if (ShapeCodec.IsBone(name) && done[b] && float.IsFinite(position[b].LengthSquared() + rotation[b].LengthSquared()) &&
                    rotation[b].LengthSquared() > .5f)
                    result.TryAdd(name!, (position[b], Quaternion.Normalize(rotation[b])));
            }

            void Place(int b, int depth)
            {
                if (done[b] || depth > 256)
                    return;
                var t = havok->ReferencePose.Data[b];
                var local = new Vector3(t.Translation.X, t.Translation.Y, t.Translation.Z);
                var turn = new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W);
                if (!float.IsFinite(local.LengthSquared() + turn.LengthSquared()) || turn.LengthSquared() < .5f) return;
                turn = Quaternion.Normalize(turn);
                var parent = havok->ParentIndices.Data[b];
                if (parent >= count || parent == b) return;
                if (parent < 0)
                {
                    // the first bone of a part that hangs on the body: where the body has it
                    var name = havok->Bones.Data[b].Name.String;
                    if (hang && i > 0 && !string.IsNullOrEmpty(name) && result.TryGetValue(name, out var body))
                        (position[b], rotation[b]) = body;
                    else
                        (position[b], rotation[b]) = (local, turn);
                }
                else
                {
                    Place(parent, depth + 1);
                    if (!done[parent]) return;
                    rotation[b] = Quaternion.Normalize(rotation[parent] * turn);
                    position[b] = position[parent] + Vector3.Transform(local, rotation[parent]);
                }

                done[b] = true;
            }
        }

        return result;
    }

    /// <summary> Every bone of a character with its place in the world and in the model. Draw or framework thread. </summary>
    public static Dictionary<string, LiveBone> Read(nint gameObject, out Quaternion rootRotation, out Vector3 rootScale)
    {
        return ReadPose(SkeletonOf(gameObject), out rootRotation, out rootScale);
    }

    internal static Dictionary<string, LiveBone> ReadPose(Skeleton* skeleton, out Quaternion rootRotation, out Vector3 rootScale)
    {
        rootRotation = Quaternion.Identity;
        rootScale = Vector3.One;
        var result = new Dictionary<string, LiveBone>(StringComparer.Ordinal);
        if (skeleton == null || skeleton->PartialSkeletons == null || skeleton->PartialSkeletonCount is <= 0 or > 32)
            return result;

        var position = (Vector3)skeleton->Transform.Position;
        rootRotation = (Quaternion)skeleton->Transform.Rotation;
        rootScale = (Vector3)skeleton->Transform.Scale;
        if (!float.IsFinite(position.LengthSquared() + rootScale.LengthSquared() + rootRotation.LengthSquared()) ||
            rootRotation.LengthSquared() < .5f || Math.Min(Math.Min(Math.Abs(rootScale.X), Math.Abs(rootScale.Y)), Math.Abs(rootScale.Z)) < .0001f)
            return result;
        rootRotation = Quaternion.Normalize(rootRotation);
        for (var i = 0; i < skeleton->PartialSkeletonCount; ++i)
        {
            var poses = skeleton->PartialSkeletons[i].HavokPoses;
            if (poses.Length == 0 || poses[0] == 0)
                continue;
            var pose = (hkaPose*)poses[0];
            var havok = pose->Skeleton;
            if (havok == null || havok->Bones.Data == null || pose->ModelPose.Data == null)
                continue;
            var count = Math.Min(havok->Bones.Length, pose->ModelPose.Length);
            if (count <= 0 || count > 2048)
                continue;
            for (var b = 0; b < count; ++b)
            {
                var name = havok->Bones.Data[b].Name.String;
                if (string.IsNullOrEmpty(name) || result.ContainsKey(name))
                    continue;
                var t = pose->ModelPose.Data[b];
                var model = new Vector3(t.Translation.X, t.Translation.Y, t.Translation.Z);
                var rot = new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W);
                if (float.IsNaN(model.X) || float.IsNaN(rot.W))
                    continue;
                var world = position + Vector3.Transform(model * rootScale, rootRotation);
                var size = new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z);
                if (float.IsNaN(size.X) || size.LengthSquared() < 1e-8f)
                    size = Vector3.One;
                if (!float.IsFinite(model.LengthSquared() + world.LengthSquared() + rot.LengthSquared() + size.LengthSquared()) ||
                    rot.LengthSquared() < .5f || !ShapeCodec.IsBone(name)) continue;
                var parent = havok->ParentIndices.Data != null && b < havok->ParentIndices.Length ? havok->ParentIndices.Data[b] : -1;
                var parentName = parent >= 0 && parent < count && parent != b ? havok->Bones.Data[parent].Name.String : null;
                result[name] = new LiveBone(name, world, model, Quaternion.Normalize(rot)) { ModelScale = size, Parent = parentName };
            }
        }

        return result;
    }
}
