using System.Numerics;

namespace Forma;

/// <summary>Local landmarks for a single frontal portrait. Search multiple eye distances using
/// box-filtered contrast, then use the pupil axis as a scale- and roll-independent frame.
/// Stop at unsupported spans. No guessed marks on flat areas and no automatic edits.</summary>
internal sealed class PortraitMarks
{
    private readonly int _width, _height, _stride;
    private readonly int[] _luma;
    private readonly int[] _lip;

    internal PortraitMarks(int width, int height, int pitch, ReadOnlySpan<byte> rgba)
    {
        if (width is < 32 or > 1024 || height is < 32 or > 1024 || pitch < width * 4 ||
            (long)pitch * (height - 1) + width * 4 > rgba.Length) throw new InvalidDataException();
        _width = width;
        _height = height;
        _stride = width + 1;
        _luma = new int[_stride * (height + 1)];
        _lip = new int[_luma.Length];
        for (int y = 0; y < height; y++)
        {
            int sum = 0, color = 0;
            for (int x = 0; x < width; x++)
            {
                int at = y * pitch + x * 4;
                int r = rgba[at], g = rgba[at + 1], b = rgba[at + 2];
                int index = (y + 1) * _stride + x + 1;
                sum += (r * 54 + g * 183 + b * 19) >> 8;
                color += (r + b - 2 * g) / 2;
                _luma[index] = sum + _luma[index - _stride];
                _lip[index] = color + _lip[index - _stride];
            }
        }
    }

    private float Mean(float x, float y, float halfWidth, float halfHeight, bool lip = false)
    {
        int l = Math.Clamp((int)(x - halfWidth), 0, _width - 1);
        int r = Math.Clamp((int)(x + halfWidth + 1), l + 1, _width);
        int t = Math.Clamp((int)(y - halfHeight), 0, _height - 1);
        int b = Math.Clamp((int)(y + halfHeight + 1), t + 1, _height);
        var map = lip ? _lip : _luma;
        return (map[b * _stride + r] - map[b * _stride + l] - map[t * _stride + r] + map[t * _stride + l]) /
            (float)((b - t) * (r - l));
    }

    private float Eye(float x, float y, float d)
    {
        var pupil = Mean(x, y, d * .072f, d * .06f);
        var below = Mean(x, y + d * .18f, d * .14f, d * .06f);
        var above = Mean(x, y - d * .17f, d * .1f, d * .055f);
        var wings = (Mean(x - d * .15f, y, d * .04f, d * .038f) +
                     Mean(x + d * .15f, y, d * .04f, d * .038f)) / 2;
        return .55f * (below - pupil) + .20f * (above - pupil) + .25f * (wings - pupil);
    }

    private (Vector2, Vector2)? Pupils(CancellationToken token)
    {
        float best = 0;
        Vector2 left = default, right = default;
        var limit = Math.Min(_width * .64f, _height * .85f);
        for (float d = Math.Max(18, Math.Min(_width, _height) * .14f); d <= limit; d *= 1.09f)
        {
            token.ThrowIfCancellationRequested();
            var step = Math.Max(1f, d * .055f);
            for (float y = Math.Max(.14f * _height, d * .14f); y < Math.Min(.70f * _height, _height - .64f * d); y += step)
            for (float x = Math.Max(_width * .18f, d * .64f); x < Math.Min(_width * .82f, _width - d * .64f); x += step)
            {
                var bridge = Mean(x, y, .085f * d, .08f * d);
                var cheek = Mean(x, y + .24f * d, .35f * d, .075f * d);
                var mouth = float.MaxValue;
                for (int j = 0; j < 6; j++)
                    mouth = Math.Min(mouth, Mean(x, y + (.61f + j * .075f) * d, .13f * d, .035f * d));
                if (cheek - mouth < 4) continue;
                for (int t = -2; t <= 2; t++)
                {
                    float tilt = t * d * .027f;
                    var a = Eye(x - d / 2, y - tilt, d);
                    if (a < 6) continue;
                    var b = Eye(x + d / 2, y + tilt, d);
                    if (b < 6) continue;
                    var pair = .7f * Math.Min(a, b) + .3f * Math.Max(a, b);
                    var score = (pair + .33f * Math.Min(85, cheek - mouth) + .15f * (bridge - cheek)) *
                        (1 - .95f * Math.Abs(x / _width - .5f) - .55f * Math.Abs(y / _height - .43f));
                    if (score <= best) continue;
                    best = score;
                    left = new(x - d / 2, y - tilt);
                    right = new(x + d / 2, y + tilt);
                }
            }
        }
        if (best < 12) return null;
        float distance = Vector2.Distance(left, right);
        Vector2 Refine(Vector2 center)
        {
            // Find the whole eye line, rather than snapping to a dark eyelash or the inner corner.
            var sum = Vector2.Zero;
            float weight = 0;
            var sign = center == left ? -1 : 1;
            var r = distance * .014f;
            for (int x = -14; x <= 23; x++)
            {
                var u = center.X + sign * x * .02f * distance;
                var skin = Mean(u, center.Y + distance * .195f, r * 2, r * 3);
                var high = Mean(u, center.Y - distance * .187f, r * 2, r * 3);
                float bestContrast = 0;
                var eyeY = center.Y;
                for (int y = -6; y <= 6; y++)
                {
                    var v = center.Y + y * distance * .02f;
                    var value = Mean(u, v, r, r);
                    var contrast = .62f * (skin - value) + .38f * (high - value) - .55f * y * y;
                    if (contrast > bestContrast) { bestContrast = contrast; eyeY = v; }
                }
                var w = Math.Clamp(bestContrast - 8, 0, 30) * (1 - .00095f * x * x);
                sum += new Vector2(u, eyeY) * w;
                weight += w;
            }
            if (weight < 65) return center;
            var line = sum / weight;
            // Put the mark inside the opening when a pronounced upper lash lies above it.
            var above = Mean(line.X, line.Y - distance * .095f, distance * .16f, r * 2);
            var lower = Mean(line.X, line.Y + distance * .095f, distance * .16f, r * 2);
            if (lower > above + 5) line.Y += .09f * distance;
            return line;
        }
        return (Refine(left), Refine(right));
    }

    internal Vector2[] Detect(Vector2? first = null, Vector2? second = null, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var pair = first.HasValue && second.HasValue ? (first.Value, second.Value) : Pupils(token);
        if (!pair.HasValue) return [];
        var (left, right) = pair.Value;
        if (left.X > right.X) (left, right) = (right, left);
        var axis = right - left;
        var d = axis.Length();
        bool Inside(Vector2 p) => p.X >= 0 && p.Y >= 0 && p.X < _width && p.Y < _height;
        if (!(d >= 14) || !Inside(left) || !Inside(right) || Math.Abs(axis.Y) > d * .28f) return [];
        Vector2 Point(float x, float y) => (left + right) / 2 + axis * x + new Vector2(-axis.Y, axis.X) * y;
        var marks = new List<Vector2> { left, right };
        bool Add(Vector2 l, Vector2 r)
        {
            if (!Inside(l) || !Inside(r) || Vector2.DistanceSquared(l, r) < 4) return false;
            marks.Add(l);
            marks.Add(r);
            return true;
        }
        float Read(float x, float y, float w = .018f, float h = .018f, bool lip = false)
        {
            var p = Point(x, y);
            return Mean(p.X, p.Y, d * w, d * h, lip);
        }
        float Dark(float x, float y, bool lips)
        {
            float above = y - (lips ? .145f : .092f), below = y + (lips ? .14f : .079f);
            var delta = (Read(x, above, .04f) + Read(x, below, .04f)) / 2 - Read(x, y);
            if (lips) delta += .85f * (Read(x, y, .025f, .035f, true) - Read(x, above, .025f, .035f, true));
            return delta;
        }
        float Peak(float from, float to, Func<float, float> value, out float strength)
        {
            var result = from;
            strength = float.MinValue;
            for (var v = from; v <= to; v += .008f)
            {
                var score = value(v);
                if (score > strength) { strength = score; result = v; }
            }
            return result;
        }

        // A nostril is darker than the skin directly above and below it on both sides.
        var noseY = Peak(.285f, .67f, y =>
        {
            float l = Dark(-.092f, y, false), r = Dark(.092f, y, false);
            return .6f * Math.Min(l, r) + .4f * Math.Max(l, r) - 48 * Math.Abs(y - .45f);
        }, out var nose);
        if (nose < 3) return marks.ToArray();
        Vector2 Wing(int sign)
        {
            var x = Peak(.11f, .305f, u =>
                Read(sign * (u + .025f), noseY) - Read(sign * (u - .028f), noseY) +
                .3f * Dark(sign * u, noseY, false) - 38 * Math.Abs(.18f - u), out _);
            return Point(sign * x, noseY);
        }
        if (!Add(Wing(-1), Wing(1))) return marks.ToArray();

        var mouthY = Peak(Math.Max(noseY + .15f, .58f), Math.Min(noseY + .52f, 1.02f),
            y => (Dark(0, y, true) + Dark(-.115f, y, true) + Dark(.115f, y, true)) / 3 - 25 * Math.Abs(y - .78f), out var mouth);
        if (mouth < 5) return marks.ToArray();
        Vector2 Corner(int sign)
        {
            var x = Peak(.15f, .46f, u =>
                Dark(sign * (u - .03f), mouthY, true) - Dark(sign * (u + .03f), mouthY, true)
                - 24 * Math.Abs(u - .29f), out _);
            return Point(sign * x, mouthY);
        }
        if (!Add(Corner(-1), Corner(1))) return marks.ToArray();
        float Edge(float x, float y, float dx, float dy, float from, float to, float prefer, bool lips = false)
        {
            // Search outward for the last high-contrast transition into surrounding skin.
            float Sample(float u) => Read(x + u * dx, y + u * dy, .016f, .016f)
                - (lips ? Read(x + u * dx, y + u * dy, .016f, .016f, true) : 0);
            return Peak(from, to, u => Math.Abs(Sample(u + .024f) - Sample(u - .024f))
                - 80 * Math.Abs(u - prefer), out _);
        }
        float inner = Edge(-.5f, 0, 1, 0, .14f, .32f, .225f);
        float outer = Edge(-.5f, 0, -1, 0, .15f, .34f, .24f);
        if (!Add(Point(-.5f + inner, 0), Point(-.5f - outer, 0))) return marks.ToArray();
        var top = Edge(-.5f, 0, 0, -1, .035f, .15f, .095f);
        var bottom = Edge(-.5f, 0, 0, 1, .035f, .17f, .09f);
        if (!Add(Point(-.5f, -top), Point(-.5f, bottom))) return marks.ToArray();
        var up = Edge(0, mouthY, 0, -1, .038f, .137f, .075f, true);
        var down = Edge(0, mouthY, 0, 1, .044f, .17f, .1f, true);
        Add(Point(0, mouthY - up), Point(0, mouthY + down));
        return marks.ToArray();
    }
}
