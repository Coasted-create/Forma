using System.Numerics;
using Forma;

internal static class RegionProjectionTests
{
    internal static void Run(Action<string, bool> check)
    {
        var viewport = new Vector2(-1250, 94);
        var size = new Vector2(1920, 1080);
        var origin = new Vector3(12, 4, -25);
        var rotation = Quaternion.CreateFromYawPitchRoll(.64f, -.15f, .22f);
        var scale = new Vector3(.74f, 1.53f, 1.08f);
        var sample = new Vector3(0, 1.62f, .12f);
        Vector3 World(Vector3 model) => origin + Vector3.Transform(model * scale, rotation);
        var target = World(sample);
        var eye = target + new Vector3(1.3f, .14f, 1.9f);
        var view = Matrix4x4.CreateLookAt(eye, target, Vector3.UnitY);
        var expectedDepth = Vector3.Normalize(Vector3.Transform(Vector3.Normalize(target - eye),
            Quaternion.Inverse(rotation)) * scale);
        foreach (float fov in new[] { 1f, .125f, .05f })
        {
            var vp = view * Matrix4x4.CreatePerspectiveFieldOfView(fov, size.X / size.Y, .01f, 100);
            var projection = RegionProjection.Create(origin, rotation, scale, vp, viewport, size)!.Value;
            bool matches = true, rays = true;
            for (int i = -10; i <= 10; i++)
            for (int j = -10; j <= 10; j++)
            {
                var model = sample + new Vector3(i * .012f, j * .012f, (i - j) * .002f);
                var clip = Vector4.Transform(new Vector4(World(model), 1f), vp);
                var expected = viewport + new Vector2(.5f * size.X * (1f + clip.X / clip.W), .5f * size.Y * (1f - clip.Y / clip.W));
                matches &= projection.Agrees(model, expected);
                if (projection.SightLine(expected - viewport) is { } ray)
                    rays &= Vector3.Distance(World(ray.Origin),eye)<.0002f &&
                        Vector3.Dot(Vector3.Normalize(model-ray.Origin),ray.Direction)>.999999f;
                else if(expected.X>=viewport.X && expected.Y>=viewport.Y &&
                    expected.X<viewport.X+size.X && expected.Y<viewport.Y+size.Y)rays=false;
            }
            check($"projection: offset viewport, posed feature and zoom FoV {fov}", matches);
            check($"GPose: camera-independent rays through projected features at FoV {fov}",rays);
            check($"projection: depth gradient preserves nonuniform scale at FoV {fov}",
                Vector3.Distance(projection.Direction, expectedDepth) < .00001f);
        }

        var perspective = Matrix4x4.CreatePerspectiveFieldOfView(1, size.X / size.Y, .1f, 100);
        RegionProjection? Capture(Matrix4x4 m) => RegionProjection.Create(Vector3.Zero, Quaternion.Identity,
            Vector3.One, m, viewport, size);
        var front = Capture(perspective)!.Value;
        var centre = -Vector3.UnitZ;
        check("GPose: reject bad positions and support reversed depth",
            front.SightLine(new(float.NaN,2))==null && front.SightLine(size)==null &&
            Capture(perspective with {M33=0,M43=.1f})?.SightLine(size/2)?.Direction==centre);
        check("projection: absolute centre and mismatch fallback",
            front.Agrees(centre, viewport + size / 2) && !front.Agrees(centre, viewport + size / 2 + Vector2.UnitX) &&
            !front.Agrees(centre, new(float.NaN, 0)));
        check("projection: retain offscreen edge, reject rear and invalid vertices",
            front.Project(new(5, 0, -1)) is { } edge && edge.X > viewport.X + size.X &&
            front.Project(Vector3.UnitZ) == null && front.Project(Vector3.Zero) == null &&
            front.Project(new(float.NaN, 1, -1)) == null);
        check("projection: invalid snapshots fall back to the viewport",
            Capture(default) == null && Capture(Matrix4x4.Identity) == null &&
            Capture(perspective with { M23 = float.NaN }) == null &&
            RegionProjection.Create(origin, default, scale, perspective, viewport, size) == null &&
            RegionProjection.Create(origin, rotation, Vector3.Zero, perspective, viewport, size) == null &&
            RegionProjection.Create(origin, rotation, scale, perspective, viewport, Vector2.Zero) == null);
    }
}
