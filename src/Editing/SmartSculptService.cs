using System.Numerics;

namespace Forma;

internal static class SmartSculptService
{
    internal static Dictionary<string, float> Weights(LiveBone primary, IReadOnlyDictionary<string, LiveBone> pose,
        IReadOnlyList<Influence>? surface, float spread, bool smart, IEnumerable<string>? selected = null)
    {
        var result = new Dictionary<string, float>(StringComparer.Ordinal) { [primary.Name] = 1 };
        if (selected != null)
            foreach (var name in selected)
                if (pose.ContainsKey(name)) result[name] = 1;
        if (!smart || spread <= 0) return result;
        string region = AnatomyGroups.GroupOf(primary.Name);
        var side = Side(primary.Name);
        var feature = AnatomyGroups.IsFeature(primary.Name);
        void Add(string name, float weight)
        {
            if (weight < .015f || name == "n_root" || !pose.ContainsKey(name) || side != 0 && Side(name) == -side) return;
            // Shared head, jaw and cheek influences hold the skin in place. A nose
            // gesture should only spread to the other controls of the nose.
            if (feature && AnatomyGroups.GroupOf(name) != region) return;
            result[name] = MathF.Max(result.GetValueOrDefault(name), MathF.Min(weight, 1));
        }
        if (surface is { Count: > 0 })
        {
            var top = MathF.Max(.001f, surface.Max(x => x.Weight));
            foreach (var influence in surface)
            {
                if (influence.Name is "j_kao" or "j_f_face" or "j_kubi" && region is not ("torso" or "face")) continue;
                Add(influence.Name, spread * MathF.Sqrt(influence.Weight / top));
            }
        }
        foreach (var group in AnatomyGroups.Links)
            if (group.Contains(primary.Name))
                foreach (var name in group)
                {
                    var different = AnatomyGroups.GroupOf(name) != region;
                    Add(name, spread * (different ? .38f : .75f));
                }
        var range = region switch
        {
            "lips" or "eyes" or "brows" or "nose" => .018f,
            "cheeks" or "jaw" or "face" or "ears" => .043f,
            "torso" or "chest" or "legs" or "arms" => .20f,
            "hands" or "feet" or "tail" => .075f,
            _ => 0,
        };
        if (range > 0)
            foreach (var other in pose.Values)
            {
                if (AnatomyGroups.GroupOf(other.Name) != region) continue;
                var d = Vector3.Distance(primary.Model, other.Model);
                if (d >= range || d < .00025f && other.Name != primary.Name) continue;
                Add(other.Name, .7f * spread * BrushEngine.Falloff(d, range, .1f));
            }
        return result;
    }

    private static int Side(string name) => name.EndsWith("_l", StringComparison.Ordinal) ? 1 :
        name.EndsWith("_r", StringComparison.Ordinal) ? -1 : 0;

    // With symmetry on a pair is applied once, using the stronger contributor as its source.
    internal static IEnumerable<(LiveBone Bone, float Weight)> Unique(IReadOnlyDictionary<string, float> weights,
        IReadOnlyDictionary<string, LiveBone> pose, Func<string, bool> mirrors)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, w) in weights.OrderByDescending(x => x.Value))
        {
            if (w <= 0 || !pose.TryGetValue(name, out var bone) || !seen.Add(name)) continue;
            if (mirrors(name) && SculptBones.MirrorOf(name) is { } twin) seen.Add(twin);
            yield return (bone, w);
        }
    }
}
