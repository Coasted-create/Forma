namespace Forma;

/// <summary>Visual membership is independent of the edit, its symmetry and Smart Sculpting.</summary>
internal readonly record struct HighlightRegion(string Kind, int Side, string? Bone = null)
{
    internal bool IsAnatomical => Kind is not (null or "bone");

    internal static bool IsolatedMatch(string? pinned, string candidate)
    {
        if (pinned == null || pinned == candidate) return true;
        var target = For(pinned);
        if (target.IsAnatomical) return For(candidate) == target;
        // A whole arm is too broad for a wrist, and neighboring fingers often touch.
        // Unknown mod bones, spine joints and roots keep their individual identities.
        return Detail(pinned) is { } part && part == Detail(candidate) &&
            Sculptor.SideOfName(pinned) == Sculptor.SideOfName(candidate);
    }

    private static string? Detail(string name)
    {
        if (!name.EndsWith("_l", StringComparison.Ordinal) && !name.EndsWith("_r", StringComparison.Ordinal))
            return AnatomyGroups.GroupOf(name) == "tail" ? "tail" : null;
        var stem = name[..^2];
        var segment = stem switch
        {
            "j_sako" or "n_hkata" => "shoulder",
            "j_ude_a" or "iv_nitoukin" => "upperArm",
            "n_hte" or "j_te" => "hand",
            "j_mune" or "iv_c_mune" => "chest",
            "j_asi_a" or "ya_daitai_phys" or "iv_daitai_phys" => "thigh",
            "ya_shiri_phys" or "iv_shiri" => "seat",
            _ => null
        };
        if (segment != null || stem.Length < 6 || stem[^2] != '_' || stem[^1] is not ('a' or 'b' or 'c')) return segment;
        var toe = stem.Length > 9 && stem.StartsWith("iv_asi_", StringComparison.Ordinal);
        var key = toe ? stem[7..^2] : stem.StartsWith("iv_", StringComparison.Ordinal) ? stem[3..^2]
            : stem.StartsWith("j_", StringComparison.Ordinal) ? stem[2..^2] : "";
        return key is "oya" or "hito" or "naka" or "kusu" or "ko" ? (toe ? "toe." : "finger.") + key : null;
    }

    internal static HighlightRegion For(string name)
    {
        int side = name.EndsWith("_l", StringComparison.Ordinal) ? 1 :
            name.EndsWith("_r", StringComparison.Ordinal) ? -1 : 0;
        return AnatomyGroups.GroupOf(name) switch
        {
            "nose" => new("nose", 0),
            "lips" when name.StartsWith("j_f_u", StringComparison.Ordinal) => new("upperLip", 0),
            "lips" when name.StartsWith("j_f_d", StringComparison.Ordinal) => new("lowerLip", 0),
            "lips" => new("lipCorner", side),
            "eyes" when name.StartsWith("j_f_mabup_", StringComparison.Ordinal) ||
                name.StartsWith("j_f_umab_", StringComparison.Ordinal) => new("upperLid", side),
            "eyes" when name.StartsWith("j_f_mabdn_", StringComparison.Ordinal) ||
                name.StartsWith("j_f_dmab_", StringComparison.Ordinal) => new("lowerLid", side),
            "eyes" when name.StartsWith("j_f_eyepuru_", StringComparison.Ordinal) => new("iris", side),
            "eyes" => new("eyes", side),
            "brows" => new("brows", side),
            "cheeks" => new("cheeks", side),
            "jaw" => new("jaw", side),
            "ears" => new("ears", side),
            _ => new("bone", side, name)
        };
    }

    // A nose bridge shares much of its weight with the head. Lips and lids
    // need a stronger threshold to separate their edges from the cheek.
    internal float Strength(float weight)
    {
        var (start, end) = Kind switch
        {
            "nose" => (.15f, .43f),
            "upperLip" or "lowerLip" => (.36f, .77f),
            "upperLid" or "lowerLid" => (.32f, .72f),
            "brows" => (.37f, .74f),
            "jaw" => (.26f, .65f),
            _ => (.16f, .60f)
        };
        var t = Math.Clamp((weight - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
