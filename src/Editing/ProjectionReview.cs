using System.Numerics;

namespace Forma;

internal sealed record SectionWidths(string Region, float Front, float Left45, float Side, float Right45);

/// <summary>Intersect the actual posed triangles with planes through rig landmarks.
/// Four orthographic widths describe the same pose without moving the game camera.</summary>
internal static class ProjectionReview
{
    internal static SectionWidths[] Measure(List<BenchMesh> meshes, IReadOnlyDictionary<string, LiveBone> pose,
        IReadOnlyDictionary<string, (Vector3 Position, Quaternion Rotation)> rest, CancellationToken token)
    {
        var result = new List<SectionWidths>();
        foreach (var (group, joint, bone, part) in new[]
        {
            ("eyes", "j_f_eye_l", "j_kao", "face"), ("nose", "j_f_hana_l", "j_kao", "face"),
            ("lips", "j_f_uslip_l", "j_kao", "face"), ("waist", "j_sebo_a", "j_kosi", "body"),
            ("hips", "j_kosi", "j_kosi", "body"), ("chest", "j_mune_l", "j_sebo_c", "body")
        })
        {
            if (!pose.TryGetValue(joint, out var pivot) || !pose.TryGetValue(bone, out var axis) ||
                !rest.TryGetValue(bone, out var stand)) continue;
            var upright = stand.Rotation * Quaternion.Inverse(axis.ModelRotation);
            var min = new Vector4(float.MaxValue);
            var max = new Vector4(float.MinValue);
            foreach (var mesh in meshes)
            {
                if (mesh.Kind != part) continue;
                token.ThrowIfCancellationRequested();
                var points = new Vector3[mesh.Now.Length];
                for (int i = 0; i < points.Length; i++)
                    points[i] = Vector3.Transform(mesh.Now[i] - pivot.Model, upright);
                var index = mesh.Triangles;
                for (int i = 0; i + 2 < index.Length; i += 3)
                {
                    var a = points[index[i]]; var b = points[index[i+1]]; var c = points[index[i+2]];
                    if (Math.Min(a.Y, Math.Min(b.Y, c.Y)) > 0 || Math.Max(a.Y, Math.Max(b.Y, c.Y)) < 0) continue;
                    Slice(a,b); Slice(b,c); Slice(c,a);
                }
            }
            if (max.X <= min.X) continue;
            var span = (max - min) * 1000;
            result.Add(new(group, MathF.Round(span.X,1), MathF.Round(span.Y,1), MathF.Round(span.Z,1), MathF.Round(span.W,1)));

            void Slice(Vector3 a, Vector3 b)
            {
                if (a.Y * b.Y > 0 || !float.IsFinite(a.LengthSquared() + b.LengthSquared())) return;
                var p = a.Y == b.Y ? a : Vector3.Lerp(a,b, a.Y / (a.Y - b.Y));
                const float diagonal = .70710678f;
                var widths = new Vector4(p.X, (p.X - p.Z) * diagonal, p.Z, (p.X + p.Z) * diagonal);
                min = Vector4.Min(min, widths);
                max = Vector4.Max(max, widths);
            }
        }
        return result.ToArray();
    }
}
