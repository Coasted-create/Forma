using System.Numerics;

namespace Forma;

internal sealed record ContactPair(string First, string Second, int Crossings);
internal sealed record ContactReport(int Meshes, int Checks, bool Limited, ContactPair[] Pairs)
{
    public SectionWidths[] WidthsMm { get; init; } = [];
}

/// <summary>Find edge crossings between separate posed meshes. An overlap is a place
/// to inspect, since equipment joins and alpha cards may intersect intentionally.</summary>
internal static class IntersectionReview
{
    private readonly record struct Tri(Vector3 A, Vector3 B, Vector3 C)
    {
        internal Vector3 Min => Vector3.Min(A, Vector3.Min(B, C));
        internal Vector3 Max => Vector3.Max(A, Vector3.Max(B, C));
        internal bool Crosses(Tri other) => Edge(other.A, other.B) || Edge(other.B, other.C) || Edge(other.C, other.A)
            || other.Edge(A, B) || other.Edge(B, C) || other.Edge(C, A);
        private bool Edge(Vector3 start, Vector3 end)
        {
            var dir = end - start;
            var p = Vector3.Cross(dir, C - A);
            var determinant = Vector3.Dot(B - A, p);
            if (Math.Abs(determinant) <= 1e-13f) return false;
            var u = Vector3.Dot(start - A, p) / determinant;
            if (u <= .0001f || u >= .9999f) return false;
            var q = Vector3.Cross(start - A, B - A);
            var v = Vector3.Dot(dir, q) / determinant;
            if (v <= .0001f || u + v >= .9999f) return false;
            var t = Vector3.Dot(C - A, q) / determinant;
            return t is > .0001f and < .9999f;
        }
    }

    // SurfacePicker already stores triangles in spatially coherent blocks.
    private sealed class Node
    {
        internal Vector3 Min = new(float.MaxValue), Max = new(float.MinValue);
        internal Node? Left, Right;
        internal readonly int First, End;
        internal Node(Tri[] triangles, int first, int end)
        {
            First = first; End = end;
            if (end - first > 12)
            {
                var mid = (first + end) / 2;
                Left = new(triangles, first, mid);
                Right = new(triangles, mid, end);
                Min = Vector3.Min(Left.Min, Right.Min);
                Max = Vector3.Max(Left.Max, Right.Max);
            }
            else for (int i = first; i < end; i++)
            {
                Min = Vector3.Min(Min, triangles[i].Min);
                Max = Vector3.Max(Max, triangles[i].Max);
            }
        }
    }

    private static bool Disjoint(Vector3 a, Vector3 b) => a.X < b.X || a.Y < b.Y || a.Z < b.Z;
    internal static ContactReport Scan(List<BenchMesh> meshes, CancellationToken token)
    {
        var trees = new List<(string Kind, Tri[] Tris, Node Root)>();
        var counts = new Dictionary<(string A, string B), int>();
        var checks = 0;
        var budget = 5_000_000;
        foreach (var mesh in meshes)
        {
            token.ThrowIfCancellationRequested();
            var indices = mesh.Triangles;
            var tris = new Tri[indices.Length / 3];
            int used = 0;
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                var t = new Tri(mesh.Now[indices[i]], mesh.Now[indices[i + 1]], mesh.Now[indices[i + 2]]);
                if (float.IsFinite(t.A.LengthSquared() + t.B.LengthSquared() + t.C.LengthSquared()))
                    tris[used++] = t;
            }
            if (used == 0) continue;
            var root = new Node(tris, 0, used);
            foreach (var prior in trees)
            {
                token.ThrowIfCancellationRequested();
                var hits = 0;
                Visit(root, prior.Root);
                if (hits != 0)
                {
                    var key = string.CompareOrdinal(mesh.Kind, prior.Kind) < 0 ? (mesh.Kind, prior.Kind) : (prior.Kind, mesh.Kind);
                    counts[key] = counts.GetValueOrDefault(key) + hits;
                }
                if (budget <= 0) break;

                void Visit(Node a, Node b)
                {
                    if (budget-- <= 0 || Disjoint(a.Max, b.Min) || Disjoint(b.Max, a.Min)) return;
                    if ((budget & 2047) == 0) token.ThrowIfCancellationRequested();
                    if (a.Left != null && (b.Left == null || a.End - a.First >= b.End - b.First))
                    { Visit(a.Left, b); Visit(a.Right!, b); return; }
                    if (b.Left != null) { Visit(a, b.Left); Visit(a, b.Right!); return; }
                    for (int j = a.First; j < a.End; j++)
                    for (int k = b.First; k < b.End; k++)
                    {
                        if (--budget <= 0) return;
                        var x = tris[j]; var y = prior.Tris[k];
                        if (Disjoint(x.Max, y.Min) || Disjoint(y.Max, x.Min)) continue;
                        checks++;
                        if (x.Crosses(y)) hits++;
                    }
                }
            }
            trees.Add((mesh.Kind, tris, root));
            if (budget <= 0) break;
        }
        return new(trees.Count, checks, budget <= 0, counts.OrderByDescending(x => x.Value)
            .Select(x => new ContactPair(x.Key.A, x.Key.B, x.Value)).Take(12).ToArray());
    }
}
