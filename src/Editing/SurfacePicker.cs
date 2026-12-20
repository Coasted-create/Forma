using System.Numerics;
using Forma.Model;

namespace Forma;

internal readonly record struct SurfaceRay(Vector3 Origin, Vector3 Direction);
internal readonly record struct Influence(string Name, float Weight);
internal sealed record SurfaceHit(float Distance, Vector3 Position, Vector3 Normal, Vector3 A, Vector3 B, Vector3 C,
    Influence[] Weights, string Part)
{
    public string Primary => Weights[0].Name;
    internal int Mesh { get; init; } = -1;
    internal int Triangle { get; init; } = -1;
    internal Vector2 Barycentric { get; init; }
}

// The three values are skin influences at the corners, not flat face colours.
internal readonly record struct SurfacePatch(Vector3 A, Vector3 B, Vector3 C, Vector3 Weights);

/// <summary>
/// A ray is expressed in posed character space, before the character's world transform.
/// Split triangles into spatially coherent blocks offline. A weighted vertex must lie inside
/// the union bounding box of the block transformed by its contributing joints. Only skin
/// vertices of blocks intersected by the ray. No reading of the game's GPU buffers.
/// </summary>
internal sealed partial class SurfacePicker
{
    private readonly List<Skin> _meshes = [];
    public int Vertices { get; private set; }
    public int Triangles { get; private set; }
    public int Tested { get; private set; }
    public int Unmatched { get; private set; }
    public int MeshCount => _meshes.Count;
    public const int MaxVertices = 450_000;
    public const int MaxTriangles = 800_000;
    public int Skipped { get; private set; }

    public bool Add(DecodedMesh mesh, string part, int slot = -1)
    {
        if (mesh.VertexCount < 3 || mesh.Indices.Length < 3 || mesh.Indices.Length % 3 != 0 ||
            Vertices + mesh.VertexCount > MaxVertices || Triangles + mesh.Indices.Length / 3 > MaxTriangles ||
            mesh.Indices.Any(i => i >= mesh.VertexCount) || mesh.BoneNames.Length is < 1 or > 256 ||
            mesh.Weights.Length != mesh.BoneIndices.Length || mesh.Weights.Length % mesh.VertexCount != 0 ||
            mesh.Weights.Length / mesh.VertexCount is < 1 or > 8 || mesh.Weights.Any(w => !float.IsFinite(w) || w < 0 || w > 1) ||
            mesh.Positions.Any(v => !float.IsFinite(v) || Math.Abs(v) > 100))
        {
            Skipped++;
            return false;
        }
        _meshes.Add(new Skin(mesh, part, slot));
        Vertices += mesh.VertexCount;
        Triangles += mesh.Indices.Length / 3;
        return true;
    }

    /// <summary>Keep depth order and separate surfaces even when a hair card and a face share a head joint.</summary>
    public List<SurfaceHit> Pick(SurfaceRay ray, IReadOnlyDictionary<string, (Vector3 Position, Quaternion Rotation)> rest,
        IReadOnlyDictionary<string, LiveBone> pose)
    {
        var hits = new Dictionary<(int Mesh, string Primary, string? Detail), SurfaceHit>();
        Tested = Unmatched = 0;
        if (!float.IsFinite(ray.Origin.LengthSquared()) || !float.IsFinite(ray.Direction.LengthSquared()) || ray.Direction.LengthSquared() < 1e-12f)
            return [];
        ray = ray with { Direction = Vector3.Normalize(ray.Direction) };
        for (int i = 0; i < _meshes.Count; i++)
        {
            var mesh = _meshes[i];
            mesh.Pose(rest, pose);
            Unmatched += mesh.Missing;
            Tested += mesh.Intersect(ray, hits, i);
        }
        return hits.Values.OrderBy(x => x.Distance).ToList();
    }

    /// <summary>Bounded, connected, weight-aware surface highlight following the picked triangle even during a drag.</summary>
    internal Vector3? Highlight(SurfaceHit hit, IReadOnlyDictionary<string, (Vector3 Position, Quaternion Rotation)> rest,
        IReadOnlyDictionary<string, LiveBone> pose, IReadOnlyDictionary<string, float> brush, float radius,
        List<SurfacePatch> output)
    {
        output.Clear();
        if (hit.Mesh < 0 || hit.Mesh >= _meshes.Count || radius <= 0 || !float.IsFinite(radius)) return null;
        var mesh = _meshes[hit.Mesh];
        mesh.Pose(rest, pose);
        return mesh.Highlight(hit, brush, radius, output);
    }

    private readonly record struct Block(int Start, int End, Vector3 Centre, Vector3 Half, byte[] Bones);
    private sealed partial class Skin
    {
        private readonly string _part;
        private readonly int _slot, _materialIndex;
        private readonly float[] _uv;
        private readonly Vector3[] _bind, _posed;
        private readonly ushort[] _indices;
        private readonly string[] _names;
        private readonly int _slots;
        private readonly byte[] _bones;
        private readonly float[] _weights;
        private readonly int[] _stamps;
        private readonly int[] _firstCorner, _nextCorner;
        private readonly Queue<int> _queue = new(320);
        private readonly HashSet<int> _visited = new(360);
        private readonly Matrix4x4[] _transforms;
        private readonly bool[] _known;
        private readonly List<Block> _blocks = [];
        private int _revision = 1;
        public int Missing { get; private set; }

        public Skin(DecodedMesh source, string part, int slot)
        {
            _part = part;
            _slot = slot;
            _materialIndex = source.MaterialIndex;
            _uv = source.Uvs.Length == source.VertexCount * 2 ? source.Uvs : [];
            _names = source.BoneNames;
            _regions = Array.ConvertAll(_names, HighlightRegion.For);
            _inRegion = new bool[_names.Length];
            _weights = source.Weights;
            _slots = _weights.Length / source.VertexCount;
            _bones = source.BoneIndices;
            _transforms = new Matrix4x4[_names.Length];
            _known = new bool[_names.Length];
            _bind = new Vector3[source.VertexCount];
            _posed = new Vector3[_bind.Length];
            _stamps = new int[_bind.Length];
            _indices = new ushort[source.Indices.Length];
            for (var i = 0; i < _bind.Length; i++)
                _bind[i] = new Vector3(source.Positions.AsSpan(i * 3, 3));
            var faces = new (Vector3 Centre, int Offset)[source.Indices.Length / 3];
            for (var i = 0; i < faces.Length; i++)
                faces[i] = ((_bind[source.Indices[3 * i]] + _bind[source.Indices[3 * i + 1]] + _bind[source.Indices[3 * i + 2]]) / 3, i * 3);
            Split(0, faces.Length);
            // Reverse links from vertices to the adjacent triangles, built off-thread.
            _firstCorner = new int[_bind.Length];
            Array.Fill(_firstCorner, -1);
            _nextCorner = new int[_indices.Length];
            for (int i = 0; i < _indices.Length; i++)
            {
                var vertex = _indices[i];
                _nextCorner[i] = _firstCorner[vertex];
                _firstCorner[vertex] = i;
            }

            void Split(int start, int end)
            {
                var min = new Vector3(float.MaxValue);
                var max = new Vector3(float.MinValue);
                if (end - start > 112)
                {
                    for (int i = start; i < end; i++)
                    {
                        min = Vector3.Min(min, faces[i].Centre);
                        max = Vector3.Max(max, faces[i].Centre);
                    }
                    var span = max - min;
                    var axis = span.X > span.Y ? 0 : 1;
                    if (span.Z > span[axis]) axis = 2;
                    Array.Sort(faces, start, end - start, Comparer<(Vector3 Centre, int Offset)>.Create((a, b) => a.Centre[axis].CompareTo(b.Centre[axis])));
                    int mid = (start + end) / 2;
                    Split(start, mid);
                    Split(mid, end);
                    return;
                }
                var used = new HashSet<byte>();
                for (int i = start; i < end; i++)
                    for (int corner = 0; corner < 3; corner++)
                    {
                        var v = _indices[3 * i + corner] = source.Indices[faces[i].Offset + corner];
                        min = Vector3.Min(min, _bind[v]);
                        max = Vector3.Max(max, _bind[v]);
                        for (var j = v * _slots; j < (v + 1) * _slots; j++)
                            if (_weights[j] > 0 && _bones[j] < _names.Length)
                                used.Add(_bones[j]);
                    }
                if (used.Count > 0)
                    _blocks.Add(new(start * 3, end * 3, (max + min) * 0.5f, (max - min) * 0.5f + new Vector3(1e-6f), [.. used]));
            }
        }

        public void Pose(IReadOnlyDictionary<string, (Vector3 Position, Quaternion Rotation)> rest,
            IReadOnlyDictionary<string, LiveBone> pose)
        {
            Missing = 0;
            var changed = false;
            for (var i = 0; i < _names.Length; i++)
            {
                var name = _names[i];
                if (!pose.TryGetValue(name, out var live) || !rest.TryGetValue(name, out var bind))
                {
                    changed |= _known[i];
                    _known[i] = false;
                    Missing++;
                    continue;
                }
                var m = Matrix4x4.CreateTranslation(-bind.Position)
                    * Matrix4x4.CreateFromQuaternion(Quaternion.Inverse(bind.Rotation))
                    * Matrix4x4.CreateScale(live.ModelScale)
                    * Matrix4x4.CreateFromQuaternion(live.ModelRotation)
                    * Matrix4x4.CreateTranslation(live.Model);
                changed |= !_known[i] || _transforms[i] != m;
                _transforms[i] = m;
                _known[i] = true;
            }
            if (changed && ++_revision == int.MaxValue)
            {
                Array.Clear(_stamps);
                _revision = 1;
            }
        }

        private Vector3 Point(int index)
        {
            if (_stamps[index] == _revision) return _posed[index];
            var total = 0f;
            var p = Vector3.Zero;
            for (int j = index * _slots; j < (index + 1) * _slots; j++)
            {
                var b = _bones[j];
                var w = _weights[j];
                if (w == 0 || b >= _known.Length || !_known[b]) continue;
                p += Vector3.Transform(_bind[index], _transforms[b]) * w;
                total += w;
            }
            _stamps[index] = _revision;
            return _posed[index] = total >= 0.75f ? p / total : new Vector3(float.NaN);
        }

        private bool PosedBounds(Block block, out Vector3 min, out Vector3 max)
        {
            min = new Vector3(float.MaxValue);
            max = new Vector3(float.MinValue);
            foreach (var b in block.Bones)
            {
                if (!_known[b]) continue;
                ref var m = ref _transforms[b];
                var c = Vector3.Transform(block.Centre, m);
                var r = Vector3.Abs(new Vector3(m.M11, m.M12, m.M13)) * block.Half.X
                      + Vector3.Abs(new Vector3(m.M21, m.M22, m.M23)) * block.Half.Y
                      + Vector3.Abs(new Vector3(m.M31, m.M32, m.M33)) * block.Half.Z;
                min = Vector3.Min(min, c - r);
                max = Vector3.Max(max, c + r);
            }
            return min.X <= max.X;
        }

        private bool Overlaps(Block block, SurfaceRay ray)
        {
            if (!PosedBounds(block, out var min, out var max)) return false;
            float near = 0, far = float.MaxValue;
            for (var k = 0; k < 3; k++)
            {
                var d = ray.Direction[k];
                var o = ray.Origin[k];
                if (Math.Abs(d) < 1e-9f)
                {
                    if (o < min[k] || o > max[k]) return false;
                    continue;
                }
                var a = (min[k] - o) / d;
                var b = (max[k] - o) / d;
                near = MathF.Max(near, MathF.Min(a, b));
                far = MathF.Min(far, MathF.Max(a, b));
                if (near > far) return false;
            }
            return true;
        }

        public Vector3? Highlight(SurfaceHit hit, IReadOnlyDictionary<string, float> brush, float radius, List<SurfacePatch> output)
        {
            int index = hit.Triangle;
            if (index < 0 || index > _indices.Length - 3 || index % 3 != 0) return null;
            Vector3 Vertex(int corner) => Point(_indices[corner]);
            float InfluenceAt(int corner)
            {
                var vertex = _indices[corner];
                float influence = 0;
                for (int j = vertex * _slots; j < (vertex + 1) * _slots; j++)
                {
                    var id = _bones[j];
                    if (id < _names.Length && _known[id] && _weights[j] > 0)
                        influence += _weights[j] * brush.GetValueOrDefault(_names[id]);
                }
                return Math.Clamp(influence, 0, 1);
            }
            var center = Vertex(index) * (1 - hit.Barycentric.X - hit.Barycentric.Y) +
                Vertex(index + 1) * hit.Barycentric.X + Vertex(index + 2) * hit.Barycentric.Y;
            if (!float.IsFinite(center.LengthSquared())) return null;
            var front = Vector3.Normalize(Vector3.Cross(Vertex(index + 1) - Vertex(index), Vertex(index + 2) - Vertex(index)));
            _queue.Clear();
            _visited.Clear();
            _queue.Enqueue(index);
            _visited.Add(index);
            while (_queue.TryDequeue(out var i) && output.Count < 160)
            {
                var a = Vertex(i);
                var b = Vertex(i + 1);
                var c = Vertex(i + 2);
                var normal = Vector3.Cross(b - a, c - a);
                if (!(Vector3.Dot(normal, front) > normal.Length() * .15f)) continue;
                // Include partially covered faces. The smooth mask clips the actual samples
                // to the radius, so movement across an edge never switches a whole face on.
                var distances = new Vector3(Vector3.DistanceSquared(a, center), Vector3.DistanceSquared(b, center),
                    Vector3.DistanceSquared(c, center));
                if (Math.Max(distances.X, Math.Max(distances.Y, distances.Z)) > 4 * radius * radius) continue;
                if (i != index && Math.Min(distances.X, Math.Min(distances.Y, distances.Z)) > radius * radius) continue;
                var weights = new Vector3(InfluenceAt(i), InfluenceAt(i + 1), InfluenceAt(i + 2));
                if (weights.LengthSquared() < .000001f) continue;
                output.Add(new(a, b, c, weights));
                for (int k = i; k < i + 3; k++)
                {
                    int links = 0;
                    for (int j = _firstCorner[_indices[k]]; j >= 0 && _visited.Count < 360 && links++ < 80; j = _nextCorner[j])
                    {
                        int adjacent = j - j % 3;
                        if (_visited.Add(adjacent)) _queue.Enqueue(adjacent);
                    }
                }
            }
            return center;
        }

        public int Intersect(SurfaceRay ray, Dictionary<(int Mesh, string Primary, string? Detail), SurfaceHit> hits, int meshIndex)
        {
            int tested = 0;
            foreach (var block in _blocks)
            {
                if (!Overlaps(block, ray)) continue;
                tested += (block.End - block.Start) / 3;
                for (int i = block.Start; i < block.End; i += 3)
                {
                    var a = Point(_indices[i]);
                    var b = Point(_indices[i + 1]);
                    var c = Point(_indices[i + 2]);
                    var edge = b - a;
                    var other = c - a;
                    var p = Vector3.Cross(ray.Direction, other);
                    var det = Vector3.Dot(edge, p);
                    if (MathF.Abs(det) < 1e-12f || !float.IsFinite(det)) continue;
                    var t = ray.Origin - a;
                    var u = Vector3.Dot(t, p) / det;
                    if (u < -1e-5f || u > 1.00001f) continue;
                    var q = Vector3.Cross(t, edge);
                    var v = Vector3.Dot(ray.Direction, q) / det;
                    if (v < -1e-5f || u + v > 1.00001f) continue;
                    var d = Vector3.Dot(other, q) / det;
                    if (d <= 0 || !float.IsFinite(d)) continue;
                    var weights = new Dictionary<string, float>(StringComparer.Ordinal);
                    Mix(_indices[i], 1 - u - v);
                    Mix(_indices[i + 1], u);
                    Mix(_indices[i + 2], v);
                    var total = weights.Values.Sum();
                    if (total < 0.01f) continue;
                    var ranked = weights.OrderByDescending(x => x.Value).Select(x => new Influence(x.Key, x.Value / total)).ToArray();
                    var primary = ranked[0].Name;
                    // Some mods put a rigid overlay and the weighted skin in the very same mesh.
                    var detail = AnatomyGroups.IsHeadRoot(primary)
                        ? ranked.FirstOrDefault(w => w.Weight >= SurfaceTargets.MinWeight && AnatomyGroups.IsFeature(w.Name)).Name
                        : null;
                    var key = (meshIndex, primary, detail);
                    if (hits.TryGetValue(key, out var old) && old.Distance <= d) continue;
                    var normal = Vector3.Normalize(Vector3.Cross(edge, other));
                    if (Vector3.Dot(normal, ray.Direction) > 0) normal = -normal;
                    hits[key] = new SurfaceHit(d, ray.Origin + ray.Direction * d, normal, a, b, c, ranked, _part)
                    { Mesh = meshIndex, Triangle = i, Barycentric = new Vector2(u, v) };
                    void Mix(int index, float factor)
                    {
                        for (var j = index * _slots; j < (index + 1) * _slots; j++)
                        {
                            var bone = _bones[j];
                            if (bone >= _known.Length || !_known[bone] || factor * _weights[j] <= 0) continue;
                            var name = _names[bone];
                            weights[name] = weights.GetValueOrDefault(name) + factor * _weights[j];
                        }
                    }
                }
            }
            return tested;
        }
    }
}
