using System.Numerics;

namespace Forma;

internal sealed record ShapeSummary(Dictionary<string, float> SpansMm, string[] NearLimits,
    string[] AsymmetricPairs, string[] Stacked, int PairsMeasured, int ControlsChanged);
internal sealed record MovementRange(int Samples, Dictionary<string, float[]> RangesMm);

internal sealed class ExpressionSample
{
    private readonly Dictionary<string, float[]> _ranges = new();
    private int _frames;

    internal void Measure(IReadOnlyDictionary<string, Vector3> anchors)
    {
        bool any = false;
        Pair("leftLids", "j_f_mabup_01_l", "j_f_mabdn_01_l");
        Pair("rightLids", "j_f_mabup_01_r", "j_f_mabdn_01_r");
        Pair("leftLips", "j_f_ulip_01_l", "j_f_dlip_01_l");
        Pair("rightLips", "j_f_ulip_01_r", "j_f_dlip_01_r");
        Pair("mouthWidth", "j_f_uslip_l", "j_f_uslip_r");
        if (any) ++_frames;
        void Pair(string key, string a, string b)
        {
            if (!anchors.TryGetValue(a, out var from) || !anchors.TryGetValue(b, out var to)) return;
            var distance = MathF.Round(1000 * Vector3.Distance(from, to), 2);
            if (!float.IsFinite(distance)) return;
            if (!_ranges.TryGetValue(key, out var span)) _ranges.Add(key, span = [distance, distance]);
            span[0] = Math.Min(span[0], distance);
            span[1] = Math.Max(span[1], distance);
            any = true;
        }
    }
    internal MovementRange Result() => new(_frames, _ranges);
}

public sealed partial class Sculptor
{
    internal (long Revision, ContactReport Result)? LastScan;
    internal (long Revision, MovementRange Result)? LastExpression;
    internal object ShapeReview() => new
    {
        shape = AnalyzeShape(),
        intersections = LastScan?.Revision == Revision ? LastScan.Value.Result : null,
        expression = LastExpression?.Revision == Revision ? LastExpression.Value.Result : null,
    };

    internal ShapeSummary AnalyzeShape()
    {
        var spans = new Dictionary<string, float>();
        Measure("eyes", "j_f_eye_l", "j_f_eye_r");
        Measure("nose", "j_f_hana_l", "j_f_hana_r");
        Measure("mouth", "j_f_uslip_l", "j_f_uslip_r");
        Measure("shoulders", "j_ude_a_l", "j_ude_a_r");
        Measure("hips", "j_asi_a_l", "j_asi_a_r");
        Measure("trunk", "j_kosi", "j_kubi");
        Measure("leftThigh", "j_asi_a_l", "j_asi_b_l");
        Measure("rightThigh", "j_asi_a_r", "j_asi_b_r");
        // A short tail can require large inverse scales on children. Compare
        // the intended sizes against the limits before that compensation.
        var tailValues = new Dictionary<string,TransformValue>(StringComparer.Ordinal);
        var now = ComposeLayers(Document,Document.Layers,(name,value,cap) =>
        {
            if (cap.HasValue) tailValues[name]=value;
        });
        var changes = new Dictionary<string, TransformValue>();
        var near = new List<string>();
        var asymmetric = new List<string>();
        foreach (var p in now.Properties())
        {
            if (!Supported(p.Name)) continue;
            var baseline = TransformValue.Read(_base[p.Name]);
            var value = tailValues.TryGetValue(p.Name,out var planned) ? planned : TransformValue.Read(p.Value);
            if (value == baseline || baseline.Size.X <= 0 || baseline.Size.Y <= 0 || baseline.Size.Z <= 0) continue;
            var delta = value.RelativeTo(baseline);
            if (!delta.IsFinite) continue;
            changes.Add(p.Name, delta);
            var (move, turn, scale) = ConstraintService.Range(p.Name,TailLimit(p.Name));
            var threshold = 1 + .92f * (scale - 1);
            if (delta.Move.Length() >= move * .92f || Vector3.Abs(delta.Turn).MaxComponent() >= turn * .92f ||
                delta.Size.MaxComponent() >= threshold || Math.Min(delta.Size.X, Math.Min(delta.Size.Y, delta.Size.Z)) <= 1 / threshold)
                near.Add(p.Name);
        }
        int pairs = 0;
        var seen = new HashSet<string>();
        foreach (var (name, left) in changes)
        {
            if (Tail?.Contains(name) == true || !seen.Add(name) || SculptBones.MirrorOf(name) is not { } other || !Live.TryGetValue(other, out var b)) continue;
            seen.Add(other);
            pairs++;
            var right = changes.GetValueOrDefault(other, TransformValue.Identity);
            var ar = Stand(Live[name]); var br = Stand(b);
            var m = Vector3.Transform(left.Move, ar);
            var skew = Vector3.Distance(m with { X = -m.X }, Vector3.Transform(right.Move, br));
            var mirrored = SculptMath.MirrorTurn(SculptMath.ToQuaternion(left.Turn), ar, br);
            var match = Math.Abs(Quaternion.Dot(mirrored, SculptMath.ToQuaternion(right.Turn)));
            if (skew > (AnatomyGroups.IsFeature(name) ? .00065f : .0025f) ||
                Vector3.Abs(left.Size - right.Size).MaxComponent() > .025f || match < .99985f)
                asymmetric.Add(name);
        }
        var counts = Document.Layers.Where(x => x.Visible && x.Strength > 0 && x.HasEdits)
            .SelectMany(x => EvaluateLayer(x).Properties().Where(p => TransformValue.Read(p.Value) != TransformValue.Identity).Select(p => p.Name))
            .GroupBy(n => n).Where(x => x.Count() >= 3).OrderByDescending(x => x.Count()).Take(16)
            .Select(x => x.Key + " ×" + x.Count()).ToArray();
        return new(spans, near.Take(16).ToArray(), asymmetric.Take(16).ToArray(), counts, pairs, changes.Count);

        void Measure(string key, string left, string right)
        {
            if (!Live.TryGetValue(left, out var l) || !Live.TryGetValue(right, out var r)) return;
            var d = Vector3.Distance(l.Model, r.Model) * 1000;
            if (float.IsFinite(d) && d > .1f) spans[key] = MathF.Round(d, 1);
        }
    }
}
internal static class ReviewVector
{
    internal static float MaxComponent(this Vector3 v) => Math.Max(v.X, Math.Max(v.Y, v.Z));
}
