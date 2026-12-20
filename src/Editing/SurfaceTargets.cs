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
            foreach (var hit in hits)
            {
                if (hit.Distance - first.Distance > span * 1.5f) break;
                if (!IsHeadLayer(hit)) { obstruction = hit.Distance; break; }
                float best = -1;
                foreach (var w in hit.Weights)
                {
                    if (w.Weight < MinWeight || !AnatomyGroups.IsFeature(w.Name)) continue;
                    weighted = true;
                    if (!filter.Allows(w.Name) || !pose.ContainsKey(w.Name)) continue;
                    // At seams, use the actual posed landmark to distinguish near-equal
                    // weights (the two sides of the lower lip, or a lip and the jaw).
                    float score = w.Weight;
                    if (skin.TryGetValue(w.Name, out var spot))
                        score += .18f * MathF.Max(0, 1 - Vector3.Distance(spot, hit.Position) / (.2f * span));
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

    private static readonly (string Left, string Right)[] EyePairs =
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
            float cost = d + .025f * (depth - surface.Distance) * (depth - surface.Distance);
            if (cost < score) { score = cost; best = bone.Name; }
        }
        return best;
    }
}
