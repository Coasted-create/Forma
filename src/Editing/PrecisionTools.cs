using System.Numerics;

namespace Forma;

public sealed partial class Sculptor
{
    internal Vector3 Axis(LiveBone bone, int axis, AxisSpace space, Quaternion root)
    {
        var unit = axis switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ };
        return space switch
        {
            AxisSpace.World => Vector3.Transform(unit, Quaternion.Inverse(root)),
            AxisSpace.Local => Vector3.Transform(unit, bone.ModelRotation),
            _ => BodyToSeen(bone, unit)
        };
    }
    internal Vector3 Constrain(LiveBone bone, Vector3 motion, ModeSettings options, Quaternion root)
    {
        for (var i = 0; i < 3; i++)
            if ((options.LockedAxes & (1 << i)) != 0)
            {
                var axis = Axis(bone, i, options.Space, root);
                motion -= axis * Vector3.Dot(motion, axis);
            }
        return motion;
    }
    internal void ScaleAxis(LiveBone bone, Vector3 power, ModeSettings options, Quaternion root)
    {
        for (var i = 0; i < 3; i++) if ((options.LockedAxes & (1 << i)) != 0) power[i] = 0;
        if (options.Space == AxisSpace.Body) { ScaleModel(bone, power); return; }
        var axes = options.Space == AxisSpace.World ? root * bone.ModelRotation : Quaternion.Identity;
        var factor = SculptMath.LocalSize(axes, power);
        var (m, t, s) = Get(bone.Name);
        SetMirrored(bone, m, t, s * factor);
    }
    internal void SetMirrored(LiveBone bone, Vector3 move, Vector3 turn, Vector3 size)
    {
        if (!CanChange(bone.Name)) return;
        var before = Get(bone.Name);
        Set(bone.Name, move, turn, size);
        var value = Get(bone.Name);
        if (value == before || !Mirrors(bone.Name) || SculptBones.MirrorOf(bone.Name) is not { } twin ||
            !CanChange(twin) || !Live.TryGetValue(twin, out var other)) return;
        // Mirror only this edit. A pre-existing asymmetric turn or offset on
        // the other side must survive e.g. a one-axis scale adjustment.
        var old = Get(twin);
        var mirroredMove = SculptMath.TwinMove(value.Move - before.Move, Quaternion.Identity, Stand(bone), Stand(other));
        var targetTurn = old.Turn;
        if (value.Turn != before.Turn)
        {
            var dq = Quaternion.Inverse(ToQuaternion(before.Turn)) * ToQuaternion(value.Turn);
            var mirroredTurn = SculptMath.MirrorTurn(dq, Stand(bone), Stand(other));
            targetTurn = ToEuler(ToQuaternion(old.Turn) * mirroredTurn);
        }
        Set(twin, old.Move + mirroredMove, targetTurn, old.Size * (value.Size / before.Size));
    }
    internal void ApplyNumbers(LiveBone source, TransformValue after, IEnumerable<string> names, int locks, bool absolute)
    {
        if (!CanChange(source.Name) || !after.IsFinite) return;
        var before = TransformValue.Read(_hand[source.Name]);
        var weights = names.Prepend(source.Name).Distinct().ToDictionary(n => n, n => 1f);
        foreach (var (bone, _) in SmartSculptService.Unique(weights, Live, Mirrors))
        {
            var old = TransformValue.Read(_hand[bone.Name]);
            var move = absolute ? after.Move : old.Move + (after.Move - before.Move);
            var turn = absolute ? after.Turn : old.Turn + (after.Turn - before.Turn);
            var size = absolute ? after.Size : old.Size * (after.Size / before.Size);
            for (var i = 0; i < 3; i++)
                if ((locks & (1 << i)) != 0)
                {
                    move[i] = old.Move[i];
                    // Customize+ stores yaw, pitch, roll, i.e. Y, X, Z.
                    var angle = i == 0 ? 1 : i == 1 ? 0 : 2;
                    turn[angle] = old.Turn[angle];
                    size[i] = old.Size[i];
                }
            SetMirrored(bone, move, turn, size);
        }
    }
}
