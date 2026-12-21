using System.Numerics;

namespace Forma;

internal sealed record WidthGuide(string Key, string Label, float Gain);
internal readonly record struct ReferenceChange(string Key, float Ratio, float Amount);

/// <summary>Convert paired 2-D landmarks into bounded suggestions, never absolute rig sizes.
/// The first span is the calibration reference for that photo. Distances are measured
/// in source pixels so resizing the editor, photo resolution and roll do not change the result.</summary>
internal static class ReferenceFit
{
    internal static readonly WidthGuide[] Face =
    [
        new("", "Pupil centres", 0), new("nosewide", "Outer edges of the nostrils", .20f),
        new("mouth", "Mouth corners", .10f), new("eyewide", "Inner and outer corner of one eye", .14f),
        new("eyehigh", "Top and bottom of that eye", .14f), new("lips", "Top and bottom of the lips", .22f)
    ];
    internal static readonly WidthGuide[] Body =
    [
        new("", "Crown to sole", 0), new("shoulders", "Outer shoulders", .14f),
        new("waist", "Narrowest waist", .16f), new("hips", "Widest hips", .14f),
        new("thighs", "Width of one thigh", .20f), new("leglength", "Hip joint to ankle", .10f)
    ];

    internal static readonly WidthGuide[] FaceSide =
    [
        new("", "Nose bridge to underside of chin", 0), new("noseout", "Nose projection", .075f),
        new("lipsout", "Lip projection", .065f), new("chinout", "Chin projection", .075f)
    ];
    internal static readonly WidthGuide[] BodySide =
    [
        new("", "Crown to sole", 0), new("chest", "Chest depth", .17f),
        new("ribcage", "Lower rib depth", .09f), new("seat", "Seat depth", .14f)
    ];

    internal static WidthGuide[] Guides(bool body,bool side)
        => body ? side ? BodySide : Body : side ? FaceSide : Face;

    internal static (float Score, int Count) Similarity(WidthGuide[] guides, IReadOnlyList<Vector2> a, IReadOnlyList<Vector2> b)
    {
        int spans = Math.Min(guides.Length, Math.Min(a.Count, b.Count) / 2);
        if (spans < 2) return default;
        var basisA = Vector2.Distance(a[0], a[1]);
        var basisB = Vector2.Distance(b[0], b[1]);
        if (!(basisA >= 4 && basisB >= 4) || !float.IsFinite(basisA + basisB)) return default;
        int n = 0;
        float sum = 0;
        for (int i = 2; i < spans * 2; i += 2)
        {
            var da = Vector2.Distance(a[i], a[i + 1]);
            var db = Vector2.Distance(b[i], b[i + 1]);
            if (!(da >= 2 && db >= 2) || !float.IsFinite(da + db)) continue;
            var ratio = (da / basisA) / (db / basisB);
            if (!float.IsFinite(ratio)) continue;
            sum += Math.Min(ratio, 1 / ratio);
            n++;
        }
        return n > 0 ? (sum / n, n) : default;
    }

    internal static List<ReferenceChange> Suggest(WidthGuide[] guides, IReadOnlyList<Vector2> reference, IReadOnlyList<Vector2> live)
    {
        var result = new List<ReferenceChange>();
        int spans = Math.Min(guides.Length, Math.Min(reference.Count, live.Count) / 2);
        if (spans < 2) return result;
        float Span(IReadOnlyList<Vector2> points, int index) => Vector2.Distance(points[2 * index], points[2 * index + 1]);
        var a = Span(reference, 0); var b = Span(live, 0);
        if (!(a >= 4 && b >= 4)) return result;
        for (int i = 1; i < spans; i++)
        {
            var target = Span(reference, i); var actual = Span(live, i);
            var ratio = (target / a) / (actual / b);
            if (!(target >= 2 && actual >= 2 && ratio is >= .40f and <= 2.5f)) continue;
            var proposal = Math.Clamp(MathF.Log(ratio) / guides[i].Gain, -.65f, .65f);
            if (Math.Abs(proposal) >= .01f) result.Add(new(guides[i].Key, ratio, proposal));
        }
        return result;
    }
}

public sealed partial class Sculptor
{
    internal bool ReferenceAllowed(string key)
    {
        var slider = Array.Find(Sliders, s => s.Key == key);
        if (slider == null || !Live.Keys.Any(slider.Has) || Locked.Any(slider.Has)) return false;
        return ReferenceFit.Face.Concat(ReferenceFit.Body).Concat(ReferenceFit.FaceSide).Concat(ReferenceFit.BodySide).Any(g => g.Key == key);
    }

    internal bool FitReference(IEnumerable<ReferenceChange> changes, float strength, long version)
    {
        if (version != Revision || !float.IsFinite(strength) || strength is <= 0 or > 1 || PreviewPending) return false;
        var layer = new EditLayer { Name = Loc.T("Reference fit"), Strength = strength };
        foreach (var item in changes)
        {
            if (!ReferenceAllowed(item.Key) || !float.IsFinite(item.Amount) || Math.Abs(item.Amount) > .65f) return false;
            var previous = Document.Layers.Where(x => x.Visible).Sum(x => x.Strength * x.Sliders.GetValueOrDefault(item.Key));
            if (Math.Abs(previous + item.Amount * strength) > Math.Max(Math.Abs(previous), 1.5f)) return false;
            layer.Sliders[item.Key] = item.Amount;
        }
        try { return AppendChecked(layer, "Reference fit"); }
        catch (InvalidDataException) { return false; }
    }
}
