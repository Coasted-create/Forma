using System.Numerics;

namespace Forma;

internal sealed partial class SurfacePicker
{
    // Geometry and weights are immutable after loading. The live picker and studio
    // may share them. No pose cache, stamps or region data cross the thread boundary.
    internal List<BenchMesh> StudioMeshes() => _meshes.ConvertAll(static skin => skin.StudioMesh());

    // Only inspect slot metadata on the draw thread. Building the full geometry
    // and its pose buffers stays on the studio worker.
    internal uint StudioParts
    {
        get
        {
            uint parts = 0;
            foreach (var mesh in _meshes) parts |= mesh.StudioPart;
            return parts;
        }
    }

    private sealed partial class Skin
    {
        internal uint StudioPart => BodyStudioView.Part(_part, _slot);

        internal BenchMesh StudioMesh() => new()
        {
            Kind = _part, Slot = _slot, Rest = _bind, BoneNames = _names, Slots = _slots,
            Weights = _weights, BoneIndices = _bones,
            Now = new Vector3[_bind.Length], Normals = new Vector3[_bind.Length],
            Triangles = Array.ConvertAll(_indices, static n => (int)n),
            Known = new bool[_names.Length], Moves = new Matrix4x4[_names.Length],
        };
    }
}

internal readonly record struct BodyStudioView(int Width, int Height, float Yaw, float Pitch,
    Vector2 Pan, float Zoom, StudioPose Pose, StudioLighting Light, bool Hair, int FitId, uint HiddenSlots = 0)
{
    internal const int Maximum = 1152;
    internal const uint Gear = (1u << 10) - 1 | (1u << 16) | (1u << 17);
    internal const uint HairPart = 1u << 10;
    private const uint FixedPart = 1u << 11;

    // Face, racial features, skin connectors and parts with no slot stay visible.
    internal static uint Part(string kind, int slot) => kind switch
    {
        "face" => FixedPart,
        "hair" => HairPart,
        _ when slot == 10 => HairPart,
        _ when slot is >= 0 and <= 9 or 16 or 17 => 1u << slot,
        _ => FixedPart
    };

    internal static uint Visible(uint present, uint hidden, bool hair)
        => present & ~((hidden & Gear) | (hair ? 0u : HairPart));

    internal static (int Width, int Height) Resolution(Vector2 size, bool moving = false)
    {
        // Keep orbit and pan responsive. Restore supersampling at rest.
        float factor = MathF.Min(moving ? .85f : 1.4f, Maximum / MathF.Max(1f, MathF.Max(size.X, size.Y)));
        return (Math.Clamp((int)(size.X * factor), 1, Maximum), Math.Clamp((int)(size.Y * factor), 1, Maximum));
    }
}

internal readonly record struct StudioImage(int Width, int Height, byte[] Pixels, bool PoseApplied, int Omitted);

/// <summary>Orthographic clay preview with per-pixel Z testing. One worker owns all its
/// buffers. Only a single RGBA texture crosses into ImGui, even for high-poly models.</summary>
internal sealed class BodyStudioRenderer(SurfacePicker source)
{
    private List<BenchMesh>? _meshes;
    private readonly List<BenchMesh> _visible = [];
    private byte[] _pixels = [];
    private float[] _depth = [];
    private Vector3 _centre;
    private Vector2 _span;
    private int? _fitId;
    private int _budget;
    private int _reduction = 1;
    private sealed class OverdrawException : Exception;

    internal StudioImage Render(BodyStudioView view, IReadOnlyDictionary<string, LiveBone> bones,
        IReadOnlyDictionary<string, (Vector3 Position, Quaternion Rotation)> rest, CancellationToken cancel)
    {
        if (view.Width is < 1 or > BodyStudioView.Maximum || view.Height is < 1 or > BodyStudioView.Maximum)
            throw new ArgumentOutOfRangeException(nameof(view));
        if (_fitId != view.FitId) _reduction = 1;
        // Zoomed-in hair cards can overlap hundreds of times at one pixel.
        // Retry at reduced resolution before giving up on a pathological mesh.
        for (;;)
        {
            cancel.ThrowIfCancellationRequested();
            var reduced = view with
            {
                Width = Math.Max(1, view.Width / _reduction),
                Height = Math.Max(1, view.Height / _reduction)
            };
            try { return DrawFrame(reduced, bones, rest, cancel); }
            catch (OverdrawException) when (_reduction < 4) { _reduction *= 2; }
        }
    }

    private StudioImage DrawFrame(BodyStudioView view, IReadOnlyDictionary<string, LiveBone> bones,
        IReadOnlyDictionary<string, (Vector3 Position, Quaternion Rotation)> rest, CancellationToken cancel)
    {
        _meshes ??= source.StudioMeshes();
        _visible.Clear();
        var visible = BodyStudioView.Visible(source.StudioParts, view.HiddenSlots, view.Hair);
        foreach (var mesh in _meshes)
            if ((visible & BodyStudioView.Part(mesh.Kind, mesh.Slot)) != 0) _visible.Add(mesh);
        // A stale filter must never leave the worker with an empty scene.
        if (_visible.Count == 0) _visible.AddRange(_meshes);
        var pose = StudioRig.Pose(bones, view.Pose, out var applied);
        Bench.PoseMeshes(_visible, rest, pose, still: false, alignHead: false, cancel);
        var camera = Quaternion.CreateFromYawPitchRoll(0, view.Pitch, 0)
                   * Quaternion.CreateFromAxisAngle(Vector3.UnitY, view.Yaw);
        var turn = Matrix4x4.CreateFromQuaternion(camera);
        if (_fitId != view.FitId)
        {
            // Fit only referenced corners. Equipment masks and shape keys leave
            // unused vertices in the source files, sometimes far off the model.
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            foreach (var mesh in _visible)
            {
                cancel.ThrowIfCancellationRequested();
                foreach (var index in mesh.Triangles)
                {
                    var p = Vector3.Transform(mesh.Now[index], turn);
                    if (!float.IsFinite(p.LengthSquared())) continue;
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
            }
            if (min.X > max.X) throw new InvalidDataException("No bound vertices for studio.");
            _centre = Vector3.Transform((min + max) * .5f, Quaternion.Conjugate(camera));
            _span = Vector2.Max(new(.001f), new(max.X - min.X, max.Y - min.Y));
            _fitId = view.FitId;
        }
        var scale = .9f * view.Zoom * MathF.Min(view.Width / _span.X, view.Height / _span.Y);
        var origin = new Vector2(view.Width, view.Height) * (new Vector2(.5f) + view.Pan);
        var toScreen = Matrix4x4.CreateTranslation(-_centre) * turn *
                       Matrix4x4.CreateScale(scale, -scale, 1) * Matrix4x4.CreateTranslation(new Vector3(origin, 0));
        int count = view.Width * view.Height;
        if (_depth.Length != count)
        {
            _depth = new float[count];
            _pixels = new byte[count * 4];
        }
        Array.Fill(_depth, float.NegativeInfinity);
        var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(_pixels.AsSpan());
        pixels.Fill(Pack(view.Light.Background.X * new Vector3(255)));
        int omitted = 0;
        // Limit pathological overdraw, including malformed meshes or extreme zoom.
        _budget = 32_000_000;
        foreach (var mesh in _visible)
        {
            cancel.ThrowIfCancellationRequested();
            Vector3 material = mesh.Kind switch
            {
                "hair" => new(121, 114, 120), "extra" => new(165, 165, 173), _ => new(231, 217, 207)
            };
            var points = mesh.Now;
            var shade = mesh.Normals;
            var key = view.Light.Key;
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = Vector3.Transform(points[i], toScreen);
                // Mod meshes can be wound either way. Light both sides of cloth
                // and hair cards without relying on a global winding convention.
                var n = Vector3.TransformNormal(shade[i], turn);
                if (n.Z < 0) n = -n;
                var rim = 1 - n.Z;
                shade[i] = material * view.Light.Shade(Vector3.Dot(n, key)) + new Vector3(16f * rim * rim);
            }
            var triangles = mesh.Triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                if (!float.IsFinite(points[a].Z + points[b].Z + points[c].Z))
                {
                    omitted++;
                    continue;
                }
                Raster(view.Width, view.Height, pixels, points[a], points[b], points[c], shade[a], shade[b], shade[c]);
            }
        }
        return new(view.Width, view.Height, _pixels, applied, omitted);
    }

    private static uint Pack(Vector3 colour)
        => 0xff000000u | (uint)Math.Clamp(colour.X, 0, 255) | ((uint)Math.Clamp(colour.Y, 0, 255) << 8)
            | ((uint)Math.Clamp(colour.Z, 0, 255) << 16);

    private void Raster(int width, int height, Span<uint> pixels, Vector3 a, Vector3 b, Vector3 c,
        Vector3 ca, Vector3 cb, Vector3 cc)
    {
        var min = Vector3.Min(a, Vector3.Min(b, c));
        var max = Vector3.Max(a, Vector3.Max(b, c));
        int x0 = Math.Max(0, (int)MathF.Ceiling(min.X - .5f)), x1 = Math.Min(width - 1, (int)MathF.Floor(max.X - .5f));
        int y0 = Math.Max(0, (int)MathF.Ceiling(min.Y - .5f)), y1 = Math.Min(height - 1, (int)MathF.Floor(max.Y - .5f));
        if (x1 < x0 || y1 < y0) return;
        var ab = b - a;
        var ac = c - a;
        float area = ab.X * ac.Y - ab.Y * ac.X;
        if (!(Math.Abs(area) > 1e-7f)) return;
        _budget -= (x1 - x0 + 1) * (y1 - y0 + 1);
        if (_budget < 0) throw new OverdrawException();
        float inverse = 1 / area;
        for (int y = y0; y <= y1; y++)
        {
            int index = y * width + x0;
            float dy = y + .5f - a.Y;
            for (int x = x0; x <= x1; x++, index++)
            {
                if (max.Z <= _depth[index]) continue;
                float dx = x + .5f - a.X;
                float u = (dx * ac.Y - dy * ac.X) * inverse;
                float v = (dy * ab.X - dx * ab.Y) * inverse;
                if (u < -1e-6f || v < -1e-6f || u + v > 1.000001f) continue;
                float z = a.Z + ab.Z * u + ac.Z * v;
                if (!(z > _depth[index])) continue;
                _depth[index] = z;
                pixels[index] = Pack(ca * (1 - u - v) + cb * u + cc * v);
            }
        }
    }
}
