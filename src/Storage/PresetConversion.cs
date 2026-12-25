using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

public sealed partial class Sculptor
{
    // All operations work on parsed copies. No assistant, wear or editor transaction
    // is started by conversion. Keep each layer's visibility, strength and locks.
    internal SculptShape? CompatibleCopy(SculptShape source, IReadOnlyDictionary<string,string> replacements)
    {
        if (!Active || !StorageReady || _actor != Provider.Local || Live.Count == 0) return null;
        try
        {
            var report = Compatibility(source);
            var missing = report.MissingBones.ToHashSet(StringComparer.Ordinal);
            var used = new HashSet<string>();
            foreach (var (old, next) in replacements)
            {
                if (!missing.Contains(old) || next == "n_root" || !Supported(next) || !used.Add(next)
                    || source.Feature is { } area && !FeatureLibrary.Matches(area, next))
                    throw new InvalidDataException("Invalid replacement.");
            }
            string? Map(string name)
            {
                if (!Supported(name)) return replacements.GetValueOrDefault(name);
                if (used.Contains(name)) throw new InvalidDataException("Mapping would overwrite an existing bone.");
                return name;
            }
            JObject Remap(JObject bones)
            {
                var result = new JObject();
                foreach (var p in bones.Properties())
                    if (Map(p.Name) is { } next) result.Add(next, p.Value.DeepClone());
                return result;
            }
            var copy = new SculptShape
            {
                Name = ShapeCodec.CleanName(source.Name[..Math.Min(54, source.Name.Length)] + " · " + Loc.T("Compatible")),
                Category = source.Category, Tags = source.Tags, Feature = source.Feature
            };
            JObject output;
            if (source.Document.Length == 0)
            {
                output = Remap(ShapeCodec.ParseObject(source.Output));
                if (output.Count == 0) { SetNote("No compatible edits remain."); return null; }
            }
            else
            {
                var doc = LayerDocument.Parse(source.Document);
                doc.Masks = doc.Masks.Select(Map).OfType<string>().ToHashSet(StringComparer.Ordinal);
                foreach (var layer in doc.Layers)
                {
                    layer.Hand = Remap(layer.Hand);
                    if (Tail == null) layer.Tail = null;
                    if (layer.TailEnd is { } end)
                        layer.TailEnd = Map(end) is { } mappedEnd && Tail?.Contains(mappedEnd) == true ? mappedEnd : null;
                    if (layer.TailSpacing != null)
                    {
                        var mappedSpacing = new Dictionary<string,float>(StringComparer.Ordinal);
                        foreach (var (bone, value) in layer.TailSpacing)
                            if (Map(bone) is { } mappedName && Tail?.Contains(mappedName) == true)
                                mappedSpacing.Add(mappedName,value);
                        layer.TailSpacing = mappedSpacing.Count == 0 ? null : mappedSpacing;
                    }
                    if (layer.TailJoints != null)
                    {
                        layer.TailJoints = layer.TailJoints.Select(Map).OfType<string>()
                            .Where(n => Tail?.Contains(n) == true && layer.Hand.ContainsKey(n)).ToHashSet(StringComparer.Ordinal);
                        if (layer.TailJoints.Count == 0) layer.TailJoints = null;
                    }
                    foreach (var key in report.MissingSliders)
                    {
                        layer.Sliders.Remove(key);
                        layer.Exclusions.Remove(key);
                    }
                    foreach (var (key, held) in layer.Exclusions.ToArray())
                    {
                        var slider = Sliders.Single(s => s.Key == key);
                        var mapped = new Dictionary<string, float>(StringComparer.Ordinal);
                        foreach (var (name, value) in held)
                            if (Map(name) is { } target && slider.Has(target)) mapped.Add(target, value);
                        if (mapped.Count == 0) layer.Exclusions.Remove(key);
                        else layer.Exclusions[key] = mapped;
                    }
                }
                if (!doc.HasChanges && doc.Masks.Count == 0) { SetNote("No compatible edits remain."); return null; }
                doc.Validate();
                copy.Document = doc.Snapshot();
                output = Compose(doc);
                foreach (var p in output.Properties().Where(p => !Supported(p.Name)).ToList()) p.Remove();
            }
            ShapeCodec.ValidateBones(output);
            copy.Output = output.ToString(Formatting.None);
            if (copy.Feature == null) ShapeCodec.ValidateBones(Compose(DocumentOf(copy)));
            if (!TryStore(() => Store.Add(copy))) return null;
            SetNote("Saved {0} · v{1}", copy.Name, copy.Revision);
            return copy;
        }
        catch (InvalidDataException)
        {
            SetNote("Check the replacement bones. No copy was saved.");
            return null;
        }
        catch (Exception ex)
        {
            _environment.Report(ex);
            SetNote("Check the replacement bones. No copy was saved.");
            return null;
        }
    }
}
