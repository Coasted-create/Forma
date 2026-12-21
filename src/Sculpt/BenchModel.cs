// Modified for Forma, based on Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Forma.Model;

namespace Forma;

/// <summary>Camera-relative lighting for both clay models. Angles in degrees, intensities in percent.</summary>
internal readonly record struct StudioLighting(float Direction, float Elevation, float Fill, float Backdrop)
{
    internal static readonly StudioLighting Soft = new(-28, 30, 37, 17);
    internal static readonly StudioLighting Side = new(65, 20, 24, 14);
    internal static readonly StudioLighting High = new(-8, 70, 28, 32);

    internal Vector3 Key
    {
        get
        {
            float yaw = Direction * MathF.PI / 180f, pitch = Elevation * MathF.PI / 180f;
            return new(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        }
    }

    internal Vector4 Background => new(new Vector3(Backdrop * .01f), 1f);

    // A soft transition into the fill keeps the unlit cheek readable at a grazing angle.
    internal float Shade(float cosine)
    {
        var fill = Fill * .01f;
        var diffuse = (cosine + MathF.Sqrt(cosine * cosine + .03f)) / (1 + MathF.Sqrt(1.03f));
        return fill + (1f - fill) * diffuse;
    }
}

/// <summary> One mesh on the workbench: how it is stored, who moves each point, and where the points are right now. </summary>
public sealed class BenchMesh
{
    internal int Slot = -1;
    internal int MaterialIndex;
    internal float[] Uvs = [];
    internal Vector2[] AtlasUvs = [];
    public string Kind = "face";                       // "face", "hair", "body" or "extra"
    public Vector3[] Rest = Array.Empty<Vector3>();    // as stored
    public Vector3[] Now = Array.Empty<Vector3>();     // with the pose and the sculpt, head upright
    public Vector3[] Normals = Array.Empty<Vector3>(); // of Now, smooth
    public int[] Triangles = Array.Empty<int>();       // three corners each, wound so the stored normals point out
    public string[] BoneNames = Array.Empty<string>();
    public byte[] BoneIndices = Array.Empty<byte>();   // Slots per point
    public float[] Weights = Array.Empty<float>();
    public int Slots;
    public Matrix4x4[] Moves = Array.Empty<Matrix4x4>(); // per bone of the mesh, this frame
    public bool[] Known = Array.Empty<bool>();           // the bone is one of the character's (and can be sculpted)
}

/// <summary> The workbench's sums, free of the game and of the screen (so they can be tested). </summary>
public static class Bench
{
    public static BenchMesh? Convert(DecodedMesh mesh, string kind)
    {
        var n = mesh.VertexCount;
        if (n == 0 || mesh.Indices.Length < 3 || mesh.BoneNames.Length == 0 || mesh.Weights.Length == 0)
            return null;
        var bench = new BenchMesh
        {
            Kind = kind,
            MaterialIndex = mesh.MaterialIndex,
            Uvs = mesh.Uvs,
            Rest = new Vector3[n],
            Now = new Vector3[n],
            Normals = new Vector3[n],
            BoneNames = mesh.BoneNames,
            BoneIndices = mesh.BoneIndices,
            Weights = mesh.Weights,
            Slots = mesh.Weights.Length / n,
            Moves = new Matrix4x4[mesh.BoneNames.Length],
            Known = new bool[mesh.BoneNames.Length],
        };
        for (var v = 0; v < n; ++v)
            bench.Rest[v] = new Vector3(mesh.Positions[v * 3], mesh.Positions[v * 3 + 1], mesh.Positions[v * 3 + 2]);

        // Wind every triangle so that it faces the way the model's own normals point: which side is "front" is then
        // known without knowing how the game stores it.
        var agree = 0;
        var count = mesh.Indices.Length / 3;
        for (var t = 0; t < count; ++t)
        {
            int a = mesh.Indices[t * 3], b = mesh.Indices[t * 3 + 1], c = mesh.Indices[t * 3 + 2];
            var face = Vector3.Cross(bench.Rest[b] - bench.Rest[a], bench.Rest[c] - bench.Rest[a]);
            var stored = new Vector3(mesh.Normals[a * 3] + mesh.Normals[b * 3] + mesh.Normals[c * 3],
                mesh.Normals[a * 3 + 1] + mesh.Normals[b * 3 + 1] + mesh.Normals[c * 3 + 1],
                mesh.Normals[a * 3 + 2] + mesh.Normals[b * 3 + 2] + mesh.Normals[c * 3 + 2]);
            agree += Vector3.Dot(face, stored) >= 0 ? 1 : -1;
        }

        var flip = agree < 0;
        bench.Triangles = new int[count * 3];
        for (var t = 0; t < count; ++t)
        {
            bench.Triangles[t * 3] = mesh.Indices[t * 3];
            bench.Triangles[t * 3 + 1] = mesh.Indices[t * 3 + (flip ? 2 : 1)];
            bench.Triangles[t * 3 + 2] = mesh.Indices[t * 3 + (flip ? 1 : 2)];
        }

        Array.Copy(bench.Rest, bench.Now, n);
        return bench;
    }

    /// <summary>
    /// For every bone, a spot on the skin it moves (as the model is stored): the middle of its points, strong holds
    /// counting most, moved onto the nearest point it holds firmly so that it lies on the surface. A bone's own place
    /// says little about what it moves (the eyelids all turn around the middle of the eye); this spot does.
    /// </summary>
    public static Dictionary<string, Vector3> SkinSpots(List<BenchMesh> meshes)
    {
        var sum = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        var weight = new Dictionary<string, float>(StringComparer.Ordinal);
        var most = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (var mesh in meshes.Where(m => m.Kind == "face"))
            for (var v = 0; v < mesh.Rest.Length; ++v)
                for (var k = 0; k < mesh.Slots; ++k)
                {
                    var w = mesh.Weights[v * mesh.Slots + k];
                    var b = mesh.BoneIndices[v * mesh.Slots + k];
                    if (w <= 0 || b >= mesh.BoneNames.Length)
                        continue;
                    var name = mesh.BoneNames[b];
                    sum[name] = sum.GetValueOrDefault(name) + mesh.Rest[v] * (w * w);
                    weight[name] = weight.GetValueOrDefault(name) + w * w;
                    most[name] = MathF.Max(most.GetValueOrDefault(name), w);
                }

        var middle = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        foreach (var (name, total) in weight)
            if (total > 0.5f)
                middle[name] = sum[name] / total;

        // onto the surface: the nearest point the bone holds firmly
        var result = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        var nearest = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (var mesh in meshes.Where(m => m.Kind == "face"))
            for (var v = 0; v < mesh.Rest.Length; ++v)
                for (var k = 0; k < mesh.Slots; ++k)
                {
                    var w = mesh.Weights[v * mesh.Slots + k];
                    var b = mesh.BoneIndices[v * mesh.Slots + k];
                    if (w <= 0 || b >= mesh.BoneNames.Length)
                        continue;
                    var name = mesh.BoneNames[b];
                    if (!middle.TryGetValue(name, out var m) || w < most[name] * 0.6f)
                        continue;
                    var d = Vector3.DistanceSquared(mesh.Rest[v], m);
                    if (d < nearest.GetValueOrDefault(name, float.MaxValue))
                    {
                        nearest[name] = d;
                        result[name] = mesh.Rest[v];
                    }
                }

        return result;
    }

    /// <summary> Where a spot of the stored model is on the character right now: it goes with its bone (place, turn and size). </summary>
    public static Vector3 Carry(Vector3 spot, (Vector3 Position, Quaternion Rotation) rest, LiveBone live)
        => live.Model + Vector3.Transform(Vector3.Transform(spot - rest.Position, Quaternion.Inverse(rest.Rotation)) * live.ModelScale, live.ModelRotation);

    /// <summary>
    /// How well a rest pose belongs to the meshes: for each face bone, how far it is from the middle of the points it
    /// moves (a bone sits in or near what it moves). The middle value over all bones, in metres.
    /// </summary>
    public static float FitOf(List<BenchMesh> meshes, Dictionary<string, (Vector3 Position, Quaternion Rotation)> rest)
    {
        var distances = new List<float>();
        foreach (var mesh in meshes.Where(m => m.Kind == "face"))
        {
            var sum = new Vector3[mesh.BoneNames.Length];
            var weight = new float[mesh.BoneNames.Length];
            for (var v = 0; v < mesh.Rest.Length; ++v)
                for (var k = 0; k < mesh.Slots; ++k)
                {
                    var w = mesh.Weights[v * mesh.Slots + k];
                    var b = mesh.BoneIndices[v * mesh.Slots + k];
                    if (w <= 0 || b >= sum.Length)
                        continue;
                    sum[b] += mesh.Rest[v] * w;
                    weight[b] += w;
                }

            for (var b = 0; b < sum.Length; ++b)
                if (weight[b] > 1f && mesh.BoneNames[b].StartsWith("j_f_", StringComparison.Ordinal) && rest.TryGetValue(mesh.BoneNames[b], out var at))
                    distances.Add(Vector3.Distance(sum[b] / weight[b], at.Position));
        }

        if (distances.Count == 0)
            return float.MaxValue;
        distances.Sort();
        return distances[distances.Count / 2];
    }

    /// <summary>
    /// Every frame: moves the points the way the game does. A point goes with each of its bones from where the bone rests
    /// to where it is now (place, turn and size, as read from the game after Customize+), and the whole is turned back
    /// so that the head stands as it rests.
    /// </summary>
    public static void Pose(List<BenchMesh> meshes, Dictionary<string, (Vector3 Position, Quaternion Rotation)> _rest, Dictionary<string, LiveBone> bones, bool still = false)
        => PoseMeshes(meshes, _rest, bones, still, true, default);

    internal static void PoseMeshes(List<BenchMesh> meshes,
        IReadOnlyDictionary<string, (Vector3 Position, Quaternion Rotation)> _rest,
        IReadOnlyDictionary<string, LiveBone> bones, bool still, bool alignHead, CancellationToken cancel)
    {
        // what the head itself does (nodding, turning with the body) is taken out again
        var upright = Matrix4x4.Identity;
        if (alignHead && bones.TryGetValue("j_kao", out var head) && _rest.TryGetValue("j_kao", out var headRest))
            upright = Matrix4x4.CreateTranslation(-head.Model) * Matrix4x4.CreateFromQuaternion(Quaternion.Inverse(head.ModelRotation))
              * Matrix4x4.CreateFromQuaternion(headRest.Rotation) * Matrix4x4.CreateTranslation(headRest.Position);

        foreach (var mesh in meshes)
        {
            cancel.ThrowIfCancellationRequested();
            for (var b = 0; b < mesh.BoneNames.Length; ++b)
            {
                var name = mesh.BoneNames[b];
                if (still)
                {
                    // shown as stored; the bone still counts as the character's when it has it
                    mesh.Known[b] = bones.ContainsKey(name);
                    mesh.Moves[b] = Matrix4x4.Identity;
                }
                else if (bones.TryGetValue(name, out var live) && _rest.TryGetValue(name, out var rest))
                {
                    mesh.Known[b] = true;
                    mesh.Moves[b] = Matrix4x4.CreateTranslation(-rest.Position) * Matrix4x4.CreateFromQuaternion(Quaternion.Inverse(rest.Rotation))
                      * Matrix4x4.CreateScale(live.ModelScale) * Matrix4x4.CreateFromQuaternion(live.ModelRotation) * Matrix4x4.CreateTranslation(live.Model)
                      * upright;
                }
                else
                {
                    // a bone the character does not have: the point stays where it rests
                    mesh.Known[b] = false;
                    mesh.Moves[b] = Matrix4x4.Identity;
                }
            }

            var slots = mesh.Slots;
            for (var v = 0; v < mesh.Rest.Length; ++v)
            {
                var p = mesh.Rest[v];
                var sum = Vector3.Zero;
                var total = 0f;
                for (var k = 0; k < slots; ++k)
                {
                    var w = mesh.Weights[v * slots + k];
                    if (w <= 0)
                        continue;
                    var b = mesh.BoneIndices[v * slots + k];
                    if (b >= mesh.Moves.Length || (!alignHead && !mesh.Known[b]))
                        continue;
                    sum += Vector3.Transform(p, mesh.Moves[b]) * w;
                    total += w;
                }

                // In the full figure, an unsupported joint should never tether
                // cloth to the bind pose. Match the live picker's coverage limit.
                mesh.Now[v] = !alignHead && total < .75f ? new Vector3(float.NaN) : total > 1e-4f ? sum / total : p;
            }

            // smooth normals of the moved mesh
            Array.Clear(mesh.Normals);
            var tris = mesh.Triangles;
            for (var t = 0; t + 2 < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                var n = Vector3.Cross(mesh.Now[b] - mesh.Now[a], mesh.Now[c] - mesh.Now[a]);
                if (!alignHead && !float.IsFinite(n.LengthSquared())) continue;
                mesh.Normals[a] += n;
                mesh.Normals[b] += n;
                mesh.Normals[c] += n;
            }

            for (var v = 0; v < mesh.Normals.Length; ++v)
            {
                var n = mesh.Normals[v];
                mesh.Normals[v] = n.LengthSquared() > 1e-16f ? Vector3.Normalize(n) : Vector3.UnitZ;
            }
        }
    }

    /// <summary> Turns a direction on the workbench into the character's own (the head there is upright, on the character it may not be). </summary>
    public static Vector3 ToCharacter(Vector3 onBench, Dictionary<string, (Vector3 Position, Quaternion Rotation)> _rest, Dictionary<string, LiveBone> bones)
    {
        if (bones.TryGetValue("j_kao", out var head) && _rest.TryGetValue("j_kao", out var headRest))
            return Vector3.Transform(Vector3.Transform(onBench, Quaternion.Inverse(headRest.Rotation)), head.ModelRotation);
        return onBench;
    }
}

/// <summary>
/// The workbench's picture, as numbers: where every point lands on screen for a view, what colour it has, and the
/// triangles that face you, far ones first (painted in that order, nearer ones cover what lies behind). No depth buffer
/// is needed for a head: it has no parts that pass through each other.
/// </summary>
public sealed class BenchView
{
    public Vector2[] Screen = Array.Empty<Vector2>();
    public float[] Depth = Array.Empty<float>();
    public uint[] Colour = Array.Empty<uint>();
    internal FaceAtlas? Atlas;
    internal Vector2[] TextureUvs = [];
    public int[] Tri = Array.Empty<int>();   // three points each, numbered across all meshes
    public int[] Order = Array.Empty<int>(); // triangles, far to near
    public int TriCount;

    private float[] _key = Array.Empty<float>();
    private int[] _offsets = Array.Empty<int>();
    private List<BenchMesh> _meshes = new();
    private Quaternion _view;
    [Flags]
    private enum Tint : byte { None = 0, Hover = 1, Selected = 2, Edited = 4 }
    // Skin indices are bytes. Reuse this palette across meshes and frames.
    private readonly Tint[] _tints = new Tint[byte.MaxValue + 1];

    internal StudioLighting Lighting { get; set; } = StudioLighting.Soft;
    internal float HighlightOpacity { get; set; } = .85f;

    /// <summary>
    /// <paramref name="view"/> turns the head (x right, y up, z towards you); <paramref name="zoom"/> is pixels per
    /// metre. Hover lights the full feature, the selected feature is tinted faintly and edited bones get a shimmer.
    /// </summary>
    public void Project(List<BenchMesh> meshes, Vector3 centre, Quaternion view, Vector2 origin, float zoom, string? lit, string? held,
        Func<string, bool> isChanged, Vector3 accent, Vector3 good)
    {
        ProjectGeometry(meshes, centre, view, origin, zoom);
        Shade(lit, held, isChanged, accent, good);
    }

    // Picking must see this frame's geometry before we shade this frame's hover.
    internal void ProjectGeometry(List<BenchMesh> meshes, Vector3 centre, Quaternion view, Vector2 origin, float zoom)
    {
        _meshes = meshes;
        _view = view;
        var points = meshes.Sum(m => m.Now.Length);
        var corners = meshes.Sum(m => m.Triangles.Length);
        if (Screen.Length < points)
        {
            Screen = new Vector2[points];
            Depth = new float[points];
            Colour = new uint[points];
            TextureUvs = new Vector2[points];
        }

        if (Tri.Length < corners)
        {
            Tri = new int[corners];
            _key = new float[corners / 3];
            Order = new int[corners / 3];
        }

        if (_offsets.Length != meshes.Count)
            _offsets = new int[meshes.Count];

        var at = 0;
        TriCount = 0;
        for (var mi = 0; mi < meshes.Count; ++mi)
        {
            var mesh = meshes[mi];
            _offsets[mi] = at;
            if (Atlas != null)
            {
                if(mesh.AtlasUvs.Length==mesh.Now.Length) mesh.AtlasUvs.CopyTo(TextureUvs,at);
                else TextureUvs.AsSpan(at,mesh.Now.Length).Fill(Atlas.White);
            }
            for (var v = 0; v < mesh.Now.Length; ++v)
            {
                var p = Vector3.Transform(mesh.Now[v] - centre, view);
                Screen[at + v] = origin + new Vector2(p.X, -p.Y) * zoom;
                Depth[at + v] = p.Z;
            }

            // Screen y increases downwards, so front-facing triangles have a negative turn.
            var tris = mesh.Triangles;
            for (var t = 0; t + 2 < tris.Length; t += 3)
            {
                int a = at + tris[t], b = at + tris[t + 1], c = at + tris[t + 2];
                var turn = (Screen[b].X - Screen[a].X) * (Screen[c].Y - Screen[a].Y) - (Screen[b].Y - Screen[a].Y) * (Screen[c].X - Screen[a].X);
                if (turn >= 0)
                    continue;
                Tri[TriCount * 3] = a;
                Tri[TriCount * 3 + 1] = b;
                Tri[TriCount * 3 + 2] = c;
                _key[TriCount] = Depth[a] + Depth[b] + Depth[c];
                Order[TriCount] = TriCount;
                TriCount++;
            }

            at += mesh.Now.Length;
        }

        Array.Sort(_key, Order, 0, TriCount);
    }

    internal void Shade(string? lit, string? held, Func<string, bool> isChanged, Vector3 accent, Vector3 good)
    {
        var hover = lit == null ? default : HighlightRegion.For(lit);
        var selected = held == null ? default : HighlightRegion.For(held);
        var hoverFeature = lit != null && hover.IsAnatomical;
        var heldFeature = held != null && selected.IsAnatomical;
        var keyLight = Vector3.Transform(Lighting.Key, Quaternion.Conjugate(_view));
        for (var mi = 0; mi < _meshes.Count; ++mi)
        {
            var mesh = _meshes[mi];
            var at = _offsets[mi];
            var clay = mesh.Kind == "hair" ? new Vector3(0.44f, 0.41f, 0.42f) : new Vector3(0.82f, 0.75f, 0.71f);
            if (Atlas != null && mesh.AtlasUvs.Length == mesh.Now.Length) clay = Vector3.One;
            int count = Math.Min(mesh.BoneNames.Length, _tints.Length);
            bool any = false;
            for (var b = 0; b < count && HighlightOpacity > 0; ++b)
            {
                var name = mesh.BoneNames[b];
                var region = hoverFeature || heldFeature ? HighlightRegion.For(name) : default;
                var tint = mesh.Known[b] && isChanged(name) ? Tint.Edited : Tint.None;
                if (hoverFeature ? region == hover : name == lit)
                    tint |= Tint.Hover;
                else if (heldFeature ? region == selected : name == held)
                    tint |= Tint.Selected;
                _tints[b] = tint;
                any |= tint != Tint.None;
            }

            var slots = mesh.Slots;
            for (var v = 0; v < mesh.Now.Length; ++v)
            {
                var shade = Lighting.Shade(Vector3.Dot(mesh.Normals[v], keyLight));
                var colour = clay * shade;
                if (any)
                {
                    float wLit = 0, wHeld = 0, wChanged = 0;
                    for (var k = 0; k < slots; ++k)
                    {
                        var w = mesh.Weights[v * slots + k];
                        if (w <= 0)
                            continue;
                        var b = mesh.BoneIndices[v * slots + k];
                        if (b >= count) continue;
                        var tint = _tints[b];
                        if ((tint & Tint.Hover) != 0)
                            wLit += w;
                        else if ((tint & Tint.Selected) != 0)
                            wHeld += w;
                        if ((tint & Tint.Edited) != 0)
                            wChanged += w;
                    }

                    // Sum the actual influences first. This makes the tint continuous
                    // where control passes between two bones of the same feature.
                    if (wChanged > 0)
                        colour = Vector3.Lerp(colour, good * shade, MathF.Min(1f, wChanged) * .35f * HighlightOpacity);
                    if (wHeld > 0)
                    {
                        float strength = heldFeature ? selected.Strength(wHeld) : MathF.Min(1f, wHeld);
                        colour = Vector3.Lerp(colour, accent * shade, strength * .4f * HighlightOpacity);
                    }
                    if (wLit > 0)
                    {
                        float strength = hoverFeature ? hover.Strength(wLit) : MathF.Min(1f, wLit * 1.15f);
                        colour = Vector3.Lerp(colour, accent * (0.45f + 0.55f * shade), strength * HighlightOpacity);
                    }
                }

                Colour[at + v] = 0xFF000000u | (uint)(Math.Clamp(colour.Z, 0, 1) * 255) << 16 | (uint)(Math.Clamp(colour.Y, 0, 1) * 255) << 8 | (uint)(Math.Clamp(colour.X, 0, 1) * 255);
            }
        }
    }

    private readonly record struct SurfacePoint(int Mesh, int A, int B, int C, Vector3 Weights);

    // This view is orthographic. Barycentric interpolation in the canvas gives
    // the same weighting as the gradient drawn between the three vertices.
    private SurfacePoint? PickSurface(Vector2 at)
    {
        for (var i = TriCount - 1; i >= 0; --i)
        {
            var t = Order[i];
            int a = Tri[t * 3], b = Tri[t * 3 + 1], c = Tri[t * 3 + 2];
            Vector2 ab = Screen[b] - Screen[a], ac = Screen[c] - Screen[a], ap = at - Screen[a];
            float area = ab.X * ac.Y - ab.Y * ac.X;
            if (!(area < -1e-8f)) continue;
            float wb = (ap.X * ac.Y - ap.Y * ac.X) / area;
            float wc = (ab.X * ap.Y - ab.Y * ap.X) / area;
            float wa = 1 - wb - wc;
            if (!(wa >= -1e-6f && wb >= -1e-6f && wc >= -1e-6f)) continue;
            if (Atlas != null && !Atlas.Visible(TextureUvs[a]*wa+TextureUvs[b]*wb+TextureUvs[c]*wc)) continue;
            var mi = _meshes.Count - 1;
            while (mi > 0 && _offsets[mi] > a)
                mi--;
            return new(mi, a, b, c, new(wa, wb, wc));
        }

        return null;
    }

    /// <summary>Nearest vertex for callers that need a discrete mesh index.</summary>
    public (BenchMesh Mesh, int Vertex)? Pick(Vector2 at)
    {
        if (PickSurface(at) is not { } spot) return null;
        var corner = spot.A;
        if (Vector2.DistanceSquared(at, Screen[spot.B]) < Vector2.DistanceSquared(at, Screen[corner]))
            corner = spot.B;
        if (Vector2.DistanceSquared(at, Screen[spot.C]) < Vector2.DistanceSquared(at, Screen[corner]))
            corner = spot.C;
        return (_meshes[spot.Mesh], corner - _offsets[spot.Mesh]);
    }

    internal static bool IsSupport(string name) => name is "j_kao" or "j_kubi" or "j_f_face" or "j_sebo_c" or "n_hara" or "n_root";

    /// <summary>Interpolate all contributors at the exact grab position before applying the visibility threshold.</summary>
    internal void PickParts(Vector2 at, List<(string Bone, float Weight)> parts)
    {
        parts.Clear();
        if (PickSurface(at) is not { } spot) return;
        var mesh = _meshes[spot.Mesh];
        void Add(int index, float blend)
        {
            if (blend <= 0) return;
            int offset = (index - _offsets[spot.Mesh]) * mesh.Slots;
            for (int k = 0; k < mesh.Slots; k++)
            {
                var b = mesh.BoneIndices[offset + k];
                var w = mesh.Weights[offset + k] * blend;
                if (!(w > 0) || b >= mesh.Known.Length || !mesh.Known[b]) continue;
                var name = mesh.BoneNames[b];
                int i = 0;
                while (i < parts.Count && parts[i].Bone != name) i++;
                if (i == parts.Count) parts.Add((name, w));
                else parts[i] = (name, parts[i].Weight + w);
            }
        }
        Add(spot.A, spot.Weights.X);
        Add(spot.B, spot.Weights.Y);
        Add(spot.C, spot.Weights.Z);
        parts.RemoveAll(static p => p.Weight < .06f);
        if (parts.Exists(static p => !IsSupport(p.Bone)))
            parts.RemoveAll(static p => IsSupport(p.Bone));
        parts.Sort(static (a, b) => a.Weight == b.Weight
            ? string.CompareOrdinal(a.Bone, b.Bone) : b.Weight.CompareTo(a.Weight));
    }
}
