using System.Numerics;

namespace Forma;

/// <summary>One projected silhouette per feature. Its bounds, fill and edge
/// depend only on the posed surface. The mouse never enters this calculation.</summary>
internal sealed class RegionMask
{
    private const int Border = 4;
    internal const int Limit = 80;
    private const int MaxFaces = 24000;
    private readonly record struct Face(Vector2 A, Vector2 B, Vector2 C, Vector3 Weight, Vector3 Depth, bool Landmark);
    private readonly List<Face> _faces = new(512);
    private readonly float[] _pixels = new float[Limit * Limit];
    private readonly float[] _temp = new float[Limit * Limit];
    private readonly float[] _depth = new float[Limit * Limit];
    private Vector2?[] _screen = [];
    private bool[] _projected = [];
    private bool _overflow;
    private float _farthest, _rawPeak;
    internal bool Occluded { get; private set; }
    internal Vector2 Min { get; private set; }
    internal Vector2 Max { get; private set; }
    internal int Count => _faces.Count;
    internal bool Full => _overflow;
    // Reserve room for the tip ribbon on dense modded faces. Additional
    // depth samples must never invalidate an already complete feature.
    internal bool CoverLimit => Count >= MaxFaces - 48;
    internal Vector2 Corner { get; private set; }
    internal Vector2 Step { get; private set; }
    internal int Width { get; private set; }
    internal int Height { get; private set; }
    internal ReadOnlySpan<float> Pixels => _pixels.AsSpan(0, Width * Height);

    internal RegionMask() => Clear();

    internal bool Build(SurfacePicker? picker, HighlightRegion region, SurfaceHit? hit, SurfaceFilter filter,
        IReadOnlyDictionary<string, (Vector3 Position, Quaternion Rotation)> rest, IReadOnlyDictionary<string, LiveBone> pose,
        IReadOnlyDictionary<string, Vector3> skin, Vector3 direction, Func<Vector3, Vector2?> project)
    {
        Clear();
        picker?.ProjectRegion(this, region, hit, filter, rest, pose, direction, project);
        if (Count > 0 && !Full)
        {
            if (region.Kind == "nose") LandmarkHighlight.AddNoseTip(this, skin, project, filter);
            if (Finish(region)) return true;
            if (Occluded) return false;
        }
        Clear();
        return LandmarkHighlight.Add(this, region, pose, skin, project, filter) && Finish(region);
    }

    internal void Clear()
    {
        _faces.Clear();
        _overflow = false;
        Occluded = false;
        _farthest = float.NegativeInfinity;
        _rawPeak = 0;
        Min = new Vector2(float.MaxValue);
        Max = new Vector2(float.MinValue);
        Width = Height = 0;
    }

    // Conservative screen bounds for a posed block. If the projection crosses
    // the near plane, let individual triangles decide instead of culling it.
    internal bool CanCover(Vector3 min, Vector3 max, Vector3 direction, Func<Vector3, Vector2?> project)
    {
        var nearest = new Vector3(direction.X >= 0 ? min.X : max.X, direction.Y >= 0 ? min.Y : max.Y,
            direction.Z >= 0 ? min.Z : max.Z);
        if (Vector3.Dot(nearest, direction) > _farthest + .00001f) return false;
        int outside = 15;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? min.X : max.X, (i & 2) == 0 ? min.Y : max.Y,
                (i & 4) == 0 ? min.Z : max.Z);
            if (project(corner) is not { } p) return true;
            outside &= (p.X < Min.X ? 1 : p.X > Max.X ? 2 : 0) | (p.Y < Min.Y ? 4 : p.Y > Max.Y ? 8 : 0);
            if (outside == 0) return true;
        }
        return false;
    }

    internal bool Overlaps(Vector2 a, Vector2 b, Vector2 c, Vector3 depth)
    {
        if (Math.Min(depth.X, Math.Min(depth.Y, depth.Z)) > _farthest + .00001f) return false;
        var lo = Vector2.Min(a, Vector2.Min(b, c));
        var hi = Vector2.Max(a, Vector2.Max(b, c));
        return hi.X >= Min.X && hi.Y >= Min.Y && lo.X <= Max.X && lo.Y <= Max.Y;
    }

    internal void BeginMesh(int vertexCount)
    {
        if (vertexCount <= _screen.Length) Array.Clear(_projected, 0, vertexCount);
        else
        {
            _screen = new Vector2?[vertexCount];
            _projected = new bool[vertexCount];
        }
    }

    internal Vector2? Project(int index, Vector3 point, Func<Vector3, Vector2?> project)
    {
        if (!_projected[index])
        {
            _projected[index] = true;
            _screen[index] = float.IsFinite(point.LengthSquared()) ? project(point) : null;
        }
        return _screen[index];
    }

    // Landmark strips supplement a rigid surface without obscuring stronger skin weights.
    internal void Add(Vector2 a, Vector2 b, Vector2 c, Vector3 weights)
        => Add(a, b, c, weights, default, true);

    internal void Add(Vector2 a, Vector2 b, Vector2 c, Vector3 weights, Vector3 depth, bool landmark = false)
    {
        if (_faces.Count >= MaxFaces) { _overflow = true; return; }
        if (!float.IsFinite(a.LengthSquared() + b.LengthSquared() + c.LengthSquared() +
            weights.LengthSquared() + depth.LengthSquared()) || Math.Abs(Cross(b - a, c - a)) < 1e-6f) return;
        if (weights.LengthSquared() > .0001f)
        {
            if (!landmark) _farthest = Math.Max(_farthest, Math.Max(depth.X, Math.Max(depth.Y, depth.Z)));
            Min = Vector2.Min(Min, Vector2.Min(a, Vector2.Min(b, c)));
            Max = Vector2.Max(Max, Vector2.Max(a, Vector2.Max(b, c)));
        }
        _faces.Add(new Face(a, b, c, weights, depth, landmark));
    }

    private static float Cross(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;

    // The anchors sit at the centres of the nose wings. Measure how far
    // both wings actually extend so a rigid tip can end at the same height.
    internal float WingDepth(Vector2 mid, Vector2 down, Vector2 across, float width)
    {
        float left = 0, right = 0;
        foreach (var face in _faces)
        {
            if (face.Landmark) continue;
            Measure(face.A, face.Weight.X);
            Measure(face.B, face.Weight.Y);
            Measure(face.C, face.Weight.Z);
        }
        return Math.Min(left, right);

        void Measure(Vector2 point, float weight)
        {
            if (weight < .3f) return;
            var x = Vector2.Dot(point - mid, across) / width;
            if (Math.Abs(x) is < .18f or > .8f) return;
            var y = Vector2.Dot(point - mid, down);
            if (x > 0) left = Math.Max(left, y);
            else right = Math.Max(right, y);
        }
    }

    internal bool Finish(HighlightRegion region)
    {
        Occluded = false;
        _rawPeak = 0;
        Width = Height = 0;
        var extent = Max - Min;
        if (_overflow || !float.IsFinite(extent.LengthSquared()) || extent.X < .1f || extent.Y < .1f) return false;
        // Fit each axis independently so that a very thin eyelid still has a
        // well-sampled contour. Allocate the same fixed memory at any zoom.
        static int Dimension(float length) => (int)Math.Clamp(MathF.Ceiling(length / 2f) + 2 * Border + 1, 25, Limit);
        Width = Dimension(extent.X);
        Height = Dimension(extent.Y);
        Step = extent / new Vector2(Width - 1 - 2 * Border, Height - 1 - 2 * Border);
        Corner = Min - Border * Step;
        int size = Width * Height;
        Array.Clear(_pixels, 0, size);
        Array.Fill(_depth, float.PositiveInfinity, 0, size);
        int geometry = 0;
        while (geometry < _faces.Count && !_faces[geometry].Landmark) Rasterize(_faces[geometry++]);

        // A projected region hidden by the near cheek is not a missing rig.
        // Never paint a substitute landmark (or an anchor ring) through it.
        if (_rawPeak >= .025f && Peak(size) < .025f)
        {
            Occluded = true;
            Width = Height = 0;
            return false;
        }
        for (; geometry < _faces.Count; geometry++) Rasterize(_faces[geometry]);

        float peak = Peak(size);
        if (peak < .025f) return false;
        // On lightly weighted rigs, recover contrast using the visible peak.
        float gain = Math.Max(1f, .8f / peak);
        for (int i = 0; i < size; i++) _pixels[i] = region.Strength(_pixels[i] * gain);
        Blur(_pixels, _temp, Width, Height);
        Blur(_temp, _pixels, Height, Width);
        for (int i = 0; i < size; i++)
        {
            // Subdued solid fill with a narrow, brighter edge. No radial falloff.
            float t = _pixels[i];
            var rim = Math.Max(0, 1 - MathF.Abs(t - .62f) * 2.6f);
            _pixels[i] = Math.Min(1, .8f * t + .37f * rim * rim * (3 - 2 * rim));
        }
        // Soften the high-contrast cutout where a foreground surface clips
        // the eye. One sub-cell filter keeps the thin lid and the opening apart.
        for (int y = 1; y < Height - 1; y++)
        for (int x = 1; x < Width - 1; x++)
        {
            int i = y * Width + x;
            float alpha = .5f * _pixels[i] +
                .125f * (_pixels[i-1] + _pixels[i+1] + _pixels[i-Width] + _pixels[i+Width]);
            // Drop the faint halo beyond the feathered edge, even at full opacity.
            _temp[i] = alpha < .01f ? 0 : alpha;
        }
        for (int y = 1; y < Height - 1; y++)
            Array.Copy(_temp, y * Width + 1, _pixels, y * Width + 1, Width - 2);
        return true;
    }

    private float Peak(int size)
    {
        float peak = 0;
        for (int i = 0; i < size; i++) peak = Math.Max(peak, _pixels[i]);
        return peak;
    }

    private void Rasterize(in Face f)
    {
        var a = (f.A - Corner) / Step;
        var b = (f.B - Corner) / Step;
        var c = (f.C - Corner) / Step;
        var low = Vector2.Max(Vector2.Zero, Vector2.Min(a, Vector2.Min(b, c)));
        var high = Vector2.Min(new Vector2(Width - 1, Height - 1), Vector2.Max(a, Vector2.Max(b, c)));
        if (low.X > high.X || low.Y > high.Y) return;
        var ab = b - a;
        var ac = c - a;
        float area = Cross(ab, ac);
        if (Math.Abs(area) < 1e-7f || !float.IsFinite(area)) return;
        var inv = 1 / area;
        for (int y = (int)MathF.Ceiling(low.Y); y <= high.Y; y++)
        for (int x = (int)MathF.Ceiling(low.X); x <= high.X; x++)
        {
            var d = new Vector2(x, y) - a;
            float u = Cross(d, ac) * inv, v = Cross(ab, d) * inv;
            if (u < -.00001f || v < -.00001f || u + v > 1.00001f) continue;
            var bary = new Vector3(1 - u - v, u, v);
            int i = y * Width + x;
            float weight = Vector3.Dot(bary, f.Weight);
            if (!f.Landmark)
            {
                _rawPeak = Math.Max(_rawPeak, weight);
                var depth = Vector3.Dot(bary, f.Depth);
                if (depth > _depth[i] + .00001f) continue;
                if (depth < _depth[i] - .00001f) _pixels[i] = 0;
                _depth[i] = Math.Min(_depth[i], depth);
            }
            _pixels[i] = Math.Max(_pixels[i], weight);
        }
    }

    private static void Blur(float[] source, float[] dest, int width, int height)
    {
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int i = y * width + x;
            dest[x * height + y] = x < 2 || x >= width - 2 ? 0 :
                (source[i-2] + 4 * source[i-1] + 6 * source[i] + 4 * source[i+1] + source[i+2]) / 16;
        }
    }
}
