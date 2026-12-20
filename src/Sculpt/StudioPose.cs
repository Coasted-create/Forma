using System.Numerics;

namespace Forma;

internal enum StudioPose { Current, A, T, Relaxed, Forward, Raised, Hips }

/// <summary>Orient both arms on a copy of the posed skeleton. Keep each bone length,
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
        if (!Arm("_l", "_r") || !Arm("_r", "_l"))
        {
            applied = false;
            return live;
        }
        return copy;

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
                StudioPose.T => new Vector3(outward, 0, 0),
                StudioPose.Relaxed => new Vector3(outward * .24f, -1f, 0),
                StudioPose.Forward => new Vector3(outward * .11f, -.06f, 1),
                StudioPose.Raised => new Vector3(outward * .54f, 1, .1f),
                StudioPose.Hips => new Vector3(outward * .72f, -1, -.4f),
                _ => new Vector3(outward, -1.12f, .08f)
            };
            var forearm = pose switch
            {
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
