using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

internal static class FeatureLibrary
{
    internal static readonly string[] Areas =
        ["facial", "eyes", "brows", "nose", "lips", "cheeks", "jaw", "ears", "chest", "torso", "arms", "hands", "legs", "feet", "tail"];

    internal static bool Matches(string area, string bone) => area == "facial"
        ? AnatomyGroups.GroupOf(bone) is "eyes" or "brows" or "nose" or "lips" or "cheeks" or "jaw"
        : AnatomyGroups.GroupOf(bone) == area;

    internal static JObject Filter(JObject data, string area)
    {
        if (!Areas.Contains(area)) throw new InvalidDataException("Unknown feature.");
        var selected = new JObject();
        foreach (var p in data.Properties())
            if (Matches(area, p.Name)) selected.Add(p.Name, p.Value.DeepClone());
        return selected;
    }

    internal static void Validate(string? area, string output, string document)
    {
        if (area == null) return;
        var data = ShapeCodec.ParseObject(output);
        if (document.Length != 0 || data.Count == 0 || Filter(data, area).Count != data.Count)
            throw new InvalidDataException("Feature snapshot contains other areas.");
    }

    internal static SculptShape Older(SculptShape shape, SavedRevision saved)
        => new() { Name = shape.Name, Feature = shape.Feature, Revision = saved.Revision, SavedUtc = saved.Utc,
            Document = saved.Document, Output = saved.Output, Picture = saved.Picture };

    internal static string[] Changes(string before, string after)
    {
        var a = ShapeCodec.ParseObject(before);
        var b = ShapeCodec.ParseObject(after);
        return a.Properties().Concat(b.Properties()).Select(p => p.Name).Distinct()
            .Where(n => !JToken.DeepEquals(a[n], b[n])).Order(StringComparer.Ordinal).ToArray();
    }
}

public sealed partial class Sculptor
{
    internal SculptShape? SaveFeature(string name, string area, SculptShape? existing = null)
    {
        if (!Active || ShowOriginal || Compare != null || Paused || !FeatureLibrary.Areas.Contains(area) ||
            existing != null && existing.Feature != area) return null;
        var data = FeatureLibrary.Filter(Compose(), area);
        foreach (var n in data.Properties().Where(p => !Supported(p.Name)).ToArray()) n.Remove();
        if (data.Count == 0) { SetNote("No saved transforms for this area."); return null; }
        var output = data.ToString(Formatting.None);
        var shape = existing ?? new SculptShape { Name = ShapeCodec.CleanName(name), Output = output, Feature = area, Category = area };
        if (!TryStore(() =>
        {
            if (existing == null) Store.Add(shape);
            else Store.Update(shape, "", output);
        })) return null;
        SetNote("Saved {0} · v{1}", shape.Name, shape.Revision);
        return shape;
    }

    private EditLayer FeatureDelta(SculptShape source, string area, JObject before)
    {
        if (source.Feature != null && source.Feature != area) throw new InvalidDataException("Wrong feature.");
        var destination = FeatureLibrary.Filter(ShapeCodec.ParseObject(source.Output), area);
        ShapeCodec.ValidateBones(destination);
        var layer = LayerComposer.Difference(ShapeCodec.CleanName(source.Name + " / " + area), before, destination);
        if (area == "tail") RestoreTailDelta(layer,before,destination,true);
        foreach (var p in layer.Hand.Properties().ToArray())
        {
            var value = TransformValue.Read(p.Value);
            if (!Supported(p.Name) || Locked.Contains(p.Name) || !value.IsFinite ||
                value.Size.X <= 0 || value.Size.Y <= 0 || value.Size.Z <= 0) layer.Hand.Remove(p.Name);
            else if (p.Value is JObject delta)
            {
                // Never import arbitrary propagation flags from a feature.
                // Valid tail spacing and rotations are rebuilt on the live chain.
                delta.Remove("Options");
                if (BasePinned(p.Name))
                {
                    value = value with { Move=default };
                    value.Write(layer.Hand,p.Name);
                }
                if (value == TransformValue.Identity) layer.Hand.Remove(p.Name);
            }
        }
        return layer;
    }

    internal JObject ComparisonOutput(SculptShape source)
    {
        if (source.Feature == null) return Compose(DocumentOf(source));
        var before = Compose();
        var layer = FeatureDelta(source, source.Feature, before);
        return ComposeLayers(Document,Document.Layers.Append(layer));
    }

    internal bool MixFeature(SculptShape source, string area, float amount)
    {
        if (!float.IsFinite(amount) || amount is <= 0 or > 1 || !Active || Paused || Compare != null || ShowOriginal ||
            InGesture || Blending || Evolving || Document.Layers.Count >= LayerDocument.Limit)
        { SetNote("Finish editing and leave space for a new layer."); return false; }
        try
        {
            var layer = FeatureDelta(source, area, Compose());
            if (!layer.HasEdits) { SetNote("No different, unmasked controls for this area."); return false; }
            layer.Strength = amount;
            return AppendChecked(layer, "Mix feature");
        }
        catch (InvalidDataException) { SetNote("That shape text is damaged."); return false; }
    }

    internal bool AppendChecked(EditLayer layer, string action)
    {
        if (!Active || Paused || ShowOriginal || Compare != null || InGesture || Blending || Evolving || !layer.HasEdits) return false;
        var next = LayerDocument.Parse(Document.Snapshot());
        if (!next.Add(layer)) { SetNote("The layer limit is 32."); return false; }
        next.Validate();
        if (next.Snapshot().Length > ShapeCodec.MaxChars) return false;
        var after = Compose(next);
        ShapeCodec.ValidateBones(after);
        if (JToken.DeepEquals(Compose(), after)) { SetNote("No different, unmasked controls for this area."); return false; }
        Checkpoint(action);
        Document = next;
        Changed();
        SetNote("Added {0}.", layer.Name);
        return true;
    }
}
