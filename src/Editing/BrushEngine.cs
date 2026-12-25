using System.Numerics;

namespace Forma;

internal static class BrushEngine
{
    internal static float Falloff(float distance, float radius, float hardness, float smoothing = 0)
    {
        if (radius <= 0 || !float.IsFinite(distance) || distance >= radius) return 0;
        var u = Math.Clamp((distance / radius - hardness) / MathF.Max(.0001f, 1 - hardness), 0, 1);
        var cubic = u * u * (3 - 2 * u);
        var quintic = u * u * u * (10 + u * (-15 + 6 * u));
        return Math.Clamp(1 - cubic - Math.Clamp(smoothing, 0, 1) * (quintic - cubic), 0, 1);
    }

    // Only blend weights still under the brush. Never leave a trail over a gap,
    // a different feature or a newly hidden point. Masks remain exact.
    internal static void Stabilize(Dictionary<string, float> weights, IReadOnlyDictionary<string, float> previous,
        string? last, string current, ModeSettings settings, float dt)
    {
        if (last == null || settings.Smoothing <= 0 || !float.IsFinite(dt) || dt <= 0 || dt > .15f ||
            settings.Brush is BrushTool.Pull or BrushTool.Mask or BrushTool.Unmask ||
            !HighlightRegion.IsolatedMatch(last, current)) return;
        var retain = MathF.Exp(-dt / (.075f * settings.Smoothing));
        foreach (var name in weights.Keys)
            if (previous.TryGetValue(name, out var before)) weights[name] += (before - weights[name]) * retain;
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
            var weight = Falloff(Vector3.Distance(at, centre), settings.Radius, settings.Hardness, settings.Smoothing);
            if (weight > .001f) result[bone.Name] = weight;
        }
        // Large areas can be far from their pivots. Include the joints that hold this exact triangle.
        if (hit != null)
            foreach (var w in hit)
                if (!Skip(w.Name) && pose.ContainsKey(w.Name))
                    result[w.Name] = MathF.Max(result.GetValueOrDefault(w.Name), w.Weight);
        result[primary.Name] = 1;
        if (settings.Reach == BrushReach.Radius) return result;
        var region = HighlightRegion.For(primary.Name);
        var group = AnatomyGroups.GroupOf(primary.Name);
        var side = Sculptor.SideOfName(primary.Name);
        foreach (var name in result.Keys.ToArray())
        {
            if (name == primary.Name) continue;
            var otherSide = Sculptor.SideOfName(name);
            var other = HighlightRegion.For(name);
            var family = AnatomyGroups.GroupOf(name);
            if (side != EditSide.Both && otherSide != EditSide.Both && side != otherSide)
            {
                result.Remove(name);
                continue;
            }
            if (region.IsAnatomical)
            {
                // In contact poses, upper and lower lids can be closer than two points on one lid.
                if (region.Kind != other.Kind) result.Remove(name);
                continue;
            }
            if (settings.Reach == BrushReach.Feature)
            {
                if (!HighlightRegion.IsolatedMatch(primary.Name, name)) result.Remove(name);
                continue;
            }
            if (family == group && family != "other") continue;
            if (settings.Reach == BrushReach.Connected && !other.IsAnatomical &&
                (primary.Parent == name || pose[name].Parent == primary.Name ||
                 AnatomyGroups.Links.Any(chain => chain.Contains(name) && chain.Contains(primary.Name))))
                result[name] *= .55f;
            else result.Remove(name);
        }
        return result;
    }

    internal static void Stroke(Sculptor editor, ModeSettings settings, IReadOnlyDictionary<string, float> weights, Vector3 motion, float seconds,
        Vector3? centre = null, Vector3? normal = null, IReadOnlyDictionary<string, Vector3>? skin = null,
        Quaternion? root = null)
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
                case BrushTool.Pinch:
                case BrushTool.Spread:
                    if (centre is not { } target) continue;
                    var offset = target - (skin?.GetValueOrDefault(bone.Name, bone.Model) ?? bone.Model);
                    if (normal is { } n && n.LengthSquared() > .00001f)
                        offset -= n * (Vector3.Dot(offset, n) / n.LengthSquared());
                    var distance = offset.Length();
                    if (distance < .00001f || !float.IsFinite(distance)) continue;
                    var travel = Math.Min(distance, settings.Radius * .45f) * (1 - MathF.Exp(-speed * weight * 1.6f));
                    editor.SculptMove(bone, offset * (settings.Brush == BrushTool.Pinch ? travel : -travel) / distance, settings.ProtectJoints);
                    break;
                case BrushTool.Relax:
                    var local = editor.Get(bone.Name);
                    var keep = MathF.Exp(-speed * weight * 4);
                    editor.SetMirrored(bone, local.Move * keep, SculptMath.ToEuler(Quaternion.Slerp(Quaternion.Identity,
                        SculptMath.ToQuaternion(local.Turn), keep)), Vector3.Lerp(Vector3.One, local.Size, keep));
                    break;
                case BrushTool.Pull:
                    if (settings.BendTail && editor.Tail?.Contains(bone.Name) == true)
                        editor.BendTail(bone.Name, motion * settings.Strength * weight,settings,root ?? Quaternion.Identity);
                    else editor.SculptMove(bone, motion * settings.Strength * weight, settings.ProtectJoints);
                    break;
                case BrushTool.Inflate:
                case BrushTool.Shrink:
                    var sign = settings.Brush == BrushTool.Inflate ? 1 : -1;
                    if (settings.RadialTail && editor.Tail?.Contains(bone.Name) == true)
                        editor.ThickenTail(bone.Name,sign*weight*speed*.68f,settings.LockedAxes);
                    else editor.Scale(bone.Name, new Vector3(MathF.Exp(sign * weight * speed * .68f)));
                    break;
                case BrushTool.Smooth:
                    var value = previous![bone.Name];
                    var position = Vector3.Zero;
                    var logs = Vector3.Zero;
                    var rotation = Quaternion.Identity;
                    var total = 0f;
                    foreach (var (other, w) in points)
                    {
                        if (other.Name == bone.Name || !editor.CanChange(other.Name)) continue;
                        var d = skin != null && skin.TryGetValue(bone.Name, out var a) && skin.TryGetValue(other.Name, out var b)
                            ? Vector3.Distance(a, b) : Vector3.Distance(bone.Model, other.Model);
                        var influence = w * Falloff(d, settings.Radius, settings.Hardness, settings.Smoothing);
                        if (influence <= 0) continue;
                        var neighbor = previous[other.Name];
                        position += Vector3.Transform(neighbor.Move, other.ModelRotation) * influence;
                        logs += new Vector3(MathF.Log(neighbor.Size.X), MathF.Log(neighbor.Size.Y), MathF.Log(neighbor.Size.Z)) * influence;
                        var globalTurn = other.ModelRotation * SculptMath.ToQuaternion(neighbor.Turn) * Quaternion.Inverse(other.ModelRotation);
                        var localTurn = Quaternion.Inverse(bone.ModelRotation) * globalTurn * bone.ModelRotation;
                        rotation = Quaternion.Slerp(rotation, localTurn, influence / (total + influence));
                        total += influence;
                    }
                    // At isolated joints, ease the local change back toward neutral.
                    var amount = 1 - MathF.Exp(-speed * weight * 7);
                    var den = MathF.Max(.00001f, total);
                    var mean = new Vector3(MathF.Exp(logs.X / den), MathF.Exp(logs.Y / den), MathF.Exp(logs.Z / den));
                    editor.SetMirrored(bone, Vector3.Lerp(value.Move, SculptMath.ToLocal(bone.ModelRotation, position / den), amount),
                        SculptMath.ToEuler(Quaternion.Slerp(SculptMath.ToQuaternion(value.Turn), rotation, amount)), Vector3.Lerp(value.Size, mean, amount));
                    break;
            }
        }
    }
}
