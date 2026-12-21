using System.Numerics;

namespace Forma;

internal enum StudioPose { Current, A, T, Relaxed, Forward, Raised, Hips, Stride, Crouch, Seated }

/// <summary>Orient arms and legs on a copy of the posed skeleton. Keep each bone length,
/// its current scale and relative finger rotations, including child accessory joints.
/// Results are in studio model space only. Never publish them to the live editor.</summary>
internal static class StudioRig
{
    internal static IReadOnlyDictionary<string, LiveBone> Pose(IReadOnlyDictionary<string, LiveBone> live,
        StudioPose pose, out bool applied)
    {
        applied = true;
        if (pose == StudioPose.Current) return live;
        var copy = new Dictionary<string, LiveBone>(live, StringComparer.Ordinal);
        var descendants = live.Values.Where(x => x.Parent is not null).ToLookup(x => x.Parent!, x => x.Name, StringComparer.Ordinal);
        bool legs = pose is StudioPose.Stride or StudioPose.Crouch or StudioPose.Seated;
        if (!Arm("_l", "_r") || !Arm("_r", "_l") ||
            (legs && (!Leg("_l", 1) || !Leg("_r", -1))))
        {
            applied = false;
            return live;
        }
        return copy;

        bool Leg(string side, int step)
        {
            var hip = "j_asi_a" + side;
            var knee = "j_asi_b" + side;
            var ankle = "j_asi_c" + side;
            var foot = "j_asi_d" + side;
            if (!copy.TryGetValue(hip, out var from) || !copy.TryGetValue(ankle, out var heel)) return false;
            float outward = MathF.CopySign(1, from.Model.X);
            var thigh = pose switch
            {
                StudioPose.Seated => new Vector3(.085f * outward, -.14f, 1),
                StudioPose.Crouch => new Vector3(.36f * outward, -.8f, 1),
                _ => new Vector3(.08f * outward, -1, .52f * step + .14f)
            };
            var calf = pose switch
            {
                StudioPose.Seated => new Vector3(.02f * outward, -1, -.1f),
                StudioPose.Crouch => new Vector3(.04f * outward, -1, -.48f),
                _ => new Vector3(.04f * outward, -1, .48f * step - .22f)
            };
            // Restore the foot direction in model space after swinging the knee.
            // A missing toe chain must not invalidate an otherwise complete skeleton.
            Vector3 toe = copy.TryGetValue(foot, out var end) ? end.Model - heel.Model : default;
            return Align(hip, knee, thigh) && Align(knee, ankle, calf)
                && (toe.LengthSquared() < 1e-8f || Align(ankle, foot, toe));
        }

        bool Arm(string side, string opposite)
        {
            var upper = "j_ude_a" + side;
            var lower = "j_ude_b" + side;
            var wrist = copy.ContainsKey("n_hte" + side) ? "n_hte" + side : "j_te" + side;
            if (!copy.TryGetValue(upper, out var from) || !copy.TryGetValue("j_ude_a" + opposite, out var other))
                return false;
            var delta = from.Model.X - other.Model.X;
            if (!float.IsFinite(delta) || Math.Abs(delta) < .001f) return false;
            var outward = MathF.Sign(delta);
            var target = pose switch
            {
                StudioPose.Stride => new Vector3(.15f * outward, -1, side == "_l" ? -.48f : .45f),
                StudioPose.Seated => new Vector3(.32f * outward, -1, .28f),
                StudioPose.Crouch => new Vector3(.3f * outward, -.35f, 1),
                StudioPose.T => new Vector3(outward, 0, 0),
                StudioPose.Relaxed => new Vector3(outward * .24f, -1f, 0),
                StudioPose.Forward => new Vector3(outward * .11f, -.06f, 1),
                StudioPose.Raised => new Vector3(outward * .54f, 1, .1f),
                StudioPose.Hips => new Vector3(outward * .72f, -1, -.4f),
                _ => new Vector3(outward, -1.12f, .08f)
            };
            var forearm = pose switch
            {
                StudioPose.Seated => new Vector3(-.25f * outward, -.34f, 1),
                StudioPose.Stride => new Vector3(0, -1, side == "_l" ? -.12f : 1),
                StudioPose.Hips => new Vector3(-outward, -.54f, .9f),
                StudioPose.Relaxed => new Vector3(-outward * .05f, -1f, .33f),
                _ => target
            };
            return Align(upper, lower, target) && Align(lower, wrist, forearm);
        }

        bool Align(string start, string end, Vector3 target)
        {
            if (!copy.TryGetValue(start, out var parent) || !copy.TryGetValue(end, out var child)) return false;
            var diff = child.Model - parent.Model;
            if (!(diff.LengthSquared() > 1e-8f) || !float.IsFinite(diff.LengthSquared())) return false;
            var axis = Vector3.Normalize(diff);
            var direction = Vector3.Normalize(target);
            var dot = Math.Clamp(Vector3.Dot(axis, direction), -1f, 1f);
            var turn = dot < -.99999f
                ? Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(axis, Math.Abs(axis.Z) > .9f ? Vector3.UnitY : Vector3.UnitZ)), MathF.PI)
                : Quaternion.Normalize(new Quaternion(Vector3.Cross(axis, direction), 1 + dot));
            var moved = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<string>();
            pending.Push(start);
            while (pending.TryPop(out var name))
            {
                if (!moved.Add(name)) return false;
                var bone = copy[name];
                copy[name] = bone with
                {
                    Model = parent.Model + Vector3.Transform(bone.Model - parent.Model, turn),
                    ModelRotation = Quaternion.Normalize(turn * bone.ModelRotation),
                };
                foreach (var next in descendants[name]) pending.Push(next);
            }
            return moved.Contains(end);
        }
    }
}
