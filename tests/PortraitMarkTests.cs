using Forma;
using System.Numerics;

internal static class PortraitMarkTests
{
    internal static void Run(Action<string,bool> check)
    {
        const int pitch = 304 * 4;
        var pixels = new byte[pitch * 340];
        Array.Fill(pixels, (byte)198);
        PortraitMarks Detector() => new(300, 340, pitch, pixels);
        check("portrait: no marks on a uniform image", Detector().Detect().Length == 0);
        void Spot(int x, int y, int w, int h, byte value)
        {
            for (int j = -h; j <= h; j++)
            for (int i = -w; i <= w; i++)
            {
                if (i * i * h * h + j * j * w * w > w * w * h * h) continue;
                int at = (y + j) * pitch + (x + i) * 4;
                pixels[at] = pixels[at + 1] = pixels[at + 2] = value;
            }
        }
        foreach (var x in new[] { 95, 205 })
        {
            Spot(x, 135, 23, 9, 232);
            Spot(x, 135, 9, 9, 24);
        }
        Spot(140, 185, 7, 4, 82);
        Spot(160, 185, 7, 4, 82);
        Spot(150, 221, 32, 9, 112);
        var marks = Detector().Detect();
        check("portrait: automatic pupil alignment and six pairs on a padded image", marks.Length == 12 &&
            Vector2.Distance(marks[0], new(95,135)) < 12 && Vector2.Distance(marks[1], new(205,135)) < 12 &&
            marks[2].Y is > 178 and < 192 && marks[4].Y is > 210 and < 230);
        var seeded = Detector().Detect(new(95,135), new(205,135));
        check("portrait: manual pupil anchors kept and features in source bounds", seeded.Length == 12 &&
            seeded[0] == new Vector2(95,135) && seeded.All(p => p.X >= 0 && p.Y >= 0 && p.X < 300 && p.Y < 340));
        check("portrait: reject invalid pupil pair", Detector().Detect(new(float.NaN, 0), new(50,50)).Length == 0);
        var scaled = seeded.Select(p => p * 2 + new Vector2(100, 50)).ToArray();
        var match = ReferenceFit.Similarity(ReferenceFit.Face, seeded, scaled);
        check("portrait: normalized similarity ignores scale and translation", match.Count == 5 && Math.Abs(match.Score - 1) < .001f);
        scaled[2] = Vector2.Lerp(scaled[2], scaled[3], .5f);
        check("portrait: one span half as wide scores 90 percent over five features", Math.Abs(
            ReferenceFit.Similarity(ReferenceFit.Face, seeded, scaled).Score - .9f) < .001f);
        check("portrait: calibration alone has no score", ReferenceFit.Similarity(ReferenceFit.Body, seeded, scaled[..2]).Count == 0);
        bool cancelled = false;
        try { Detector().Detect(token: new CancellationToken(true)); }
        catch (OperationCanceledException) { cancelled = true; }
        check("portrait: cancellation stops detection", cancelled);
    }
}
