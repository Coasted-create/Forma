using System.Numerics;
using Forma;

internal static class SurfaceHighlightTests
{
    internal static bool Probe(SurfaceHighlight highlight, List<SurfacePatch> patches, SurfacePicker picker,
        SurfaceTarget target, Dictionary<string, (Vector3, Quaternion)> rest, Dictionary<string, LiveBone> pose,
        Dictionary<string, Vector3> skin)
    {
        const float pixels = 4500;
        var reach = SurfaceHighlight.Reach(target.Name);
        if (!highlight.Begin(Vector2.Zero, reach * pixels)) return false;
        if (target.Hit is { } hit)
        {
            var weights = SmartSculptService.Weights(pose[target.Name], pose, hit.Weights, .03f, true, skin: skin);
            if (picker.Highlight(hit, rest, pose, weights, reach, patches) is not { } center ||
                Vector3.Distance(center, hit.Position) > .00001f || patches.Count > 160) return false;
            Vector2 Screen(Vector3 v) => new((v.X - center.X) * pixels, (center.Y - v.Y) * pixels);
            foreach (var face in patches)
                highlight.Add(Screen(face.A), Screen(face.B), Screen(face.C), face.Weights);
        }
        const int n = SurfaceHighlight.Size;
        var alpha = highlight.Finish(0, false);
        if (alpha[n * n / 2] < .54f) return false;
        for (int i = 0; i < alpha.Length; i++)
        {
            if (!(alpha[i] >= 0 && alpha[i] <= 1)) return false;
            if ((i < n || i >= n * (n - 1) || i % n == 0 || i % n == n - 1) && alpha[i] != 0) return false;
            if (i >= n && Math.Abs(alpha[i] - alpha[i - n]) > .38f) return false;
            if (i > 0 && Math.Abs(alpha[i] - alpha[i - 1]) > .38f) return false;
        }
        return true;
    }

    internal static void Run(Action<string, bool> check)
    {
        var highlight = new SurfaceHighlight();
        const int n = SurfaceHighlight.Size;
        const int middle = n / 2;
        const int center = (n * n) / 2;
        // Same linearly varying skin weights on a quad with either diagonal,
        // and on a more finely tessellated version with duplicated surfaces.
        float[] Sample(int divisions, bool flipped, bool duplicate, float hardness = 0, bool brush = false)
        {
            var origin = new Vector2(117.5f, 238.25f);
            highlight.Begin(origin, 80);
            for (int y = 0; y < divisions; y++)
            for (int x = 0; x < divisions; x++)
            {
                var size = 160f / divisions;
                var a = origin + new Vector2(x, y) * size - new Vector2(80);
                var b = a + new Vector2(size, 0);
                var c = a + new Vector2(size);
                var d = a + new Vector2(0, size);
                var left = .2f + .8f * x / divisions;
                var right = .2f + .8f * (x + 1) / divisions;
                if (flipped)
                {
                    highlight.Add(a, b, d, new(left, right, left));
                    highlight.Add(b, c, d, new(right, right, left));
                }
                else
                {
                    highlight.Add(a, b, c, new(left, right, right));
                    highlight.Add(a, c, d, new(left, right, left));
                    if (duplicate) highlight.Add(c, b, a, new(right, right, left));
                }
            }
            return highlight.Finish(hardness, brush).ToArray();
        }
        static bool Equal(float[] a, float[] b) => a.Zip(b).All(pair => Math.Abs(pair.First - pair.Second) < 1e-5f);
        var mask = Sample(1, false, false);
        check("highlight: diagonal, density, winding and overlap leave the same continuous gradient",
            Equal(mask, Sample(1, true, false)) && Equal(mask, Sample(8, false, true)));
        check("highlight: brighter on the strongly weighted side and transparent around the entire perimeter",
            mask[center + 6] > mask[center - 6] * 1.3f && mask.All(a => a is >= 0 and <= 1) &&
            Enumerable.Range(0, n).All(i => mask[i] == 0 && mask[n * n - 1 - i] == 0 && mask[i * n] == 0 && mask[i * n + n - 1] == 0));
        check("highlight: hardness affects the interior but even a hard brush fades to zero",
            Sample(2, false, false, 1, true)[center + 9] > Sample(2, false, false, 0, true)[center + 9] &&
            Sample(2, false, false, 1, true)[center + middle] == 0);
        highlight.Begin(Vector2.Zero, 96);
        highlight.Add(new(-95, -93), new(95, 10), new(17, 95), Vector3.One);
        var card = highlight.Finish(.2f, false).ToArray();
        highlight.Begin(Vector2.Zero, 96);
        highlight.Add(new(float.NaN, 0), Vector2.One, Vector2.Zero, Vector3.One);
        highlight.Add(Vector2.Zero, Vector2.Zero, Vector2.Zero, Vector3.One);
        check("highlight: rigid card, partial load and invalid geometry give a soft local fallback",
            Equal(card, highlight.Finish(float.NaN, false).ToArray()) && card[center] == 1 &&
            Enumerable.Range(0, middle).All(i => card[center + i] == card[center - i * n] && card[center + i] >= card[center + i + 1]));
        check("highlight: invalid projection rejected", !highlight.Begin(new(float.NaN), 1) && !highlight.Begin(default, float.PositiveInfinity));
        highlight.Begin(Vector2.Zero, 96);
        highlight.Add(new(-80, -12), new(80, -12), new(80, 12), Vector3.One);
        highlight.Add(new(-80, -12), new(80, 12), new(-80, 12), Vector3.One);
        var thin = highlight.Finish(0, false);
        check("highlight: thin feature stays elongated with feathering outside its contour",
            thin[center + 7] > .4f && thin[center + 3 * n] is > 0 and < .55f && thin[center + 8 * n] == 0);
        var config = new Configuration { HighlightOpacity = float.NaN };
        config.Migrate();
        check("highlight: older settings use a visible default", config.HighlightOpacity == .36f);
        config.HighlightOpacity = 0;
        config.Migrate();
        check("highlight: turning it off survives migration", config.HighlightOpacity == 0);
    }
}
