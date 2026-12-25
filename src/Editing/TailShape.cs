using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

// The curve is expressed in tail lengths. The base is always (0,0).
// The three other Bézier handles describe a bend in the chosen curl plane.
internal sealed record TailSpline(float X1, float Y1, float X2, float Y2, float X3, float Y3)
{
    internal static readonly TailSpline Straight = new(1f / 3, 0, 2f / 3, 0, 1, 0);
    internal Vector2 Point(int index) => index switch
    {
        1 => new(X1,Y1), 2 => new(X2,Y2), 3 => new(X3,Y3), _ => Vector2.Zero
    };
    internal TailSpline With(int index, Vector2 p) => index switch
    {
        1 => this with { X1=p.X,Y1=p.Y }, 2 => this with { X2=p.X,Y2=p.Y },
        3 => this with { X3=p.X,Y3=p.Y }, _ => this
    };
    internal bool Valid => new[] {X1,Y1,X2,Y2,X3,Y3}.All(x => float.IsFinite(x) && Math.Abs(x) <= 1);
    internal Vector2 Sample(float t)
    {
        float s = 1 - t;
        return 3 * s * s * t * Point(1) + 3 * s * t * t * Point(2) + t * t * t * Point(3);
    }
}

// Absolute controls for this layer, never a copy of a profile or the current animated pose.
internal sealed record TailShape
{
    public float LengthPct { get; init; } = 100;
    public float ThicknessPct { get; init; } = 100;
    public float FluffPct { get; init; }
    public float CurlDeg { get; init; }
    public float RadiusPct { get; init; } = 100;
    public float DirectionDeg { get; init; }
    public float StartPct { get; init; }
    public float TipDeg { get; init; }
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public TailSpline? Spline { get; init; }

    internal static readonly TailShape Neutral = new();
    internal static readonly (string Key, string Label, TailShape Shape)[] Presets =
    [
        ("shiba", "Shiba curl", new() { LengthPct=73, ThicknessPct=108, FluffPct=16, CurlDeg=310, RadiusPct=90, StartPct=10, TipDeg=18 }),
        ("spitz", "Spitz curl", new() { LengthPct=88, ThicknessPct=105, FluffPct=23, CurlDeg=284, RadiusPct=104, StartPct=15, TipDeg=16 }),
        ("double", "Spitz double curl", new() { LengthPct=85, FluffPct=15, CurlDeg=660, RadiusPct=95, TipDeg=20 }),
        ("fox", "Fluffy fox", new() { LengthPct=116, ThicknessPct=110, FluffPct=25, CurlDeg=-38, TipDeg=42 }),
        ("husky", "Husky sickle", new() { LengthPct=96, FluffPct=15, CurlDeg=170, TipDeg=12 }),
        ("cat", "Cat question mark", new() { ThicknessPct=82, CurlDeg=190, StartPct=42, TipDeg=32 }),
        ("relaxed", "Relaxed downward", new() { CurlDeg=-65, TipDeg=18 }),
        ("short", "Short and fluffy", new() { LengthPct=62, ThicknessPct=106, FluffPct=18 })
    ];

    internal bool Valid => ValidationError() == null;

    internal string? ValidationError()
    {
        static string? Check(string field, float value, int min, int max) =>
            float.IsFinite(value) && value >= min && value <= max ? null :
                FormattableString.Invariant($"tail.{field} must be between {min} and {max}.");
        return Check("lengthPct",LengthPct,55,145) ?? Check("thicknessPct",ThicknessPct,65,140) ??
            Check("fluffPct",FluffPct,-30,30) ?? Check("curlDeg",CurlDeg,-720,720) ??
            Check("radiusPct",RadiusPct,70,130) ?? Check("directionDeg",DirectionDeg,-180,180) ??
            Check("startPct",StartPct,0,100) ?? Check("tipDeg",TipDeg,-90,90) ??
            (Spline?.Valid == false ? "tail.spline requires six values between -1 and 1." : null);
    }

    internal JObject Describe() => new()
    {
        ["lengthPct"]=LengthPct, ["thicknessPct"]=ThicknessPct, ["fluffPct"]=FluffPct,
        ["curlDeg"]=CurlDeg, ["radiusPct"]=RadiusPct, ["directionDeg"]=DirectionDeg,
        ["startPct"]=StartPct, ["tipDeg"]=TipDeg,
        ["spline"]=Spline is { } p ? new JArray(p.X1,p.Y1,p.X2,p.Y2,p.X3,p.Y3) : null
    };
}

internal readonly record struct TailJoint(string Name, Quaternion Rest, Vector3 Along, Vector3 Up, float Length);
internal readonly record struct TailStep(float Degrees, float Length, float Width, Vector3 Rotation);
internal sealed record TailSolution(TailStep[] Steps, float AppliedCurl, float AppliedTip, bool Limited);

// Only a single unambiguous chain can safely forward transforms to all descendants.
// Fit axes once, from the reference skeleton or a single snapshot if it is unavailable.
internal sealed class TailChain(TailJoint[] joints, bool reference)
{
    internal TailJoint[] Joints => joints;
    internal bool Reference => reference;
    internal string Root => joints[0].Name;
    internal int Index(string name)
    {
        for (int i=0; i<joints.Length; ++i) if (joints[i].Name == name) return i;
        return -1;
    }
    internal bool Contains(string name) => Index(name) >= 0;
    internal static bool Named(string name) =>
        name.StartsWith("n_sippo_", StringComparison.Ordinal) || name.StartsWith("sippo_",StringComparison.Ordinal) ||
        name.StartsWith("tail_",StringComparison.OrdinalIgnoreCase) || name.Contains("_tail_",StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Tail.",StringComparison.OrdinalIgnoreCase) || name.Contains("_sippo_",StringComparison.Ordinal) ||
        name.Equals("Tail",StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Tail",StringComparison.OrdinalIgnoreCase) && name.Length > 4 && char.IsAsciiDigit(name[4]);

    internal static List<string>? Path(IReadOnlyDictionary<string,LiveBone> live)
    {
        string? root = "n_sippo_a";
        if (!live.ContainsKey(root))
        {
            var roots = live.Values.Where(b => b.Parent == "j_kosi" && Named(b.Name)).Take(2).ToArray();
            if (roots.Length != 1) return null;
            root = roots[0].Name;
        }
        if (live[root].Parent is { } parent && Named(parent)) return null;
        var names = new List<string>();
        while (root != null)
        {
            if (names.Count >= 32 || !ShapeCodec.IsBone(root) || names.Contains(root) || !Named(root)) return null;
            names.Add(root);
            string? child = null;
            foreach (var b in live.Values)
            {
                if (b.Parent != root) continue;
                if (child != null) return null;
                child = b.Name;
            }
            root = child;
        }
        return names.Count < 2 ? null : names;
    }

    internal static TailChain? Read(IReadOnlyDictionary<string,LiveBone> live,
        IReadOnlyDictionary<string,(Vector3 Position, Quaternion Rotation)> rest)
    {
        if (Path(live) is not { } names) return null;
        var useRest = names.All(rest.ContainsKey);
        Vector3 Position(int i) => useRest ? rest[names[i]].Position : live[names[i]].Model;
        var result = new TailJoint[names.Count];
        for (int i=0; i<result.Length; ++i)
        {
            var name = names[i];
            var rotation = useRest ? rest[name].Rotation : live[name].ModelRotation;
            var segment = i < names.Count - 1 ? Position(i+1) - Position(i) : Position(i) - Position(i-1);
            float length = segment.Length();
            if (!(length is > .0001f and < 2 && rotation.LengthSquared() is > .5f and < 1.5f)) return null;
            var along = segment / length;
            // Parallel transport keeps a coherent plane even when a joint's own axes roll.
            var up = i == 0 ? Vector3.UnitY : result[i-1].Up;
            up -= Vector3.Dot(up,along) * along;
            if (up.LengthSquared() < .0001f)
                up = Vector3.Cross(along, Math.Abs(along.X) < .9f ? Vector3.UnitX : Vector3.UnitZ);
            result[i] = new(name,Quaternion.Normalize(rotation),along,Vector3.Normalize(up),length);
        }
        return new(result,useRest);
    }

    internal int Reach(string? end)
    {
        int index = end == null ? -1 : Index(end);
        return index >= 0 ? index+1 : joints.Length;
    }
    internal int Capacity(int limit,string? end) => Math.Min(720,Reach(end)*limit);

    // Allocate by rest length, redistributing overflow only inside the requested part.
    // The final joint controls the weighted tip, not an additional physical pivot.
    internal TailSolution Solve(TailShape shape, int limit, string? tipJoint = null)
    {
        if (!shape.Valid || limit is not (45 or 60 or 90)) throw new InvalidDataException("Invalid tail settings.");
        int n = Reach(tipJoint);
        var steps = new TailStep[n];
        Span<float> weights = stackalloc float[n];
        Span<float> angles = stackalloc float[n];
        angles.Clear();
        float length = 0;
        for (int i=0; i<n; ++i) length += joints[i].Length;
        float start = Math.Min(shape.StartPct / 100, 1 - joints[n-1].Length / length);
        float walk = 0;
        int count = 0;
        for (int i=0; i<n; ++i)
        {
            float end = walk + joints[i].Length / length;
            // Roundoff at a segment boundary must never allocate a whole
            // joint to a sliver of zero-length coverage after redistribution.
            float covered = end - Math.Max(start,walk);
            weights[i] = covered > .000001f ? covered : 0;
            if (weights[i] > 0) ++count;
            walk = end;
        }
        float remaining = Math.Abs(shape.CurlDeg);
        // Reserve tip space before redistributing the main curl. Otherwise a
        // four-joint Shiba can saturate the last joint with room at the base.
        float reserve = shape.CurlDeg * shape.TipDeg > 0
            ? Math.Clamp(count * limit - remaining,0,Math.Abs(shape.TipDeg)) : 0;
        float TipWeight(int i) => i == n-1 ? count > 1 ? .75f : 1 : i == n-2 && count > 1 ? .25f : 0;
        float Budget(int i) => limit - reserve * TipWeight(i);
        for (int pass=0; pass<n && remaining > .0001f; ++pass)
        {
            float total = 0;
            for (int i=0;i<n;++i) if (angles[i] < Budget(i)) total += weights[i];
            if (total <= 0) break;
            float amount = remaining / total;
            for (int i=0;i<n;++i)
            {
                float extra = Math.Min(Budget(i) - angles[i],amount * weights[i]);
                angles[i] += extra;
                remaining -= extra;
            }
        }
        bool limited = remaining > .01f;
        float actualCurl = 0, actualTip = 0, priorTangent = 0;
        for (int i=0; i<n; ++i)
        {
            var b = joints[i];
            float t = (i+.5f)/n;
            float bend = MathF.CopySign(angles[i], shape.CurlDeg);
            actualCurl += bend;
            float tip = shape.TipDeg * TipWeight(i);
            float degrees = Math.Clamp(bend+tip,-limit,limit);
            actualTip += degrees-bend;
            limited |= Math.Abs(degrees-bend-tip) > .001f;
            if (shape.Spline is { } spline)
            {
                var tangent = spline.Sample((i+1f)/n) - spline.Sample((float)i/n);
                if (tangent.LengthSquared() > .000001f)
                {
                    float angle = MathF.Atan2(tangent.Y,tangent.X)*180/MathF.PI;
                    float desired = degrees + MathF.IEEERemainder(angle - priorTangent,360);
                    degrees = Math.Clamp(desired,-limit,limit);
                    limited |= Math.Abs(desired-degrees) > .001f;
                    priorTangent = angle;
                }
            }
            var direction = Vector3.Transform(b.Up, Quaternion.CreateFromAxisAngle(b.Along,shape.DirectionDeg*MathF.PI/180));
            var axis = Vector3.Normalize(SculptMath.ToLocal(b.Rest,Vector3.Cross(b.Along,direction)));
            var turn = SculptMath.ToEuler(Quaternion.CreateFromAxisAngle(axis,degrees*MathF.PI/180));
            float radius = Math.Abs(bend) > .0001f ? shape.RadiusPct / 100 : 1;
            float along = shape.LengthPct / 100 * radius;
            float width = shape.ThicknessPct / 100 * (1 + shape.FluffPct / 100 * MathF.Sin(MathF.PI*t));
            limited |= along is < .5f or > 1.6f || width is < .5f or > 1.8f;
            steps[i] = new(degrees, Math.Clamp(along,.5f,1.6f), Math.Clamp(width,.5f,1.8f),turn);
        }
        return new(steps,actualCurl,actualTip,limited);
    }
}
