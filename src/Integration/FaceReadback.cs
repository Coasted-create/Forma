using System.Numerics;
using Newtonsoft.Json.Linq;

namespace Forma;

// One MCP edit, measured relative to the preceding live pose. No world
// coordinates, character identifiers, or profile contents leave the editor.
internal sealed class FaceReadback
{
    private sealed class Change(LiveBone before, TransformValue request)
    {
        internal readonly LiveBone Before = before;
        internal readonly TransformValue Request = request;
        internal readonly Queue<(Vector3 Mm, Vector3 Percent)> Samples = new();
    }

    private readonly Dictionary<string, Change> _bones = new();
    private readonly LiveBone _head;
    internal readonly int Count;
    internal int Frames { get; private set; }

    internal FaceReadback(IReadOnlyDictionary<string, LiveBone> live, JObject from, JObject to)
    {
        if (!live.TryGetValue("j_kao", out _head)) return;
        foreach (var (name, bone) in live)
        {
            if (!name.StartsWith("j_f_", StringComparison.Ordinal)) continue;
            var delta = TransformValue.Read(to[name]).RelativeTo(TransformValue.Read(from[name]));
            if (!delta.IsFinite || delta == TransformValue.Identity) continue;
            Count++;
            if (_bones.Count < 48) _bones.Add(name, new(bone, delta));
        }
    }

    private static Vector3 Offset(LiveBone bone, LiveBone head) =>
        Vector3.Transform(bone.Model - head.Model, Quaternion.Inverse(head.ModelRotation));

    internal void Observe(IReadOnlyDictionary<string, LiveBone> live)
    {
        if (!live.TryGetValue("j_kao", out var head)) return;
        Frames++;
        foreach (var (name, change) in _bones)
        {
            var before = change.Before;
            if (!live.TryGetValue(name, out var bone)) { change.Samples.Clear(); continue; }
            // Cancel whole-head translation and rotation. Express displacement
            // in the current bone axes used by Customize+ for translation.
            var displacement = Offset(bone, head) - Offset(before, _head);
            var local = Vector3.Transform(displacement, Quaternion.Inverse(bone.ModelRotation) * head.ModelRotation);
            var percent = (bone.ModelScale / before.ModelScale - Vector3.One) * 100;
            if (!float.IsFinite(local.LengthSquared() + percent.LengthSquared())) { change.Samples.Clear(); continue; }
            if (change.Samples.Count == 12) change.Samples.Dequeue();
            change.Samples.Enqueue((local * 1000, percent));
        }
    }

    internal JObject Report(IReadOnlyDictionary<string, float>? weights)
    {
        static JArray V(Vector3 v) => new(MathF.Round(v.X, 3), MathF.Round(v.Y, 3), MathF.Round(v.Z, 3));
        var rows = new JArray();
        foreach (var (name, change) in _bones)
        {
            var samples = change.Samples;
            var row = new JObject
            {
                ["bone"] = name, ["requestedMm"] = V(change.Request.Move * 1000),
                ["requestedScalePct"] = V((change.Request.Size - Vector3.One) * 100),
                ["samples"] = samples.Count
            };
            if (weights != null) row["peakFaceWeight"] = MathF.Round(weights.GetValueOrDefault(name), 3);
            if (samples.Count > 0)
            {
                var latest = samples.Last();
                row["observedMm"] = V(latest.Mm);
                row["observedScalePct"] = V(latest.Percent);
                row["motionMm"] = MathF.Round(samples.Max(s => Vector3.Distance(s.Mm, latest.Mm)), 3);
                row["scaleVariationPct"] = MathF.Round(samples.Max(s => Vector3.Abs(s.Percent - latest.Percent).MaxComponent()), 3);
            }
            rows.Add(row);
        }
        return new JObject
        {
            ["source"] = "Live Havok model pose vs pre-edit pose, bone-local XYZ. Animation and parent motion can contribute. Not a pixel check.",
            ["frames"] = Frames, ["total"] = Count, ["truncated"] = Count > rows.Count, ["bones"] = rows
        };
    }
}

public sealed partial class Sculptor
{
    private FaceReadback? _faceReadback;
    private long _faceRevision;
    internal IReadOnlyDictionary<string, float>? FaceWeights;
    internal FaceReadback? LastFaceEdit => Revision == _faceRevision ? _faceReadback : null;
    internal bool AwaitingFaceFrames => _environment is LiveEditorEnvironment && LastFaceEdit is { Count: > 0, Frames: < 3 };

    internal void TrackFaceEdit(JObject prior)
    {
        _faceReadback = new(Live, prior, Compose());
        _faceRevision = Revision;
    }

    internal void ObserveFaceEdit()
    {
        if (!_dirty && !_showOriginal && _compare == null && LastFaceEdit is { Count: > 0 } probe)
            probe.Observe(Live);
    }
}
