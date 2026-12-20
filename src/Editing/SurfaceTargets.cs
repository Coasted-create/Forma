using System.Numerics;

namespace Forma;

internal readonly record struct SurfaceTarget(string Name, SurfaceHit? Hit);

internal readonly struct SurfaceFilter(ModeSettings settings)
{
    // The original default set controls dot density. Unless the map has been narrowed,
    // keep the full surface (including fingers and additional mod joints) available.
    private readonly bool _restricted = !settings.Groups.SetEquals(ModeSettings.DefaultGroups);

    internal bool Allows(string name)
    {
        if (name == "n_root" || settings.Hidden.Contains(name)) return false;
        if (settings.FocusGroup != null) return settings.FocusGroup.Contains(name);
        if (!_restricted) return true;
        // The whole-face map enables all the facial details together. Restrict
        // moving the face root itself to an explicit root or whole-body selection.
        if (name == "j_f_face" && settings.Groups.Count > 1 && !settings.Groups.Contains("torso")) return false;
        return settings.Groups.Contains(AnatomyGroups.GroupOf(name));
    }
}

/// <summary>Separate the nearest physical intersection from the control the user can edit there.</summary>
internal static class SurfaceTargets
{
    internal const float MinWeight = .03f;
    private const float DepthPenalty = .025f;

    internal static List<SurfaceTarget> Rank(IReadOnlyList<SurfaceHit> hits, SurfaceRay ray, Vector3 forward,
        IReadOnlyDictionary<string, LiveBone> pose, IReadOnlyDictionary<string, Vector3> skin, ModeSettings settings)
    {
        if (hits.Count == 0) return [];
        var filter = new SurfaceFilter(settings);

        var choices = new List<SurfaceTarget>();
        var first = hits[0];
        var direction = Vector3.Normalize(ray.Direction);
        if (IsHeadLayer(first) && Vector3.Dot(direction, forward) <= .2f)
        {
            float span = EyeSpacing(pose, skin);
            // Look past head-bound hair and accessories, but never through a hand
            // or torso. Stop at the first detailed surface even if it is filtered out.
            var contact = first;
            float obstruction = float.PositiveInfinity;
            bool weighted = false;
            for (var i = 0; i < hits.Count; i++)
            {
                var hit = hits[i];
                if (hit.Distance - first.Distance > span * 1.5f) break;
                if (!IsHeadLayer(hit)) { obstruction = hit.Distance; break; }
                if (i + 1 < hits.Count && IsFaceAttachment(hit, hits[i + 1], direction, span, skin))
                    hit = hits[i + 1];
                float best = -1;
                foreach (var w in hit.Weights)
                {
                    if (w.Weight < MinWeight || !AnatomyGroups.IsFeature(w.Name)) continue;
                    weighted = true;
                    if (!filter.Allows(w.Name) || !pose.ContainsKey(w.Name)) continue;
                    float score = w.Weight;
                    if (skin.TryGetValue(w.Name, out var spot))
                    {
                        // At an oblique angle the skin may lie a few mm in front of
                        // the control. Prefer alignment with the cursor, retaining
                        // a smaller depth penalty for occluded controls.
                        var offset = spot - hit.Position;
                        var depth = Vector3.Dot(offset, direction);
                        var distance = MathF.Sqrt((offset - depth * direction).LengthSquared() + DepthPenalty * depth * depth);
                        // Some lip pairs are almost coincident. Scale their bonus
                        // to their own spacing instead of the full face width.
                        var reach = .2f * span;
                        if (SculptBones.MirrorOf(w.Name) is { } twin && skin.TryGetValue(twin, out var other))
                            reach = Math.Clamp(Vector3.Distance(spot, other), .03f * span, reach);
                        score += .18f * MathF.Max(0, 1 - distance / reach);
                    }
                    if (score > best)
                    {
                        choices.Insert(0, new(w.Name, hit));
                        best = score;
                    }
                    else choices.Add(new(w.Name, hit));
                }
                if (weighted) break;
                // A rigid skin triangle defines the outer boundary even when
                // the joints inside the head (teeth, eyes) have stronger weights.
                if (hit.Part == "face" && AnatomyGroups.IsHeadRoot(hit.Primary))
                {
                    contact = hit;
                    if (i + 1 < hits.Count && !IsHeadLayer(hits[i + 1]))
                        obstruction = hits[i + 1].Distance;
                    break;
                }
            }
            if (!weighted && ClosestFeature(contact, ray.Origin, direction, span, obstruction, pose, skin, filter) is { } near)
                choices.Add(new(near, null));
        }

        // Preserve the usual depth order for body parts, and manual cycling for
        // overlaps. The winning detail keeps its own triangle for editing and tint.
        foreach (var hit in hits)
        {
            foreach (var w in hit.Weights)
            {
                if (w.Weight < MinWeight || !filter.Allows(w.Name) || !pose.ContainsKey(w.Name)) continue;
                bool seen = false;
                foreach (var choice in choices)
                    if (choice.Name == w.Name) { seen = true; break; }
                if (!seen) choices.Add(new(w.Name, hit));
            }
            if (choices.Count == 0) break;
        }
        return choices;
    }

    private static bool IsHeadLayer(SurfaceHit hit) => hit.Part == "hair" || AnatomyGroups.IsHeadRoot(hit.Primary)
        || AnatomyGroups.IsFeature(hit.Primary) || SculptBones.Info(hit.Primary)?.Family is "Hair" or "Hat"
        || hit.Part == "face" && hit.Primary == "n_root";

    // A modded face file can include a rigid attachment well in front of
    // the skin. Only look at its immediate neighbour. Require a clear gap,
    // a dominant facial weight and a matching posed landmark on the ray.
    private static bool IsFaceAttachment(SurfaceHit cover, SurfaceHit next, Vector3 direction, float span,
        IReadOnlyDictionary<string, Vector3> skin)
    {
        if (cover.Part != "face" || next.Part != "face" ||
            !AnatomyGroups.IsHeadRoot(cover.Primary) || cover.Weights[0].Weight < .99f ||
            next.Weights[0].Weight < .5f || !AnatomyGroups.IsFeature(next.Primary) ||
            !skin.TryGetValue(next.Primary, out var point)) return false;
        var gap = next.Distance - cover.Distance;
        if (gap < span * .5f || gap > span * 2) return false;
        var delta = point - next.Position;
        var depth = Vector3.Dot(delta, direction);
        // Within one mesh, preserve the normal rigid-skin fallback unless the
        // landmark is too far behind the cover for that fallback to reach it.
        if (cover.Mesh == next.Mesh && gap + depth <= 1.5f * span) return false;
        return MathF.Abs(depth) <= .65f * span && (delta - depth * direction).LengthSquared() <= .15f * .15f * span * span;
    }

    private static float EyeSpacing(IReadOnlyDictionary<string, LiveBone> pose, IReadOnlyDictionary<string, Vector3> skin)
    {
        foreach (var (left, right) in EyePairs)
        {
            if (!pose.TryGetValue(left, out var l) || !pose.TryGetValue(right, out var r)) continue;
            float width = Vector3.Distance(skin.GetValueOrDefault(left, l.Model), skin.GetValueOrDefault(right, r.Model));
            if (width is > .015f and < .24f) return width;
        }
        return .06f;
    }

    internal static readonly (string Left, string Right)[] EyePairs =
        [("j_f_eyepuru_l", "j_f_eyepuru_r"), ("j_f_eye_l", "j_f_eye_r"), ("j_f_mab_l", "j_f_mab_r")];

    // Rigid face meshes have no useful secondary weights. Measure from the real
    // animated skin controls to the cursor ray in model space, independent of zoom
    // and of any screen-space offset used to separate overlapping point handles.
    private static string? ClosestFeature(SurfaceHit surface, Vector3 origin, Vector3 direction, float span, float obstruction,
        IReadOnlyDictionary<string, LiveBone> pose, IReadOnlyDictionary<string, Vector3> skin, SurfaceFilter filter)
    {
        string? best = null;
        float score = float.PositiveInfinity;
        foreach (var bone in pose.Values)
        {
            float reach = AnatomyGroups.GroupOf(bone.Name) switch
            {
                "nose" => .235f,
                "eyes" or "brows" or "lips" => .19f,
                "cheeks" or "jaw" => .35f,
                _ => 0
            };
            if (reach == 0 || !filter.Allows(bone.Name)) continue;
            var point = skin.GetValueOrDefault(bone.Name, bone.Model);
            var delta = point - origin;
            float depth = Vector3.Dot(delta, direction);
            if (depth <= 0 || depth >= obstruction || MathF.Abs(depth - surface.Distance) > span * 1.5f) continue;
            float d = (delta - depth * direction).LengthSquared();
            if (!(d < reach * reach * span * span)) continue;
            // Keep the near side in a profile view when two landmarks project together.
            float cost = d + DepthPenalty * (depth - surface.Distance) * (depth - surface.Distance);
            if (cost < score) { score = cost; best = bone.Name; }
        }
        return best;
    }
}
