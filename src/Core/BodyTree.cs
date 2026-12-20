namespace Forma;

internal static class BodyTree
{
    // All partial skeletons are combined by the game bone name. Orphans and cycles remain reachable.
    internal static List<(LiveBone Bone, int Depth)> Order(IReadOnlyDictionary<string, LiveBone> bones, Func<LiveBone, bool> filter)
    {
        var result = new List<(LiveBone, int)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var children = bones.Values.OrderBy(x => x.Name, StringComparer.Ordinal).ToLookup(x =>
            x.Parent != null && bones.ContainsKey(x.Parent) ? x.Parent : "");
        void Visit(LiveBone bone, int depth)
        {
            if (!seen.Add(bone.Name)) return;
            if (filter(bone)) result.Add((bone, depth));
            if (depth >= 64) return;
            foreach (var child in children[bone.Name]) Visit(child, depth + 1);
        }
        foreach (var root in children[""]) Visit(root, 0);
        foreach (var orphan in bones.Values) Visit(orphan, 0);
        return result;
    }
}
