namespace Forma;

internal sealed record RigHealth(int Additional, string[] Orphans, string[] Cycles, string[] Invalid, string[] MissingMirrors)
{
    internal static RigHealth Inspect(IReadOnlyDictionary<string, LiveBone> bones)
    {
        var orphans = new List<string>();
        var cycles = new HashSet<string>();
        var invalid = new List<string>();
        var missing = new List<string>();
        var done = new HashSet<string>();
        var chain = new HashSet<string>();
        var mods = 0;
        foreach (var (name, bone) in bones)
        {
            if (SculptBones.Info(name)?.Standard != true) mods++;
            if (bone.Parent is { Length: > 0 } parent && !bones.ContainsKey(parent)) orphans.Add(name);
            if (!float.IsFinite(bone.Model.LengthSquared() + bone.ModelScale.LengthSquared() + bone.World.LengthSquared()
                + bone.ModelRotation.LengthSquared()) || bone.ModelRotation.LengthSquared() < .5f) invalid.Add(name);
            if (SculptBones.MirrorOf(name) is { } twin && !bones.ContainsKey(twin)) missing.Add(name);
            if (done.Contains(name)) continue;
            chain.Clear();
            for (string? at = name; at != null && bones.TryGetValue(at, out var item) && !done.Contains(at); at = item.Parent)
                if (!chain.Add(at)) { cycles.Add(at); break; }
            done.UnionWith(chain);
        }
        return new(mods, orphans.Order().ToArray(), cycles.Order().ToArray(), invalid.Order().ToArray(), missing.Order().ToArray());
    }
}

public sealed partial class Sculptor
{
    internal RigHealth Health { get; private set; } = new(0, [], [], [], []);
    internal string[] BodyFamilies { get; set; } = [];
    internal string[] SkinFamilies { get; set; } = [];
}
