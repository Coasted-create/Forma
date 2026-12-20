using System.Numerics;
using System.Text;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Forma.Model;

/// <summary>Fit shared equipment to the wearer's reference skeleton before posing it.
/// Only decoded vertex arrays are changed. All live transforms still come from the rig.</summary>
internal sealed class EquipmentFit
{
    internal const string GamePath = "chara/xls/bonedeformer/human.pbd";
    private readonly Dictionary<ushort, Dictionary<string, Matrix4x4>> _from = [];

    internal static ushort ModelRace(string path)
    {
        var leaf = path.AsSpan()[(path.AsSpan().LastIndexOfAny('/', '\\') + 1)..];
        if (leaf.Length < 11 || leaf[0] is not ('c' or 'C') || leaf[5] is not ('e' or 'E' or 'a' or 'A' or 'b' or 'B')
            || leaf[10] != '_' || leaf[1..5].ContainsAnyExceptInRange('0', '9')
            || leaf[6..10].ContainsAnyExceptInRange('0', '9')) return 0;
        return ushort.Parse(leaf[1..5], System.Globalization.CultureInfo.InvariantCulture);
    }

    // PBD maps each race to a tree node. Its palette transforms the parent's bind
    // coordinates into this node's. Compose up to the requested ancestor only.
    internal static EquipmentFit? Read(byte[]? data, ushort wearer)
    {
        if (data == null || data.Length is < 24 or > 8 * 1024 * 1024 || wearer == 0) return null;
        var bytes = data.AsSpan();
        int count = ReadInt32LittleEndian(bytes);
        if (count is <= 0 or > 256 || bytes.Length < 4 + 20 * count) return null;
        var nodes = new (ushort Race, ushort Parent, int Offset)[count];
        var races = new HashSet<ushort>();
        int at = -1;
        for (int i = 0; i < count; i++)
        {
            var row = bytes[(4 + 12 * i)..];
            ushort race = ReadUInt16LittleEndian(row), node = ReadUInt16LittleEndian(row[2..]);
            if (node >= count || race == 0 || !races.Add(race)) return null;
            var tree = bytes[(4 + 12 * count + 8 * node)..];
            if (ReadUInt16LittleEndian(tree[6..]) != i) return null;
            nodes[node] = (race, ReadUInt16LittleEndian(tree), ReadInt32LittleEndian(row[4..]));
            if (race == wearer) at = node;
        }
        if (at < 0) return null;
        var fit = new EquipmentFit();
        var visited = new HashSet<int>();
        Dictionary<string, Matrix4x4>? child = null;
        while (visited.Add(at))
        {
            var (_, parent, offset) = nodes[at];
            if (parent == ushort.MaxValue) return fit;
            if (parent >= count || offset < 4 + 20 * count || offset > bytes.Length - 4) return null;
            var step = Palette(bytes[offset..]);
            if (step == null) return null;
            if (child != null)
            {
                // System.Numerics uses row vectors. Apply the ancestor first.
                foreach (var (bone, current) in child)
                    step[bone] = step.GetValueOrDefault(bone, Matrix4x4.Identity) * current;
            }
            child = step;
            fit._from.Add(nodes[parent].Race, step);
            at = parent;
        }
        return null;
    }

    private static Dictionary<string, Matrix4x4>? Palette(ReadOnlySpan<byte> table)
    {
        int count = ReadInt32LittleEndian(table);
        if (count is < 1 or > 2048) return null;
        int start = 4 + ((2 * count + 3) & ~3);
        int names = start + 48 * count;
        if (names >= table.Length) return null;
        var matrices = new Dictionary<string, Matrix4x4>(count, StringComparer.Ordinal);
        Span<float> t = stackalloc float[12];
        for (int i = 0; i < count; i++)
        {
            int offset = ReadUInt16LittleEndian(table[(4 + i * 2)..]);
            if (offset < names || offset >= table.Length) return null;
            var name = table.Slice(offset, Math.Min(256, table.Length - offset));
            int length = name.IndexOf((byte)0);
            if (length <= 0 || name[..length].ContainsAnyExceptInRange((byte)32, (byte)126)) return null;
            var matrix = table[(start + i * 48)..];
            for (int j = 0; j < 12; j++)
            {
                t[j] = ReadSingleLittleEndian(matrix[(j * 4)..]);
                if (!float.IsFinite(t[j]) || MathF.Abs(t[j]) > 100) return null;
            }
            // Three packed affine rows, including translation.
            if (!matrices.TryAdd(Encoding.ASCII.GetString(name[..length]), new(
                t[0], t[4], t[8], 0, t[1], t[5], t[9], 0, t[2], t[6], t[10], 0, t[3], t[7], t[11], 1))) return null;
        }
        return matrices;
    }

    internal bool Supports(ushort source) => _from.ContainsKey(source);

    internal void Apply(DecodedMesh mesh, ushort source, IReadOnlyDictionary<string, string?>? parents)
    {
        if (!_from.TryGetValue(source, out var map) || mesh.VertexCount == 0 || mesh.Weights.Length == 0) return;
        var palette = new Matrix4x4[mesh.BoneNames.Length];
        for (int i = 0; i < palette.Length; i++)
        {
            // Extra rig bones often aren't listed in the base game's palette.
            // Follow their own parent chain, never a spatially nearby limb.
            string? bone = mesh.BoneNames[i];
            palette[i] = Matrix4x4.Identity;
            for (int depth = 0; depth < 64 && bone != null; depth++)
            {
                if (map.TryGetValue(bone, out var transform)) { palette[i] = transform; break; }
                bone = parents?.GetValueOrDefault(bone);
            }
        }
        int slots = mesh.Weights.Length / mesh.VertexCount;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            var point = mesh.Positions.AsSpan(i * 3, 3);
            var original = new Vector3(point);
            var sum = Vector3.Zero;
            float total = 0;
            for (int j = i * slots; j < (i + 1) * slots; j++)
            {
                int bone = mesh.BoneIndices[j];
                float weight = mesh.Weights[j];
                if (weight <= 0 || bone >= palette.Length) continue;
                sum += Vector3.Transform(original, palette[bone]) * weight;
                total += weight;
            }
            if (total > 0) (sum / total).CopyTo(point);
        }
        // The studio and picker both recompute normals from the posed triangles.
    }
}
