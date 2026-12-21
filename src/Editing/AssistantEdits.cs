using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

internal sealed record AssistantBone(string Name, Vector3 MoveMm, Vector3 TurnDeg, Vector3 ScalePct, bool Mirror);
internal sealed record AssistantEdit(string Title, Dictionary<string, float> Sliders, List<AssistantBone> Bones,
    Guid? LayerId = null, float? Strength = null, bool Replace = false, bool Choose = false, AssistantEdit[]? Variants = null, bool Relative = false,
    bool AdaptFace = false);

public sealed partial class Sculptor
{
    // A name alone never authorizes chat to change an existing layer. These transient
    // grants apply to exact content, preserving the ability to refine after undo.
    // Strength and visibility are independent controls. Masks are always checked live.
    private readonly Queue<(Guid Id, string Content)> _assistantPermissions = new();
    internal int AssistantGrantRevision { get; private set; }
    internal string AssistantStyle => Config.AssistantStyle;
    internal string DesignKey => $"{Config.AssistantStyle}\n{Config.AvoidStyle}\n{Config.PreferredIntensity}\n{RefinementNote}";
    internal string RefinementNote { get; set; } = "";
    internal static bool IsAssistantLayer(EditLayer layer) => layer.Name.StartsWith("Assistant · ", StringComparison.Ordinal)
        || layer.Name.StartsWith("Codex · ", StringComparison.Ordinal);

    private bool CanManage(EditLayer layer) => IsAssistantLayer(layer) && layer.HasEdits && layer.Exclusions.Count == 0 &&
        layer.Hand.Count <= 256 && layer.Hand.Properties().All(p => p.Name != "n_root" && Supported(p.Name) && p.Value["Options"] == null)
        && layer.Sliders.Keys.All(k => Sliders.Any(s => s.Key == k && Live.Keys.Any(s.Has)));

    private static string Content(EditLayer layer) => JsonConvert.SerializeObject(new
    {
        layer.Name, layer.VariantGroup, layer.Sliders, layer.FaceWeightsV1,
        bones = layer.Hand.Properties().Select(p => new { p.Name, value = TransformValue.Read(p.Value) })
    }, Formatting.None, ShapeCodec.Settings);

    internal bool AssistantManaged(EditLayer layer)
    {
        if (!_assistantPermissions.Any(p => p.Id == layer.Id) || !CanManage(layer)) return false;
        return _assistantPermissions.Contains((layer.Id, Content(layer)));
    }

    private void Grant(EditLayer layer)
    {
        var entry = (layer.Id, Content(layer));
        if (_assistantPermissions.Contains(entry)) return;
        _assistantPermissions.Enqueue(entry);
        while (_assistantPermissions.Count > 128) _assistantPermissions.Dequeue();
        ++AssistantGrantRevision;
    }

    internal bool AllowAssistantRefinement(Guid id)
    {
        if (!Active || Paused || InGesture || Blending || Evolving || _showOriginal || _compare != null ||
            Document.Layers.Find(l => l.Id == id) is not { Locked: false } layer || !CanManage(layer)) return false;
        Grant(layer);
        return true;
    }

    private void ClearAssistantPermissions()
    {
        _assistantPermissions.Clear();
        RefinementNote = "";
        ++AssistantGrantRevision;
    }

    private static float SliderSum(LayerDocument doc, string key, string? bone = null)
    {
        float result = 0;
        foreach (var layer in doc.Layers)
        {
            if (!layer.Visible || layer.Strength <= 0) continue;
            var value = layer.Sliders.GetValueOrDefault(key);
            if (bone != null && layer.Exclusions.TryGetValue(key, out var exceptions))
                value = exceptions.GetValueOrDefault(bone, value);
            result += layer.Strength * value;
        }
        return result;
    }

    // Per-side adjustments and masks can hold values independent of the slider's main value.
    // Do not infer the effective strength at a given control from the global sum in that case.
    private IEnumerable<Slider> LocalSliders()
    {
        var overrides = Document.Layers.Where(l => l.Visible && l.Strength > 0)
            .SelectMany(l => l.Exclusions.Keys).ToHashSet(StringComparer.Ordinal);
        return Sliders.Where(s => overrides.Contains(s.Key));
    }

    internal void DescribeAssistantLayers(JObject reply)
    {
        reply["style"] = AssistantStyle;
        reply["adaptiveFace"] = new JObject
        {
            ["meshAvailable"] = FaceWeights is { Count: > 0 },
            ["sliders"] = new JArray(Sliders.Where(s => AdaptiveFace.Supports(s.Key)).Select(s => s.Key))
        };
        reply["designer"] = new JObject
        {
            ["avoid"] = Config.AvoidStyle, ["preferredIntensityPercent"] = Config.PreferredIntensity,
            ["feedback"] = RefinementNote, ["relativeSliderLimit"] = .25
        };
        reply["review"] = JToken.FromObject(ShapeReview());
        reply["activeSliders"] = JObject.FromObject(Sliders.Select(s => (s.Key, Sum: SliderSum(Document, s.Key)))
            .Where(s => s.Sum != 0).ToDictionary(s => s.Key, s => s.Sum));
        var ranges = new JObject();
        foreach (var slider in LocalSliders())
        {
            var sums = Live.Keys.Where(slider.Has).Select(n => SliderSum(Document, slider.Key, n)).ToArray();
            if (sums.Length > 0) ranges[slider.Key] = new JArray(sums.Min(), sums.Max());
        }
        reply["perControlSliderRanges"] = ranges;
        var entries = new JArray();
        // Keep a useful summary of every layer even with an unusually dense modded rig.
        int remaining = 240;
        foreach (var layer in Document.Layers.Where(IsAssistantLayer))
        {
            var bones = new JArray();
            foreach (var p in layer.Hand.Properties())
            {
                if (remaining <= 0) break;
                if (!Live.TryGetValue(p.Name, out var bone)) continue;
                var value = TransformValue.Read(p.Value);
                var item = new JObject { ["name"] = p.Name };
                if (value.Move != Vector3.Zero) item["moveMm"] = Tuple(Vector3.Transform(value.Move, Stand(bone)) * 1000);
                if (value.Turn != Vector3.Zero) item["turnDeg"] = Tuple(value.Turn);
                if (value.Size != Vector3.One) item["scalePct"] = Tuple((value.Size - Vector3.One) * 100);
                bones.Add(item);
                --remaining;
            }
            entries.Add(new JObject
            {
                ["layerId"] = layer.Id.ToString("N"), ["title"] = layer.Name[(layer.Name.IndexOf('·') + 2)..],
                ["visible"] = layer.Visible, ["locked"] = layer.Locked, ["strength"] = layer.Strength,
                ["managed"] = AssistantManaged(layer), ["variantGroup"] = layer.VariantGroup?.ToString("N"),
                ["adaptiveFace"] = layer.FaceWeightsV1 != null,
                ["sliders"] = JObject.FromObject(layer.Sliders), ["bones"] = bones, ["boneCount"] = layer.Hand.Count,
                ["partial"] = layer.Exclusions.Count != 0 || bones.Count != layer.Hand.Count
            });
        }
        reply["assistantLayers"] = entries;
        static JArray Tuple(Vector3 v) => new(MathF.Round(v.X, 5), MathF.Round(v.Y, 5), MathF.Round(v.Z, 5));
    }

    // Stage every change off-document. One validated transaction creates a single undo entry.
    internal string? ApplyAssistant(AssistantEdit edit) => ApplyEdits(edit,false);

    private string? ApplyEdits(AssistantEdit edit,bool local)
    {
        string prefix=local ? Loc.T("Design") + " · " : Prefix;
        if (!Editable || InGesture || Evolving || Blending || _disposed)
            return "The editor is busy or read-only.";
        if (_actor is not { IsLocal: true } actor || actor != Local || _preview.Base?.Actor != actor)
            return "The local character has changed.";
        if (!Valid(edit)) return "Invalid title or edit values.";
        if (edit.AdaptFace && (edit.LayerId == null || edit.Variants != null || edit.Strength != null ||
            edit.Replace || edit.Choose || edit.Relative || edit.Bones.Count + edit.Sliders.Count != 0))
            return "Face calibration requires only a managed layer ID and title.";
        if (edit.Relative && (edit.LayerId == null || edit.Variants != null || edit.Replace || edit.Choose ||
            edit.Bones.Count != 0 || edit.Strength != null || edit.Sliders.Count == 0 ||
            edit.Sliders.Values.Any(v => !float.IsFinite(v) || Math.Abs(v) is < .0001f or > .25f)))
            return "Relative refinement requires a managed layer and only slider deltas up to 0.25.";
        if (Document.Layers.Count + (edit.Variants?.Length ?? (edit.LayerId == null ? 1 : 0)) > LayerDocument.Limit)
            return "The layer limit has been reached.";

        try
        {
            var before = Document.Snapshot();
            var candidate = LayerDocument.Parse(before);
            var baseline = Compose();
            var grant = new List<EditLayer>();
            if (edit.Variants is { } variants)
            {
                if (edit.LayerId != null || edit.Strength != null || edit.Choose || edit.Replace ||
                    edit.Sliders.Count + edit.Bones.Count != 0 || variants.Length is < 2 or > 4)
                    return "Supply only a title and two to four alternatives.";
                var group = Guid.NewGuid();
                var outputs = new List<JObject>();
                foreach (var item in variants)
                {
                    if (!Valid(item) || item.Relative || item.LayerId != null || item.Variants != null || item.Choose || item.Replace ||
                        grant.Any(l => l.Name == prefix + item.Title)) return "Invalid or duplicate alternative.";
                    var layer = new EditLayer { Name = prefix + item.Title, VariantGroup = group };
                    if (!candidate.Add(layer)) return "Could not add an alternative.";
                    if (WriteEdit(item, layer, false) is { } problem) return problem;
                    if (CheckChange(candidate, baseline, item, out var output) is { } error) return error;
                    if (outputs.Any(o => JToken.DeepEquals(output, o))) return "The alternatives are identical.";
                    outputs.Add(output);
                    grant.Add(layer);
                    layer.Visible = false;
                }
                grant[0].Visible = true;
                candidate.Selected = grant[0].Id;
            }
            else
            {
                if (edit.LayerId is { } id)
                {
                    if (candidate.Layers.Find(l => l.Id == id) is not { Locked: false } target || !AssistantManaged(target))
                        return "Select an unlocked assistant layer approved for refinement in Forma.";
                    if (edit.AdaptFace)
                    {
                        if (!target.Editable || !AdaptiveFace.HasSliders(target) ||
                            AdaptiveFace.Snapshot(FaceWeights) is not { } weights)
                            return "An active facial slider layer and loaded face mesh are required.";
                        target.FaceWeightsV1 = weights;
                        grant.Add(target);
                    }
                    else if (edit.Choose)
                    {
                        if (edit.Strength != null || edit.Bones.Count + edit.Sliders.Count != 0 || edit.Replace ||
                            target.VariantGroup is not { } group || group == Guid.Empty || target.Strength == 0)
                            return "Choose one active alternative without other edits.";
                        var siblings = candidate.Layers.Where(l => l.VariantGroup == group).ToArray();
                        if (siblings.Length is < 2 or > 4 || siblings.Count(l => l.Visible) != 1 ||
                            siblings.Any(l => l.Locked || !AssistantManaged(l)))
                            return "All alternatives must belong to one unlocked assistant group with one active choice.";
                        foreach (var sibling in siblings) sibling.Visible = sibling == target;
                    }
                    else
                    {
                        if (!target.Visible) return "Activate the alternative before refining it.";
                        if (edit.Relative)
                        {
                            var absolute = edit.Sliders.ToDictionary(p => p.Key, p => p.Value + target.Sliders.GetValueOrDefault(p.Key));
                            edit = edit with { Sliders = absolute, Relative = false };
                        }
                        if (edit.Replace) target.Clear();
                        if (WriteEdit(edit, target, true) is { } problem) return problem;
                        grant.Add(target);
                    }
                    if (target.Editable) candidate.Selected = id;
                    else if (candidate.Layers.Find(l => l.Editable) is { } fallback) candidate.Selected = fallback.Id;
                    else return "Leave at least one editable layer.";
                }
                else
                {
                    if (edit.Choose || edit.Replace) return "An existing assistant layer ID is required.";
                    var layer = new EditLayer { Name = Prefix + edit.Title };
                    if (!candidate.Add(layer)) return "Could not add a layer.";
                    if (WriteEdit(edit, layer, false) is { } problem) return problem;
                    grant.Add(layer);
                }
                if (CheckChange(candidate, baseline, edit, out _) is { } error) return error;
            }

            candidate.Validate();
            if (candidate.Snapshot().Length > ShapeCodec.MaxChars) return "The layer document is too large.";
            if (!_preview.Validate(true)) return "Customize+ preview ownership or profile changed.";
            _history.Push(before, prefix + edit.Title);
            Document = candidate;
            if (!local) foreach (var layer in grant) Grant(layer);
            Changed();
            return null;
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or NotSupportedException or OverflowException)
        {
            return "The layer could not be validated.";
        }

        static bool Valid(AssistantEdit edit) => edit != null && !string.IsNullOrWhiteSpace(edit.Title) &&
            edit.Title.Length <= 72 && edit.Title == ShapeCodec.CleanName(edit.Title) && edit.Sliders is { Count: <= 64 } &&
            edit.Bones is { Count: <= 128 } && (edit.Strength == null || edit.Strength is >= 0 and <= 1);
    }

    private const string Prefix = "Assistant · ";

    private string? WriteEdit(AssistantEdit edit, EditLayer layer, bool updating)
    {
        bool empty = edit.Sliders.Count + edit.Bones.Count == 0;
        if ((empty && (!updating || edit.Strength == null || edit.Replace)) ||
            ((edit.Strength ?? layer.Strength) == 0 && !empty)) return "Invalid or empty edit.";
        if (edit.Strength is { } weight) layer.Strength = weight;
        foreach (var (key, value) in edit.Sliders)
        {
            if (!float.IsFinite(value) || Math.Abs(value) > 1 || (Math.Abs(value) < .0001f && !(updating && value == 0)) ||
                Array.Find(Sliders, s => s.Key == key) is not { } slider) return "Invalid slider or value.";
            bool found = false;
            foreach (var name in Live.Keys)
            {
                if (!slider.Has(name)) continue;
                if (!CanChange(name)) return $"Slider {key} affects a masked control.";
                found = true;
            }
            if (!found) return $"Slider {key} is unavailable on this rig.";
            if (value != 0) PrepareFace(layer, key);
            if (value == 0) layer.Sliders.Remove(key);
            else layer.Sliders[key] = value;
        }
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var command in edit.Bones)
        {
            if (command == null || command.Name == "n_root" || !ShapeCodec.IsBone(command.Name) ||
                !Live.TryGetValue(command.Name, out var bone) || !CanChange(command.Name))
                return "A requested bone is unavailable or masked.";
            if (!written.Add(bone.Name)) return "Duplicate or conflicting bone.";
            var face = AnatomyGroups.IsFeature(bone.Name) || AnatomyGroups.IsHeadRoot(bone.Name) ||
                AnatomyGroups.GroupOf(bone.Name) is "face" or "teeth" || bone.Name.StartsWith("j_f_", StringComparison.Ordinal);
            if (!Within(command.MoveMm, face ? 5 : 20) || !Within(command.TurnDeg, 15) || !Within(command.ScalePct, 20))
                return "A bone transform exceeds its allowed range.";
            var value = new TransformValue(ToLocal(bone, command.MoveMm / 1000), command.TurnDeg, Vector3.One + command.ScalePct / 100);
            if (!value.IsFinite || value == TransformValue.Identity) return "Invalid or empty bone transform.";
            value.Write(layer.Hand, bone.Name);
            if (!command.Mirror) continue;
            if (SculptBones.MirrorOf(bone.Name) is not { } twin || !Live.TryGetValue(twin, out var other) ||
                !CanChange(twin) || !written.Add(twin)) return "Missing, masked or conflicting mirror target.";
            var move = SculptMath.TwinMove(value.Move, Quaternion.Identity, Stand(bone), Stand(other));
            var turn = ToEuler(SculptMath.MirrorTurn(ToQuaternion(value.Turn), Stand(bone), Stand(other)));
            var mirrored = new TransformValue(move, turn, value.Size);
            if (!mirrored.IsFinite) return "Invalid mirrored transform.";
            mirrored.Write(layer.Hand, twin);
        }
        if (layer.Hand.Count > 256 || !layer.HasEdits) return "Use strength zero to mute the entire layer.";
        return null;

        static bool Within(Vector3 v, float limit) => float.IsFinite(v.LengthSquared()) &&
            Math.Abs(v.X) <= limit && Math.Abs(v.Y) <= limit && Math.Abs(v.Z) <= limit;
    }

    private string? CheckChange(LayerDocument candidate, JObject baseline, AssistantEdit edit, out JObject output)
    {
        var requested = new Dictionary<string, TransformValue>(StringComparer.Ordinal);
        output = LayerComposer.Compose(_base, candidate.Layers, EvaluateLayer, Supported, Config.Natural,
            (name, value) => requested[name] = value);
        ShapeCodec.ValidateBones(output);

        // Whole-layer operations can also change controls omitted from the request.
        // Check the outgoing layer as well as the new one, even if a limit hides the change.
        if (edit.LayerId is { } id && (edit.Replace || edit.Choose || edit.Strength != null))
        {
            var old = Document.Layers.First(l => l.Id == id);
            foreach (var layer in Document.Layers.Where(l => l.Id == id ||
                edit.Choose && l.VariantGroup == old.VariantGroup && l.Visible))
                if (EvaluateLayer(layer).Properties().Any(p => Locked.Contains(p.Name)))
                    return "A protected control belongs to the affected layer.";
        }

        // Guard cumulative facial corrections even when a user disabled natural
        // limits for manual sculpting. Existing stronger shapes can be dialled back.
        var local = LocalSliders().ToHashSet();
        foreach (var slider in Sliders)
        {
            if (ZoneOf(slider.Key) is not ("eyes" or "brows" or "lips" or "nose" or "face" or "cheeks" or "jaw")) continue;
            bool OverLimit(string? name)
            {
                var sum = MathF.Abs(SliderSum(candidate, slider.Key, name));
                return sum > 1.5f && sum > MathF.Abs(SliderSum(Document, slider.Key, name)) + .00001f;
            }
            if (local.Contains(slider) ? Live.Keys.Any(n => slider.Has(n) && OverLimit(n)) : OverLimit(null))
                return $"Too much stacked {slider.Key}. Reduce or refine an existing layer.";
        }
        var changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in baseline.Properties().Select(p => p.Name).Union(output.Properties().Select(p => p.Name)))
        {
            var previous = TransformValue.Read(baseline[name]);
            var actual = TransformValue.Read(output[name]);
            if (Same(previous, actual)) continue;
            if (Locked.Contains(name)) return "The edit would change a protected control.";
            var start = TransformValue.Read(_base[name]);
            if (!Same(requested.GetValueOrDefault(name, start), actual) ||
                !Same(ConstraintService.Limit(name, start, actual), actual))
                return $"The combined edit would exceed an editor limit on {name}.";
            changed.Add(name);
        }
        if (changed.Count == 0 || (edit.LayerId == null &&
            (edit.Bones.Any(b => !changed.Contains(b.Name)) ||
             Sliders.Any(s => edit.Sliders.ContainsKey(s.Key) && !changed.Any(s.Has)))))
            return "An edit would have no effect.";
        return null;

        static bool Same(TransformValue a, TransformValue b)
        {
            if (!a.IsFinite || !b.IsFinite || Vector3.DistanceSquared(a.Move, b.Move) > 1e-14f ||
                Vector3.DistanceSquared(a.Size, b.Size) > 1e-12f) return false;
            for (int i = 0; i < 3; i++)
                if (Math.Abs(MathF.IEEERemainder(a.Turn[i] - b.Turn[i], 360)) > .0001f) return false;
            return true;
        }
    }
}
