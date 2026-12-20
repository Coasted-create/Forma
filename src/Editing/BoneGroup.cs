namespace Forma;

internal sealed record BoneGroup(string Name, string[] Bones)
{
    internal const int Limit = 32, MaxMembers = 128;

    internal static string Title(string? name)
        => new string((name ?? "").Where(ch => !char.IsControl(ch) && ch != '#').Take(48).ToArray()).Trim();

    internal static List<BoneGroup> Normalize(IEnumerable<BoneGroup>? groups) => (groups ?? [])
        .Where(g => g?.Bones != null)
        .Select(g => new BoneGroup(Title(g.Name), g.Bones.Where(n => ShapeCodec.IsBone(n) && n != "n_root")
            .Distinct(StringComparer.Ordinal).Take(MaxMembers).ToArray()))
        .Where(g => g.Name.Length != 0 && g.Bones.Length > 0)
        .DistinctBy(g => g.Name, StringComparer.OrdinalIgnoreCase).Take(Limit).ToList();

    internal HashSet<string> Available(IReadOnlyDictionary<string, LiveBone> rig, ModeSettings settings)
        => Bones.Where(n => n != "n_root" && rig.ContainsKey(n) && !settings.Hidden.Contains(n)).ToHashSet(StringComparer.Ordinal);
}
