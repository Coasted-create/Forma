// Adapted for Forma from Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Newtonsoft.Json.Linq;

namespace Forma;

public sealed partial class Sculptor
{
    /// <summary> True when directions go by the rest pose (for the test line). </summary>
    public bool ByRestPose => _restPose.Count > 0;

    /// <summary> How the bone is turned for the purpose of directions: as it rests, else as it is. </summary>
    private Quaternion Stand(LiveBone bone)
        => _restPose.TryGetValue(bone.Name, out var rest) ? rest.Rotation : bone.ModelRotation;

    /// <summary> Which side of the body a bone is on (as it rests): 1, -1, or 0 for the middle. </summary>
    private float SideOf(LiveBone bone)
    {
        var x = _restPose.TryGetValue(bone.Name, out var rest) ? rest.Position.X : bone.Model.X;
        return MathF.Abs(x) > 0.0005f ? MathF.Sign(x) : 0f;
    }

    /// <summary>
    /// The direction an arm or leg part runs in as the body rests (towards the next part down the limb); null for
    /// anything else, or without a rest pose. Arms rest slanted, so "thicker" cannot be said in side, up and front.
    /// </summary>
    private Vector3? LimbRuns(LiveBone bone)
    {
        var name = bone.Name;
        if (name.Length < 3 || !_restPose.TryGetValue(name, out var here))
            return null;
        var side = name[^2..];
        var next = name[..^2] switch
        {
            "j_ude_a" => "j_ude_b",
            "j_ude_b" => "j_te",
            "j_asi_a" => "j_asi_b",
            "j_asi_b" => "j_asi_c",
            "j_asi_c" => "j_asi_d",
            _ => null,
        };
        if (next is null || !_restPose.TryGetValue(next + side, out var there))
            return null;
        var runs = there.Position - here.Position;
        return runs.LengthSquared() > 1e-8f ? Vector3.Normalize(runs) : null;
    }

    /// <summary> A size change given in the body's directions (wide, high, deep), as factors for the bone's own axes. </summary>
    private Vector3 LocalSize(LiveBone bone, Vector3 wideHighDeep)
        => SculptMath.LocalSize(Stand(bone), wideHighDeep);

    /// <summary>
    /// A move given in the body's directions (side, up, front; as the body rests), in the bone's own directions: that is
    /// how Customize+ stores it (it adds a move turned by the bone's own rotation).
    /// </summary>
    private Vector3 ToLocal(LiveBone bone, Vector3 body)
        => Vector3.Transform(body, Quaternion.Inverse(Stand(bone)));

    /// <summary> A move as you see it on the character right now (in the model as it is posed), in the bone's own directions. </summary>
    private static Vector3 SeenToLocal(LiveBone bone, Vector3 seen)
        => Vector3.Transform(seen, Quaternion.Inverse(bone.ModelRotation));

    /// <summary> A direction as you see it on the character right now, as a direction of the resting body. </summary>
    private Vector3 SeenToBody(LiveBone bone, Vector3 seen)
        => Vector3.Transform(SeenToLocal(bone, seen), Stand(bone));

    /// <summary>
    /// A direction of the resting body (side, up, front) as it lies on the character right now for this bone: with the
    /// head tilted, "up" for a part of the face is tilted with it. For the arrows on the part you hold.
    /// </summary>
    public Vector3 BodyToSeen(LiveBone bone, Vector3 body)
        => Vector3.Transform(ToLocal(bone, body), bone.ModelRotation);

    /// <summary> Moves a bone by a distance as you see it on the character (in the model as it is posed), no twin. </summary>
    public void Nudge(LiveBone bone, Vector3 modelDelta)
    {
        var (m, t, s) = Get(bone.Name);
        Set(bone.Name, m + SeenToLocal(bone, modelDelta), t, s);
    }

    /// <summary>
    /// Moves a bone's twin the mirrored way. The mirror is the body's own (through the middle of the face for a part of
    /// the face, however the head is held), not the room's: the move is taken to the resting body, flipped left to right
    /// there, and given to the twin.
    /// </summary>
    public void NudgeTwin(LiveBone bone, LiveBone twin, Vector3 modelDelta)
    {
        var (m, t, s) = Get(twin.Name);
        Set(twin.Name, m + SculptMath.TwinMove(modelDelta, bone.ModelRotation, Stand(bone), Stand(twin)), t, s);
    }

    /// <summary> Moves a bone; its twin moves mirrored when symmetry is on. </summary>
    public void MoveModel(LiveBone bone, Vector3 modelDelta)
    {
        if (!CanChange(bone.Name)) return;
        Nudge(bone, modelDelta);
        if (Mirrors(bone.Name) && SculptBones.MirrorOf(bone.Name) is { } twin && Live.TryGetValue(twin, out var other))
            NudgeTwin(bone, other, modelDelta);
    }

    /// <summary> Turns a bone around an axis as you see it on the character; its twin turns the mirrored way. </summary>
    public void TurnModel(LiveBone bone, Vector3 modelAxis, float radians)
    {
        if (!CanChange(bone.Name)) return;
        Spin(bone, SeenToLocal(bone, modelAxis), radians);
        if (Mirrors(bone.Name) && SculptBones.MirrorOf(bone.Name) is { } twin && Live.TryGetValue(twin, out var other))
        {
            var body = SeenToBody(bone, modelAxis);
            Spin(other, ToLocal(other, body with { X = -body.X }), -radians);
        }
    }

    private void Spin(LiveBone bone, Vector3 axis, float radians)
    {
        if (axis.LengthSquared() < 1e-8f)
            return;
        var (m, t, s) = Get(bone.Name);
        var q = ToQuaternion(t) * Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), radians);
        Set(bone.Name, m, ToEuler(q), s);
    }

    private static Quaternion ToQuaternion(Vector3 degrees)
        => SculptMath.ToQuaternion(degrees);

    private static Vector3 ToEuler(Quaternion q)
        => SculptMath.ToEuler(q);

    public void Scale(string bone, Vector3 factor)
    {
        if (!CanChange(bone)) return;
        Apply(bone);
        if (Mirrors(bone) && SculptBones.MirrorOf(bone) is { } twin)
            Apply(twin);

        void Apply(string name)
        {
            var (m, t, s) = Get(name);
            Set(name, m, t, s * factor);
        }
    }

    /// <summary>
    /// Sizes a bone in the model's directions (wide, high, deep; as powers), whichever way the bone is turned; its twin gets
    /// the same.
    /// </summary>
    public void ScaleModel(LiveBone bone, Vector3 wideHighDeep)
    {
        if (!CanChange(bone.Name)) return;
        Apply(bone);
        if (Mirrors(bone.Name) && SculptBones.MirrorOf(bone.Name) is { } twin && Live.TryGetValue(twin, out var other))
            Apply(other);

        void Apply(LiveBone b)
        {
            var (m, t, s) = Get(b.Name);
            Set(b.Name, m, t, s * LocalSize(b, wideHighDeep));
        }
    }

}
