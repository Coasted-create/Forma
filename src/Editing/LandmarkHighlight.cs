using System.Numerics;

namespace Forma;

/// <summary>Conservative substitute for rigid faces without useful skin weights.</summary>
internal static class LandmarkHighlight
{
    // On some rigs the unweighted tip leaves a gap between the two weighted
    // wings. Only bridge that gap with a complete, plausible landmark triangle.
    internal static bool AddNoseTip(RegionMask mask, IReadOnlyDictionary<string, Vector3> skin,
        Func<Vector3, Vector2?> project, SurfaceFilter filter)
    {
        const string bridge = "j_f_uhana", left = "j_f_hana_l", right = "j_f_hana_r";
        if (!filter.Allows(bridge) || !filter.Allows(left) || !filter.Allows(right) ||
            !skin.TryGetValue(bridge, out var b) || !skin.TryGetValue(left, out var l) || !skin.TryGetValue(right, out var r))
            return false;
        float eye = .06f;
        foreach (var (eyeLeft, eyeRight) in SurfaceTargets.EyePairs)
            if (skin.TryGetValue(eyeLeft, out var p) && skin.TryGetValue(eyeRight, out var q) && Vector3.Distance(p, q) is > .015f and < .24f)
            {
                eye = Vector3.Distance(p, q);
                break;
            }
        float width = Vector3.Distance(l, r), height = Vector3.Distance((l + r) * .5f, b);
        if (!(width > .08f * eye && width < .85f * eye && height > .1f * eye && height < eye) ||
            project(l) is not { } l2 || project(r) is not { } r2 || project(b) is not { } b2) return false;
        var mid = (l2 + r2) * .5f;
        float across = Vector2.Distance(l2, r2), down = Vector2.Distance(mid, b2);
        if (!float.IsFinite(across + down) || across < 4 || down < 3 || down / across is < .2f or > 4f ||
            Math.Abs(Vector2.Dot(l2 - r2, mid - b2)) > .65f * across * down) return false;
        float projectedEye = eye * Math.Min(across / width, down / height);
        float radius = Math.Min(projectedEye * .12f, across * .49f);
        if (radius < 1.5f) return false;
        int start = mask.Count;
        var axis = (mid - b2) / down;
        var depth = mask.WingDepth(mid, axis, (l2 - r2) / across, across);
        var extension = Math.Clamp(depth - radius * .2f, 0, Math.Min(radius * 1.3f, down * .7f));
        Ribbon(mask, [b2, mid + axis * extension], radius / (down + extension), nose: true);
        return mask.Count > start;
    }

    internal static bool Add(RegionMask mask, HighlightRegion region, IReadOnlyDictionary<string, LiveBone> pose,
        IReadOnlyDictionary<string, Vector3> skin, Func<Vector3, Vector2?> project, SurfaceFilter filter)
    {
        if (!region.IsAnatomical) return false;
        // Never join an eyelid's skin to the pivot inside the eye. Use pivots
        // only if there are no measured skin landmarks for this feature.
        Span<Vector2> points = stackalloc Vector2[24];
        int count = 0;
        bool measured = false;
        Vector2? bridge = null, tip = null;
        foreach (var (name, bone) in pose)
        {
            if (HighlightRegion.For(name) != region || !filter.Allows(name)) continue;
            bool anchored = skin.TryGetValue(name, out var model);
            if (!anchored && measured) continue;
            if (anchored && !measured)
            {
                measured = true;
                count = 0;
                bridge = tip = null;
            }
            if (!anchored) model = bone.Model;
            if (!float.IsFinite(model.LengthSquared()) || project(model) is not { } at ||
                !float.IsFinite(at.LengthSquared())) continue;
            if (name is "j_f_memoto" or "j_f_uhana")
            {
                if (bridge == null || name == "j_f_uhana") bridge = at;
                continue;
            }
            if (count == points.Length) return false;
            points[count++] = at;
            if (name == "j_f_hana") tip = at;
        }
        if (count == 0) return false;
        int start = mask.Count;
        // Nose controls form two intersecting paths: bridge to tip, and
        // across the nostrils. Don't turn the three branches into a zigzag.
        if (region.Kind == "nose" && bridge is { } top)
        {
            var bottom = tip ?? (points[0] + points[count - 1]) * .5f;
            Ribbon(mask, [top, bottom], count > 1 ? .39f : .29f, nose: true);
            if (count > 1) Ribbon(mask, points[..count], .26f);
        }
        else
        {
            float width = region.Kind switch
            {
                "upperLid" or "lowerLid" or "upperLip" or "lowerLip" => .12f,
                "brows" => .16f,
                "cheeks" or "jaw" => .4f,
                _ => .24f
            };
            Ribbon(mask, points[..count], width);
        }
        return mask.Count > start;
    }

    private static void Ribbon(RegionMask mask, Span<Vector2> points, float width, bool nose = false)
    {
        // Order along the longest projected chord so the ribbon follows head
        // roll and the near side of a profile without assuming screen axes.
        var first = points[0];
        var last = first;
        float length = 0;
        for (int i = 0; i < points.Length; i++)
        for (int j = i + 1; j < points.Length; j++)
        {
            var d = Vector2.Distance(points[i], points[j]);
            if (d <= length) continue;
            length = d;
            first = points[i];
            last = points[j];
        }
        if (length < 3 || !float.IsFinite(length)) return;
        var axis = (last - first) / length;
        var normal = new Vector2(-axis.Y, axis.X);
        float Along(Vector2 p) => Vector2.Dot(p - first, axis) / length;
        for (int i = 1; i < points.Length; i++)
        {
            var current = points[i];
            int j = i;
            while (j > 0 && Along(points[j - 1]) > Along(current))
            {
                points[j] = points[j - 1];
                j--;
            }
            points[j] = current;
        }
        // Multiple rows of upper-lip controls can lie at the same lateral
        // position. Average them into a single knot on the same lip.
        int knots = 0;
        for (int i = 0; i < points.Length;)
        {
            int j = i + 1;
            var sum = points[i];
            while (j < points.Length && Along(points[j]) - Along(points[i]) < .12f) sum += points[j++];
            points[knots++] = sum / (j - i);
            i = j;
        }
        if (knots < 2) return;
        float radius = Math.Max(1.5f, length * width);
        var prev = points[0] - axis * (radius * (nose ? .25f : .45f));
        Vector2 prevEdge = default;
        for (int i = 1; i < knots; i++)
        {
            var a = points[i - 1];
            var b = points[i];
            for (int step = i == 1 ? 0 : 1; step <= 6; step++)
            {
                float t = step / 6f;
                float smooth = t * t * (3 - 2 * t);
                var p = Vector2.Lerp(a, b, t) + normal * (Vector2.Dot(b - a, normal) * (smooth - t));
                float u = Math.Clamp(Along(p), 0, 1);
                float taper = nose ? u : 4 * u * (1 - u);
                Append(p, normal * (radius * (.35f + .65f * taper)));
            }
        }
        Append(points[knots - 1] + axis * (radius * (nose ? .3f : .45f)), default);

        // Interpolate from the centerline down to zero at both edges. Each
        // sample is combined once by RegionMask, even where the paths meet.
        void Append(Vector2 center, Vector2 edge)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var outer = prev + side * prevEdge;
                if (prevEdge != default) mask.Add(prev, center, outer, new(1, edge == default ? 0 : 1, 0));
                if (edge != default) mask.Add(outer, center, center + side * edge, new(0, 1, 0));
            }
            prev = center;
            prevEdge = edge;
        }
    }
}
