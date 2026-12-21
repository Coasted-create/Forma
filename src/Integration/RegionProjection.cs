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

    // A GPose camera may be independent of the regular camera. Recover its
    // model-space sight line from the same x, y and w equations used for drawing.
    // Avoid z inversion so reversed depth and infinite far planes both work.
    internal SurfaceRay? SightLine(Vector2 relative)
    {
        if(!float.IsFinite(relative.LengthSquared()) || relative.X<0 || relative.Y<0 ||
            relative.X>=2*_half.X || relative.Y>=2*_half.Y)return null;
        var x=new Vector3(_clip.M11,_clip.M21,_clip.M31);
        var y=new Vector3(_clip.M12,_clip.M22,_clip.M32);
        var w=new Vector3(_clip.M14,_clip.M24,_clip.M34);
        var u=Vector3.Cross(y,w);
        var v=Vector3.Cross(w,x);
        var z=Vector3.Cross(x,y);
        float det=Vector3.Dot(z,w);
        var eye=-(u*_clip.M41+v*_clip.M42+z*_clip.M44)/det;
        var screen=relative/_half-Vector2.One;
        var forward=Vector3.Normalize((u*screen.X-v*screen.Y+z)/det);
        if(!float.IsFinite(eye.LengthSquared()+forward.LengthSquared()) ||
            !Agrees(eye+forward,relative+_position))return null;
        return new(eye,forward);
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
