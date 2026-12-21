using System.Numerics;

namespace Forma;

internal sealed record ContactRegion(string Area,int Slot,int Crossings);
internal sealed record ContactPair(string First, string Second, int Crossings);
internal sealed record ContactReport(int Meshes, int Checks, bool Limited, ContactPair[] Pairs)
{
    public ContactRegion[] Regions { get; init; }=[];
    public SectionWidths[] WidthsMm { get; init; } = [];
}

/// <summary>Find edge crossings between separate posed meshes. An overlap is a place
/// to inspect, since equipment joins and alpha cards may intersect intentionally.</summary>
internal static class IntersectionReview
{
    private enum Area : byte { None,Chest,Waist,Hips,Thighs,Tail }
    private static Area Classify(string bone)
    {
        if(bone is "j_sebo_c" or "j_sebo_b" || bone.Contains("mune",StringComparison.Ordinal))return Area.Chest;
        if(bone=="j_sebo_a")return Area.Waist;
        if(bone is "j_kosi" or "n_hara" || bone.Contains("shiri",StringComparison.Ordinal))return Area.Hips;
        if(bone.StartsWith("j_asi_a_",StringComparison.Ordinal) || bone.Contains("daitai",StringComparison.Ordinal))return Area.Thighs;
        if(bone.StartsWith("n_sippo",StringComparison.Ordinal) || AnatomyGroups.GroupOf(bone)=="tail")return Area.Tail;
        return Area.None;
    }

    private static Area WeightedArea(BenchMesh mesh,Area[] regions,int offset)
    {
        if(mesh.Slots<=0 || regions.Length==0)return Area.None;
        Span<float> sums=stackalloc float[6];
        sums.Clear();
        for(int i=offset;i<offset+3;i++)
        {
            int start=mesh.Triangles[i]*mesh.Slots;
            for(int j=start;j<start+mesh.Slots && j<mesh.BoneIndices.Length && j<mesh.Weights.Length;j++)
            {
                int index=mesh.BoneIndices[j];
                if(index<regions.Length)sums[(int)regions[index]]+=mesh.Weights[j];
            }
        }
        int best=0;
        for(int i=1;i<sums.Length;i++)if(sums[i]>sums[best])best=i;
        return (Area)best;
    }

    private readonly record struct Tri(Vector3 A, Vector3 B, Vector3 C,Area Region)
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
        var trees = new List<(string Kind,int Slot, Tri[] Tris, Node Root)>();
        var regions=new Dictionary<(Area Area,int Slot),int>();
        var counts = new Dictionary<(string A, string B), int>();
        var checks = 0;
        var budget = 5_000_000;
        // Spend the bounded geometry budget on equipment and the tail before
        // decorative hair cards. Body-body reports retain the exact equipment slot.
        foreach (var mesh in meshes.OrderBy(x=>x.Kind=="body"?0:1))
        {
            token.ThrowIfCancellationRequested();
            var indices = mesh.Triangles;
            var areas=Array.ConvertAll(mesh.BoneNames,Classify);
            var tris = new Tri[indices.Length / 3];
            int used = 0;
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                if((i&8191)==0)token.ThrowIfCancellationRequested();
                var t = new Tri(mesh.Now[indices[i]], mesh.Now[indices[i + 1]], mesh.Now[indices[i + 2]],WeightedArea(mesh,areas,i));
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
                        if (!x.Crosses(y))continue;
                        hits++;
                        if(mesh.Kind is "face" or "hair" || prior.Kind is "face" or "hair")continue;
                        Count(x.Region,prior.Slot,mesh.Slot);
                        if(x.Region!=y.Region)Count(y.Region,mesh.Slot,prior.Slot);
                    }
                }
            }
            trees.Add((mesh.Kind,mesh.Slot,tris,root));
            if (budget <= 0) break;
        }
        return new(trees.Count, checks, budget <= 0, counts.OrderByDescending(x => x.Value)
            .Select(x => new ContactPair(x.Key.A, x.Key.B, x.Value)).Take(12).ToArray())
        {
            Regions=regions.OrderByDescending(x=>x.Value).Select(x=>new ContactRegion(x.Key.Area.ToString().ToLowerInvariant(),
                x.Key.Slot,x.Value)).ToArray()
        };

        void Count(Area area,int opposite,int own)
        {
            if(area==Area.None)return;
            int slot=opposite is >=0 and <=9 ? opposite : own is >=0 and <=9 ? own : -1;
            if(slot<0)return;
            var key=(area,slot);
            regions[key]=regions.GetValueOrDefault(key)+1;
        }
    }
}
