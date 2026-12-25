using System.Numerics;
using System.Text.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

internal sealed record TailRequest(string? Preset = null, float? LengthPct = null, float? ThicknessPct = null,
    float? FluffPct = null, float? CurlDeg = null, float? RadiusPct = null, float? DirectionDeg = null,
    float? StartPct = null, float? TipDeg = null, TailSpline? Spline = null, bool? BaseLocked = null)
{
    internal static TailRequest Parse(JsonElement obj)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.EnumerateObject().Any()) throw new InvalidDataException();
        foreach (var p in obj.EnumerateObject())
            if (p.Name is not ("preset" or "lengthPct" or "thicknessPct" or "fluffPct" or "curlDeg" or
                "radiusPct" or "directionDeg" or "startPct" or "tipDeg" or "spline" or "baseLocked")) throw new InvalidDataException();
        float? Read(string key) => obj.TryGetProperty(key,out var v) ? v.GetSingle() : null;
        TailSpline? spline = null;
        if (obj.TryGetProperty("spline",out var a))
        {
            if (a.GetArrayLength() != 6) throw new InvalidDataException();
            spline = new(a[0].GetSingle(),a[1].GetSingle(),a[2].GetSingle(),a[3].GetSingle(),a[4].GetSingle(),a[5].GetSingle());
        }
        string? preset = obj.TryGetProperty("preset",out var id) ? id.GetString() ?? throw new InvalidDataException() : null;
        return new(preset,Read("lengthPct"),Read("thicknessPct"),Read("fluffPct"),Read("curlDeg"),Read("radiusPct"),
            Read("directionDeg"),Read("startPct"),Read("tipDeg"),spline,
            obj.TryGetProperty("baseLocked",out var locked) ? locked.GetBoolean() : null);
    }

    internal TailShape? Resolve(TailShape? current)
    {
        var shape = Preset switch
        {
            null => current ?? TailShape.Neutral,
            "reset" => TailShape.Neutral,
            _ => TailShape.Presets.FirstOrDefault(p => p.Key == Preset).Shape
        };
        return shape == null ? null : shape with
        {
            LengthPct=LengthPct ?? shape.LengthPct, ThicknessPct=ThicknessPct ?? shape.ThicknessPct,
            FluffPct=FluffPct ?? shape.FluffPct, CurlDeg=CurlDeg ?? shape.CurlDeg, RadiusPct=RadiusPct ?? shape.RadiusPct,
            DirectionDeg=DirectionDeg ?? shape.DirectionDeg, StartPct=StartPct ?? shape.StartPct,
            TipDeg=TipDeg ?? shape.TipDeg, Spline=Spline ?? shape.Spline
        };
    }
}

public sealed partial class Sculptor
{
    private static bool FacialControl(string name) =>
        AnatomyGroups.IsFeature(name) || AnatomyGroups.IsHeadRoot(name) ||
        AnatomyGroups.GroupOf(name) is "face" or "teeth" || name.StartsWith("j_f_",StringComparison.Ordinal);

    internal (float MoveMm, int TurnDeg, int ScalePct) AssistantLimits(string name)
    {
        if (Locked.Contains(name)) return (0,0,0);
        if (TailLimit(name) is { } limit)
            return CanBend(name) ? (BasePinned(name) ? 0 : 20,limit,20) : (0,0,20);
        return (FacialControl(name) ? 5 : 20,15,20);
    }

    // Deduplicate numeric limits on large rigs so the response stays inside the pipe budget.
    internal string DescribeLimits(string name, JObject limits)
    {
        var command = AssistantLimits(name);
        var range = ConstraintService.Range(name,TailLimit(name));
        var key = FormattableString.Invariant($"m{command.MoveMm}r{command.TurnDeg}p{command.ScalePct}c{range.Turn}s{range.Size}");
        limits[key] ??= new JObject
        {
            ["moveMmPerAxis"]=command.MoveMm, ["turnDegPerAxis"]=command.TurnDeg, ["scalePctPerAxis"]=command.ScalePct,
            ["combinedMoveMm"]=MathF.Round(range.Move*1000), ["combinedTurnDegPerAxis"]=range.Turn,
            ["combinedScaleMin"]=1/range.Size, ["combinedScaleMax"]=range.Size
        };
        return key;
    }

    private JObject? DescribeTailFit(EditLayer layer)
    {
        if (layer.Tail == null || Tail == null) return null;
        var plan = Tail.Solve(layer.Tail,Document.TailTurnLimit,layer.TailEnd);
        return new JObject
        {
            ["limited"] = plan.Limited,
            ["tipJoint"] = Tail.Joints[plan.Steps.Length-1].Name,
            ["distributedCurlDeg"] = MathF.Round(plan.AppliedCurl,3),
            ["distributedTipDeg"] = MathF.Round(plan.AppliedTip,3),
            ["bendDegBeforeBlending"] = new JArray(plan.Steps.Select(s => MathF.Round(s.Degrees,3)))
        };
    }

    private static Vector3 Attachment(TransformValue value)
        => Vector3.Transform(value.Move,ToQuaternion(value.Turn));

    // Changes in the outgoing profile, including blending and earlier layers.
    // This is a calculation only, never a claim about the rendered skeleton.
    private void DescribePlannedTail(JObject reply, EditLayer layer, JObject before, JObject planned, AssistantEdit edit)
    {
        if (Tail == null) return;
        if (edit.Tail != null)
        {
            reply["tail"] = layer.Tail?.Describe();
            reply["tailFit"] = DescribeTailFit(layer);
        }
        if (edit.Tail != null || edit.Bones.Any(b => Tail.Contains(b.Name)))
        {
            var from = Attachment(TransformValue.Read(before[Tail.Root]));
            var to = Attachment(TransformValue.Read(planned[Tail.Root]));
            reply["plannedTailAttachmentShiftMm"] = MathF.Round(1000 * Vector3.Distance(from,to), 4);
        }
        var turns = new JObject();
        foreach (var joint in Tail.Joints)
        {
            var delta = TransformValue.Read(planned[joint.Name]).Turn - TransformValue.Read(before[joint.Name]).Turn;
            for (int i=0; i<3; i++) delta[i] = MathF.Round(MathF.IEEERemainder(delta[i],360),3);
            if (delta != Vector3.Zero) turns[joint.Name] = new JArray(delta.X, delta.Y, delta.Z);
        }
        if (turns.Count > 0) reply["plannedTailTurnDeltaDeg"] = turns;
    }

    private JObject TailControls()
    {
        if (Tail is not { } chain) return new JObject { ["available"]=false };
        var composed = Compose();
        var bones = new JArray();
        foreach (var joint in chain.Joints)
        {
            var name = joint.Name;
            var value = TransformValue.Read(composed[name]);
            var original = TransformValue.Read(_base[name]);
            var diff = value.Turn - original.Turn;
            for (int i=0; i<3; ++i) diff[i] = MathF.IEEERemainder(diff[i],360);
            int cap = Document.TailTurnLimit;
            var can = !Locked.Contains(name) && CanBend(name);
            bones.Add(new JObject
            {
                ["name"]=name, ["masked"]=Locked.Contains(name), ["canBend"]=can,
                ["maxMeshWeight"]=TailWeights?.GetValueOrDefault(name),
                ["moveMmPerAxis"]=AssistantLimits(name).MoveMm, ["turnDegPerAxis"]=can ? cap : 0,
                ["scalePctPerAxis"]=AssistantLimits(name).ScalePct,
                ["appliedTurnDeltaDeg"]=ArrayOf(diff),
                ["remainingNegativeDeg"]=ArrayOf(can ? Vector3.Max(Vector3.Zero,new Vector3(cap)+diff) : Vector3.Zero),
                ["remainingPositiveDeg"]=ArrayOf(can ? Vector3.Max(Vector3.Zero,new Vector3(cap)-diff) : Vector3.Zero),
                ["propagateRotation"]=(bool?)composed[name]?["PropagateRotation"] == true
            });
        }
        return new JObject
        {
            ["available"]=true, ["editable"]=Editable && !TailProtected, ["baseLocked"]=Document.TailBaseLocked,
            ["referencePose"]=chain.Reference, ["turnLimitDeg"]=Document.TailTurnLimit,
            ["maxCurlDeg"]=chain.Capacity(Document.TailTurnLimit,TailMeshEnd),
            ["shapingJoints"]=chain.Reach(TailMeshEnd),
            ["meshWeightsKnown"]=TailWeights != null,
            ["presets"]=new JArray(TailShape.Presets.Where(p => Math.Abs(chain.Solve(p.Shape,Document.TailTurnLimit,TailMeshEnd).AppliedCurl - p.Shape.CurlDeg) <= .01f)
                .Select(p => p.Key)),
            ["activeLayer"]=Layer.Tail?.Describe(), ["activeFit"]=DescribeTailFit(Layer),
            ["bones"]=bones,
            ["note"]="Local yaw, pitch, roll. Remaining angles are component margins from the composed profile, not verified motion. Later starts reduce available curl. The final joint turns the weighted tip."
        };
        static JArray ArrayOf(Vector3 v) => new(MathF.Round(v.X,3),MathF.Round(v.Y,3),MathF.Round(v.Z,3));
    }

    private string? WriteTail(EditLayer layer, TailRequest request)
    {
        if (Tail == null) return "No compatible connected tail chain.";
        if (TailProtected) return "Unmask the tail chain before posing it.";
        if (request.BaseLocked == false && Document.TailBaseLocked)
            return "tail.baseLocked must be true while Lock tail attachment is enabled in Forma.";
        var pose = request.Resolve(layer.Tail);
        if (pose == null) return "Unknown tail.preset. Use reset or a preset from forma_controls.tail.presets.";
        if (pose.ValidationError() is { } problem) return problem;
        int maximum = Tail.Capacity(Document.TailTurnLimit,TailMeshEnd);
        if (Math.Abs(pose.CurlDeg) > maximum)
            return $"tail.curlDeg must be between {-maximum} and {maximum} at the current joint limit.";
        var solution = Tail.Solve(pose,Document.TailTurnLimit,TailMeshEnd);
        if (Math.Abs(solution.AppliedCurl - pose.CurlDeg) > .01f)
            return FormattableString.Invariant($"tail.curlDeg exceeds ±{MathF.Abs(solution.AppliedCurl):0.#} at this tail.startPct. Start earlier or reduce curl.");
        layer.Tail = pose == TailShape.Neutral ? null : pose;
        layer.TailEnd = layer.Tail == null ? null : TailMeshEnd;
        return null;
    }
}
