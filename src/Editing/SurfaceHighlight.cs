using System.Numerics;

namespace Forma;

/// <summary>
/// Rasterize the local skin influences into one small screen-space opacity field.
/// A point shared by any number of faces contributes once. Smoothing and the
/// brush profile are applied to that field, independently of mesh tessellation.
/// </summary>
internal sealed class SurfaceHighlight
{
    private const int Half = 16;
    internal const int Size = 2 * Half + 1;
    private readonly float[] _mask = new float[Size * Size];
    private readonly float[] _scratch = new float[Size * Size];
    private int _faces;
    private Vector2 _center;
    internal Vector2 Corner { get; private set; }
    internal float Step { get; private set; }

    internal static float Reach(string name) => AnatomyGroups.GroupOf(name) switch
    {
        "lips" => .015f,
        "eyes" or "brows" => .018f,
        "nose" => .021f,
        "jaw" or "cheeks" or "ears" => .031f,
        "face" => .025f,
        "hands" => .035f,
        _ => .072f
    };

    internal bool Begin(Vector2 center, float radius)
    {
        Array.Clear(_mask);
        _faces = 0;
        if (!float.IsFinite(center.LengthSquared()) || !float.IsFinite(radius) || radius < 1) return false;
        _center = center;
        Corner = center - new Vector2(radius);
        Step = radius / Half;
        return true;
    }

    internal void Add(Vector2 a, Vector2 b, Vector2 c, Vector3 weights)
    {
        static float Cross(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;
        a = (a - _center) / Step + new Vector2(Half);
        b = (b - _center) / Step + new Vector2(Half);
        c = (c - _center) / Step + new Vector2(Half);
        var ab = b - a;
        var ac = c - a;
        var det = Cross(ab, ac);
        if (!float.IsFinite(det) || Math.Abs(det) < 1e-6f || !float.IsFinite(weights.LengthSquared())) return;
        var min = Vector2.Max(Vector2.Zero, Vector2.Min(a, Vector2.Min(b, c)));
        var max = Vector2.Min(new Vector2(Size - 1), Vector2.Max(a, Vector2.Max(b, c)));
        if (min.X > max.X || min.Y > max.Y) return;
        var inv = 1f / det;
        _faces++;
        for (int y = (int)MathF.Ceiling(min.Y); y <= max.Y; y++)
        for (int x = (int)MathF.Ceiling(min.X); x <= max.X; x++)
        {
            var d = new Vector2(x, y) - a;
            float u = Cross(d, ac) * inv, v = Cross(ab, d) * inv;
            if (u < -.00001f || v < -.00001f || u + v > 1.00001f) continue;
            float w = weights.X + (weights.Y - weights.X) * u + (weights.Z - weights.X) * v;
            ref float sample = ref _mask[y * Size + x];
            sample = Math.Max(sample, Math.Clamp(w, 0, 1));
        }
    }

    internal ReadOnlySpan<float> Finish(float hardness, bool brush)
    {
        // A single card is not an anatomical outline. Blend in the measured
        // shape only when there is enough connected surface to support it.
        float confidence = _faces > 1 ? 1 : 0;
        if (confidence > 0)
        {
            BlurTranspose(_mask, _scratch);
            BlurTranspose(_scratch, _mask);
        }
        float peak = 0;
        foreach (float sample in _mask) peak = Math.Max(peak, sample);
        confidence *= Math.Min(1, peak * 12);
        var scale = 1 / Math.Max(.05f, peak);
        // Keep a feather even for a fully hard brush. The ring marks its exact boundary.
        hardness = brush && float.IsFinite(hardness) ? Math.Clamp(hardness, 0, .74f) : .08f;
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            var d = new Vector2(x - Half, y - Half).Length() / Half;
            var falloff = BrushEngine.Falloff(d, 1, hardness);
            var core = BrushEngine.Falloff(d, .32f, 0);
            ref float w = ref _mask[y * Size + x];
            var measured = w * scale * falloff;
            var shape = measured + .56f * core * (1 - measured);
            var fallback = brush ? falloff : BrushEngine.Falloff(d, .82f, 0);
            w = Math.Clamp(fallback + (shape - fallback) * confidence, 0, 1);
        }
        return _mask;
    }

    // Two separable passes of a normalized binomial kernel. Zero outside the
    // field. The transposed write lets both passes read consecutive values.
    private static void BlurTranspose(float[] from, float[] to)
    {
        ReadOnlySpan<int> kernel = [1, 8, 28, 56, 70, 56, 28, 8, 1];
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            float sum = 0;
            for (int k = Math.Max(-4, -x); k <= Math.Min(4, Size - 1 - x); k++)
                sum += from[y * Size + x + k] * kernel[k + 4];
            to[x * Size + y] = sum * (1f / 256);
        }
    }
}
