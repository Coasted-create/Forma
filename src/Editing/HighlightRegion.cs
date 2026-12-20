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
        // Never fold all unknown mod bones into one selection.
        var area = AnatomyGroups.GroupOf(pinned);
        return area != "other" && !AnatomyGroups.IsHeadRoot(pinned) && !AnatomyGroups.IsHeadRoot(candidate) &&
            AnatomyGroups.GroupOf(candidate) == area && Sculptor.SideOfName(pinned) == Sculptor.SideOfName(candidate);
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
