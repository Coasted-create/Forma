using System.Numerics;
using Newtonsoft.Json.Linq;

namespace Forma;

public sealed partial class Sculptor
{
    // A flat Customize+ template contains compensated bone sizes. Recover the
    // actual mesh size and segment spacing before blending or applying limits.
    // Only the connected tail can opt in. Never infer propagation from a name.
    private void RestoreTailDelta(EditLayer layer, JObject from, JObject to, bool overlay, bool includeMissing = false)
    {
        if (Tail is not { } chain || !chain.Joints.Any(j => layer.Hand.ContainsKey(j.Name))) return;
        bool Forwarded(JObject data) => chain.Joints.Any(j =>
            (bool?)data[j.Name]?["PropagateRotation"] == true ||
            (bool?)data[j.Name]?["PropagateScale"] == true && (bool?)data[j.Name]?["ChildScaleIndependent"] == true);
        if (!Forwarded(to) && !Forwarded(from)) return;
        if (overlay && TailProtected)
        {
            foreach (var joint in chain.Joints) layer.Hand.Remove(joint.Name);
            return;
        }
        // Preflight every ratio before modifying the layer. Non-uniform or
        // unsupported native setups retain the ordinary template import path.
        var spacing = new Dictionary<string,float>(StringComparer.Ordinal);
        float inherited = 1;
        for (int i=0; i<chain.Joints.Length-1; ++i)
        {
            var name = chain.Joints[i].Name;
            if (to[name] != null || includeMissing)
            {
                var old = Spacing(from[name]);
                var ratio = Spacing(to[name]) / old;
                if (!(ratio.X > 0) || !float.IsFinite(ratio.LengthSquared()) ||
                    Math.Abs(ratio.X-ratio.Y) > .00001f || Math.Abs(ratio.X-ratio.Z) > .00001f) return;
                inherited *= ratio.X;
            }
            if (inherited is not (>= .3124f and <= 3.201f)) return;
            if (Math.Abs(inherited-1) > .000001f) spacing.Add(name,inherited);
        }

        inherited = 1;
        for (int i=0; i<chain.Joints.Length; ++i)
        {
            var name = chain.Joints[i].Name;
            if (to[name] != null || includeMissing)
            {
                var delta = TransformValue.Read(layer.Hand[name]);
                delta = delta with { Size=delta.Size * inherited };
                bool participates = (bool?)to[name]?["PropagateRotation"] == true ||
                    (bool?)from[name]?["PropagateRotation"] == true || i == chain.Joints.Length-1;
                if (i == 0 && participates)
                {
                    var before = TransformValue.Read(from[name]);
                    var after = TransformValue.Read(to[name]);
                    var move = Vector3.Transform(after.Move,ToQuaternion(after.Turn)) -
                               Vector3.Transform(before.Move,ToQuaternion(before.Turn));
                    delta = delta with { Move=overlay && BasePinned(name) ? Vector3.Zero :
                        Vector3.Transform(move,Quaternion.Inverse(ToQuaternion(TransformValue.Read(_base[name]).Turn))) };
                }
                if (layer.Hand[name]?["Options"] is JObject flags)
                {
                    foreach (var key in new[] { "ChildScaling","ChildScaleIndependent","PropagateScale","PropagateRotation" })
                        flags.Remove(key);
                    if (flags.Count == 0) ((JObject)layer.Hand[name]!).Remove("Options");
                }
                if (delta == TransformValue.Identity && layer.Hand[name]?["Options"] == null)
                    layer.Hand.Remove(name);
                else
                {
                    delta.Write(layer.Hand,name);
                    if (participates || delta.Turn == Vector3.Zero) TrackTailJoint(layer,name,delta);
                }
            }
            inherited = spacing.GetValueOrDefault(name,1);
        }
        if (spacing.Count > 0) layer.TailSpacing = spacing;

        static Vector3 Spacing(JToken? bone) => (bool?)bone?["PropagateScale"] != true ? Vector3.One :
            (bool?)bone?["ChildScaleIndependent"] == true ? TransformValue.Vec(bone?["ChildScaling"],1) :
            TransformValue.Read(bone).Size;
    }
}
