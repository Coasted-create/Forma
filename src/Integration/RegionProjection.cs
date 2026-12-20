using System.Numerics;

namespace Forma;

/// <summary>One frame's perspective transform for a highlight. No client calls while projecting its vertices.</summary>
internal readonly struct RegionProjection
{
    private readonly Matrix4x4 _clip;
    private readonly Vector2 _position, _half;
    internal Vector3 Direction { get; }

    private RegionProjection(Matrix4x4 clip, Vector2 position, Vector2 size, Vector3 direction)
        => (_clip, _position, _half, Direction) = (clip, position, size * .5f, direction);

    internal static RegionProjection? Create(Vector3 origin, Quaternion rotation, Vector3 scale,
        Matrix4x4 viewProjection, Vector2 position, Vector2 size)
    {
        if (!float.IsFinite(origin.LengthSquared() + scale.LengthSquared() + position.LengthSquared() + size.LengthSquared()) ||
            !(MathF.Abs(rotation.LengthSquared() - 1f) < .01f) || size.X <= 1 || size.Y <= 1 ||
            MathF.Min(MathF.Abs(scale.X), MathF.Min(MathF.Abs(scale.Y), MathF.Abs(scale.Z))) < .0001f) return null;

        var clip = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation)
            * Matrix4x4.CreateTranslation(origin) * viewProjection;
        // In a perspective matrix the homogeneous W increases into the scene.
        // Its model-space gradient includes scale, even with nonuniform axes.
        var depth = new Vector3(clip.M14, clip.M24, clip.M34);
        var x = new Vector3(clip.M11, clip.M21, clip.M31);
        var y = new Vector3(clip.M12, clip.M22, clip.M32);
        float volume = Vector3.Dot(Vector3.Cross(x, y), depth);
        if (!(depth.LengthSquared() > 1e-12f) || volume == 0 ||
            !float.IsFinite(volume + depth.LengthSquared() + clip.M41 + clip.M42 + clip.M44 +
                clip.M13 + clip.M23 + clip.M33 + clip.M43)) return null;
        return new(clip, position, size, Vector3.Normalize(depth));
    }

    internal Vector2? Project(Vector3 model)
    {
        var v = Vector4.Transform(new Vector4(model, 1f), _clip);
        if (!(v.W > 1e-6f) || !float.IsFinite(v.W)) return null;
        var p = _position + _half * (Vector2.One + new Vector2(v.X, -v.Y) / v.W);
        return float.IsFinite(p.LengthSquared()) ? p : null;
    }

    internal bool Agrees(Vector3 model, Vector2 expected)
        => Project(model) is { } p && Vector2.DistanceSquared(p, expected) <= .75f * .75f;
}
