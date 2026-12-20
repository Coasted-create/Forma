using System.Numerics;

namespace Forma;

internal static class BrushEngine
{
    internal static float Falloff(float distance, float radius, float hardness)
    {
        if (radius <= 0 || !float.IsFinite(distance) || distance >= radius) return 0;
        var u = Math.Clamp((distance / radius - hardness) / MathF.Max(.0001f, 1 - hardness), 0, 1);
        return 1 - u * u * (3 - 2 * u);
    }
    internal static Dictionary<string, float> Weights(LiveBone primary, Vector3 centre, IReadOnlyDictionary<string, LiveBone> pose,
        IReadOnlyDictionary<string, Vector3> spots, ModeSettings settings, IReadOnlyList<Influence>? hit)
    {
        var result = new Dictionary<string, float>(StringComparer.Ordinal);
        var feature = AnatomyGroups.IsFeature(primary.Name);
        bool Skip(string name) => name == "n_root" || AnatomyGroups.IsHeadRoot(name) || feature && name is "j_kubi" or "j_sebo_c";
        foreach (var bone in pose.Values)
        {
            if (Skip(bone.Name)) continue;
            var at = spots.GetValueOrDefault(bone.Name, bone.Model);
            var weight = Falloff(Vector3.Distance(at, centre), settings.Radius, settings.Hardness);
            if (weight > .001f) result[bone.Name] = weight;
        }
        // Large areas can be far from their pivots. Include the joints that hold this exact triangle.
        if (hit != null)
            foreach (var w in hit)
                if (!Skip(w.Name) && pose.ContainsKey(w.Name))
                    result[w.Name] = MathF.Max(result.GetValueOrDefault(w.Name), w.Weight);
        result[primary.Name] = 1;
        return result;
    }

    internal static void Stroke(Sculptor editor, ModeSettings settings, IReadOnlyDictionary<string, float> weights, Vector3 motion, float seconds)
    {
        var points = SmartSculptService.Unique(weights, editor.Live, editor.Mirrors).ToList();
        if (settings.Brush is BrushTool.Mask or BrushTool.Unmask)
        {
            if (!editor.Editable) return;
            foreach (var (bone, weight) in points)
                if (weight >= .08f) editor.SetLocked(bone.Name, settings.Brush == BrushTool.Mask);
            return;
        }
        var speed = Math.Clamp(seconds, 0, .05f) * settings.Strength;
        var previous = settings.Brush == BrushTool.Smooth
            ? points.ToDictionary(x => x.Bone.Name, x => editor.Get(x.Bone.Name)) : null;
        foreach (var (bone, weight) in points)
        {
            if (!editor.CanChange(bone.Name)) continue;
            switch (settings.Brush)
            {
                case BrushTool.Pull:
                    editor.MoveModel(bone, motion * settings.Strength * weight);
                    break;
                case BrushTool.Inflate:
                case BrushTool.Shrink:
                    var sign = settings.Brush == BrushTool.Inflate ? 1 : -1;
                    editor.Scale(bone.Name, new Vector3(MathF.Exp(sign * weight * speed * .68f)));
                    break;
                case BrushTool.Smooth:
                    var value = previous![bone.Name];
                    var position = Vector3.Zero;
                    var logs = Vector3.Zero;
                    var rotation = Vector3.Zero;
                    var total = 0f;
                    foreach (var (other, w) in points)
                    {
                        if (other.Name == bone.Name || !editor.CanChange(other.Name)) continue;
                        var d = Vector3.Distance(bone.Model, other.Model);
                        var influence = w * Falloff(d, settings.Radius, settings.Hardness);
                        if (influence <= 0) continue;
                        var neighbor = previous[other.Name];
                        position += Vector3.Transform(neighbor.Move, other.ModelRotation) * influence;
                        logs += new Vector3(MathF.Log(neighbor.Size.X), MathF.Log(neighbor.Size.Y), MathF.Log(neighbor.Size.Z)) * influence;
                        rotation += neighbor.Turn * influence;
                        total += influence;
                    }
                    // At isolated joints, ease the local change back toward neutral.
                    var amount = 1 - MathF.Exp(-speed * weight * 7);
                    var den = MathF.Max(.00001f, total);
                    var mean = new Vector3(MathF.Exp(logs.X / den), MathF.Exp(logs.Y / den), MathF.Exp(logs.Z / den));
                    editor.SetMirrored(bone, Vector3.Lerp(value.Move, SculptMath.ToLocal(bone.ModelRotation, position / den), amount),
                        Vector3.Lerp(value.Turn, rotation / den, amount), Vector3.Lerp(value.Size, mean, amount));
                    break;
            }
        }
    }
}
