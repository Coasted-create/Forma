using System.Numerics;
using Newtonsoft.Json.Linq;

namespace Forma;

internal readonly record struct TransformValue(Vector3 Move, Vector3 Turn, Vector3 Size)
{
    internal static TransformValue Identity => new(Vector3.Zero, Vector3.Zero, Vector3.One);
    internal static TransformValue Read(JToken? value)
        => value is JObject o ? new(Vec(o["Translation"], 0), Vec(o["Rotation"], 0), Vec(o["Scaling"], 1)) : Identity;
    internal static Vector3 Vec(JToken? token, float fallback) => token is JObject v
        ? new((float?)v["X"] ?? fallback, (float?)v["Y"] ?? fallback, (float?)v["Z"] ?? fallback)
        : new(fallback);
    internal static JObject Json(Vector3 v) => new() { ["X"] = v.X, ["Y"] = v.Y, ["Z"] = v.Z };
    internal bool IsFinite => float.IsFinite(Move.LengthSquared() + Turn.LengthSquared() + Size.LengthSquared());
    internal void Write(JObject result, string name)
    {
        if (!IsFinite) throw new InvalidDataException("Invalid transform.");
        if (result[name] is not JObject bone)
            result[name] = bone = new JObject { ["ChildScaling"] = Json(Vector3.One), ["ChildScaleIndependent"] = false };
        bone["Translation"] = Json(Move);
        bone["Rotation"] = Json(Turn);
        bone["Scaling"] = Json(Size);
    }
    internal TransformValue RelativeTo(TransformValue ground)
    {
        var rotation = Turn == ground.Turn ? Vector3.Zero :
            SculptMath.ToEuler(Quaternion.Inverse(SculptMath.ToQuaternion(ground.Turn)) * SculptMath.ToQuaternion(Turn));
        return new(Move - ground.Move, rotation, Size / ground.Size);
    }
}

internal static class LayerComposer
{
    internal static TransformValue Combine(TransformValue ground, TransformValue change, float strength)
    {
        if (strength == 0) return ground;
        var turn = ground.Turn;
        if (change.Turn != Vector3.Zero)
        {
            var dq = Quaternion.Slerp(Quaternion.Identity, SculptMath.ToQuaternion(change.Turn), strength);
            turn = SculptMath.ToEuler(SculptMath.ToQuaternion(turn) * dq);
        }
        var scale = change.Size;
        if (strength != 1)
            scale = new(MathF.Pow(scale.X, strength), MathF.Pow(scale.Y, strength), MathF.Pow(scale.Z, strength));
        return new(ground.Move + strength * change.Move, turn, ground.Size * scale);
    }

    /// <summary>Compose sparse changes without normalizing or overwriting untouched Customize+ fields.</summary>
    internal static JObject Compose(JObject baseline, IEnumerable<EditLayer> layers, Func<EditLayer, JObject> evaluate,
        Func<string, bool> supported, bool natural, Action<string, TransformValue, int?>? beforeLimits = null, TailBlend? tail = null)
    {
        var result = (JObject)baseline.DeepClone();
        var changed = new HashSet<string>(StringComparer.Ordinal);
        var children = new HashSet<string>(StringComparer.Ordinal);
        foreach (var layer in layers)
        {
            if (!layer.Visible || layer.Strength <= 0 || !layer.HasEdits) continue;
            tail?.RememberAttachment(layer,baseline);
            foreach (var p in evaluate(layer).Properties())
            {
                var name = p.Name;
                if (!supported(name)) continue;
                var before = TransformValue.Read(result[name]);
                var delta = TransformValue.Read(p.Value);
                var value = Combine(before, delta, layer.Strength);
                if (!value.IsFinite) throw new InvalidDataException("Layer overflow.");
                value.Write(result, name);
                changed.Add(name);
                if (p.Value is JObject deltaBone && deltaBone["Options"] is JObject options)
                {
                    // Discrete child propagation flags are intentionally all-or-nothing.
                    if (layer.Strength >= .5f)
                        foreach (var option in options.Properties())
                        {
                            if (option.Name is "ChildScaling" or "ChildScaleIndependent") children.Add(name);
                            result[name]![option.Name] = option.Value.DeepClone();
                        }
                }
            }
        }
        foreach (var name in changed)
        {
            var original = TransformValue.Read(baseline[name]);
            var value = TransformValue.Read(result[name]);
            int? turnLimit = tail?.Limit(name);
            beforeLimits?.Invoke(name,value,turnLimit);
            if (natural) value = ConstraintService.Limit(name, original, value,turnLimit);
            else if (turnLimit != null)
                value = value with { Turn=ConstraintService.Limit(name,original,value,turnLimit).Turn };
            ConstraintService.Safe(original, value).Write(result, name);
            if (children.Contains(name))
            {
                var old = (bool?)baseline[name]?["ChildScaleIndependent"] == true
                    ? TransformValue.Vec(baseline[name]?["ChildScaling"], 1) : Vector3.One;
                var proposed = TransformValue.Vec(result[name]?["ChildScaling"], 1);
                var start = TransformValue.Identity with { Size = old };
                var next = TransformValue.Identity with { Size = proposed };
                if (natural) next = ConstraintService.Limit(name, start, next);
                result[name]!["ChildScaling"] = TransformValue.Json(ConstraintService.Safe(start, next).Size);
            }
        }
        tail?.Finish(result,baseline,natural);
        return result;
    }

    internal static EditLayer Difference(string name, JObject from, JObject to, bool includeMissing = false)
    {
        var layer = new EditLayer { Name = name };
        var names = to.Properties().Select(p => p.Name);
        if (includeMissing) names = names.Union(from.Properties().Select(p => p.Name));
        foreach (var key in names)
        {
            var a = TransformValue.Read(from[key]);
            var b = TransformValue.Read(to[key]);
            if (a.Size.X <= 0 || a.Size.Y <= 0 || a.Size.Z <= 0) continue;
            var options = new JObject();
            foreach (var option in ShapeCodec.Options)
                if (to[key]?[option] is { } val && !JToken.DeepEquals(from[key]?[option], val))
                    options[option] = val.DeepClone();
            if (a == b && options.Count == 0) continue;
            var relative = b.RelativeTo(a);
            relative.Write(layer.Hand, key);
            if (options.Count != 0) layer.Hand[key]!["Options"] = options;
        }
        return layer;
    }
}
