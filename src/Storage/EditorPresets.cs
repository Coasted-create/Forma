using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

public sealed partial class Sculptor
{
    internal LayerDocument DocumentOf(SculptShape shape)
    {
        if (shape.Document.Length != 0) return LayerDocument.Parse(shape.Document);
        var target = ShapeCodec.ParseObject(shape.Output);
        ShapeCodec.ValidateBones(target);
        var document = new LayerDocument();
        var layer = LayerComposer.Difference(shape.Name, _base, target);
        RestoreTailDelta(layer,_base,target,false);
        document.Add(layer);
        document.Validate();
        return document;
    }
    public bool Unkept => HasChanges && Document.Snapshot() != _kept;
    public SculptShape? WornShape() => StorageReady ? Library.Shapes.FirstOrDefault(x => x.Id == Library.Worn) : null;
    internal SculptShape? Comparison => _store?.Data.Shapes.FirstOrDefault(x => x.Id == Library.Compare);
    internal sealed record RigCompatibility(string[] MissingBones, string[] MissingSliders);
    private (Guid Id, int Revision, int Rig, RigCompatibility Report)? _lastCompatibility;
    private int _rigVersion;
    internal RigCompatibility Compatibility(SculptShape shape)
    {
        if (_lastCompatibility is { } cached && cached.Id == shape.Id && cached.Revision == shape.Revision && cached.Rig == _rigVersion)
            return cached.Report;
        var document = shape.Document.Length == 0 ? null : LayerDocument.Parse(shape.Document);
        var names = document == null ? ShapeCodec.ParseObject(shape.Output).Properties().Select(p => p.Name) :
            document.Layers.SelectMany(l => l.Hand.Properties().Select(p => p.Name)
                .Concat(l.TailSpacing?.Keys.AsEnumerable() ?? []).Concat(l.Exclusions.Values.SelectMany(held => held.Keys))).Concat(document.Masks);
        var missingBones = names.Where(name => !Supported(name)).Distinct().Order().ToArray();
        var requested = document?.Layers.SelectMany(l => l.Sliders.Keys.Concat(l.Exclusions.Keys)).ToHashSet() ?? [];
        var missingSliders = Sliders.Where(s => requested.Contains(s.Key) && !Live.Keys.Any(s.Has)).Select(s => s.Key).ToArray();
        if (Tail == null && document?.Layers.Any(l => l.HasTail) == true)
            missingSliders = [..missingSliders,"tailShape"];
        var report = new RigCompatibility(missingBones, missingSliders);
        _lastCompatibility = (shape.Id, shape.Revision, _rigVersion, report);
        return report;
    }
    public SculptShape? Save(string name, SculptShape? update = null)
    {
        if (update?.Feature is { } area) return SaveFeature(name, area, update);
        if (!Active || _showOriginal || _compare != null) return null;
        var snapshot = Document.Snapshot();
        var output = Compose().ToString(Formatting.None);
        var shape = update ?? new SculptShape { Name = ShapeCodec.CleanName(name), Document = snapshot, Output = output };
        if (!TryStore(() =>
        {
            if (update != null) Store.Update(shape, snapshot, output);
            else Store.Add(shape);
        })) return null;
        _kept = snapshot;
        SetNote("Saved {0} · v{1}", shape.Name, shape.Revision);
        SaveDraft(true);
        return shape;
    }
    public void Load(SculptShape shape, bool combine = false)
    {
        if (!Active) return;
        if (shape.Feature is { } area) { MixFeature(shape, area, 1); return; }
        try
        {
            var next = DocumentOf(shape);
            if (combine && Document.Layers.Count + next.Layers.Count > LayerDocument.Limit)
            {
                SetNote("The layer limit is 32.");
                return;
            }
            if (!combine && Document.Layers.Any(l => l.Locked))
            {
                SetNote("Unlock layers before replacing this document.");
                return;
            }
            FinishVariation();
            Checkpoint(combine ? "Combine shapes" : "Load shape");
            ClearAssistantPermissions();
            if (combine)
            {
                var groups = new Dictionary<Guid, Guid>();
                var previous = Document.Selected;
                Guid? visible = null;
                foreach (var layer in next.Layers)
                {
                    if (!IsAssistantLayer(layer))
                        layer.Name = ShapeCodec.CleanName(shape.Name + " / " + layer.Name);
                    layer.Id = Guid.NewGuid();
                    if (layer.VariantGroup is Guid original)
                    {
                        if (!groups.TryGetValue(original, out var group)) groups[original] = group = Guid.NewGuid();
                        layer.VariantGroup = group;
                    }
                    Document.Add(layer);
                    if (layer.Editable) visible = layer.Id;
                }
                Document.Selected = visible ?? previous;
                Document.Masks.UnionWith(next.Masks);
            }
            else
            {
                Document = next;
                _kept = Document.Snapshot();
            }
            Changed();
            SetNote("Loaded {0}.", shape.Name);
        }
        catch (Exception ex) { _environment.Report(ex); SetNote("That shape text is damaged."); }
    }
    public void Delete(SculptShape shape)
    {
        if (_store == null || !Library.Shapes.Contains(shape)) return;
        if (shape.Id == Library.Worn && !TakeShapeOff()) return;
        var index = Library.Shapes.IndexOf(shape);
        var compare = Library.Compare;
        if (compare == shape.Id) Library.Compare = null;
        Library.Shapes.RemoveAt(index);
        if (!TryStore(Store.Save))
        {
            Library.Shapes.Insert(index, shape);
            Library.Compare = compare;
        }
    }

    public SculptShape? ImportCode(string code)
    {
        if (!Active) return null;
        try
        {
            var shape = code.TrimStart().StartsWith(CharacterPackage.Prefix, StringComparison.Ordinal)
                ? CharacterPackage.Read(code.Trim()) : ShapeCodec.Read(code);
            foreach (var version in shape.Versions)
                ShapeCodec.ValidateBones(Compose(DocumentOf(FeatureLibrary.Older(shape, version))));
            // Validate the actual conversion before making this entry selectable for
            // comparison, blending or wear. A scale of zero has no relative layer.
            var imported = DocumentOf(shape);
            var composed = Compose(imported);
            ShapeCodec.ValidateBones(composed);
            var report = Compatibility(shape);
            if (!TryStore(() => Store.Add(shape))) return null;
            SetNote("Imported {0}. Unavailable bones {1}, sliders {2}.", shape.Name, report.MissingBones.Length, report.MissingSliders.Length);
            return shape;
        }
        catch (Exception ex) { _environment.Report(ex); SetNote("Unsupported or damaged shape. Nothing was imported."); return null; }
    }
    public string ExportTemplate(string name) => ShapeCodec.Template(name, Compose());
    public string ExportCode(string name) => ShapeCodec.Share(new() { Name = ShapeCodec.CleanName(name), Document = Document.Snapshot(), Output = Compose().ToString(Formatting.None) });
    public string ExportCode(SculptShape shape) => ShapeCodec.Share(shape);

    // Explicit, per-character opt-in. A preview never turns itself into a background shape.
    public bool Wear(SculptShape shape)
    {
        if (_closet!=null || _store == null || !Library.Shapes.Contains(shape) || Provider.Local?.ContentId != Store.ContentId || CleanupPending) return false;
        var old = Library.Worn;
        Library.Worn = shape.Id;
        if (!TryStore(Store.Save)) { Library.Worn = old; return false; }
        _suspendWear = false;
        // Scheduling wear must not replace the current editing document.
        _nextRetry = 0;
        return true;
    }
    public bool WearByName(string? name)
        => _store != null && Library.Shapes.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)) is { } shape && Wear(shape);
    public bool TakeShapeOff()
    {
        if (!StorageReady || _closet!=null) return false;
        _suspendWear = true;
        Library.Worn = null;
        if (_wearing) EndWear();
        return TryStore(Store.Save) && !CleanupPending;
    }
    private void EndWear()
    {
        _wearing = false;
        _actor = null;
        _lastOutput = null;
        _lastWorn = null;
        if (!_preview.End()) SetNote(_preview.Problem);
    }
    private void UpdateWorn(long now)
    {
        if (_wearing && Provider.Local != _actor) EndWear();
        if (now < _nextRetry || CleanupPending) return;
        _nextRetry = now + 1000;
        if (Provider.Local is not { IsLocal: true } local) return;
        if (local.ContentId != _store?.ContentId)
        {
            _suspendWear = false;
            if (!OpenStore(local)) { _nextRetry = now + 15000; return; }
        }
        if (_suspendWear || local.InPose) return;
        if (_wearing && _lastWorn != Library.Worn) EndWear();
        if (_wearing)
        {
            if (!_preview.Validate(true))
            {
                _suspendWear = true;
                EndWear();
                SetNote(_preview.Problem);
            }
            return;
        }
        if (WornShape() is not { } shape || !Provider.Ready || CleanupPending) return;
        if (!_preview.Begin(local))
        {
            _suspendWear = true;
            SetNote(_preview.Problem);
            return;
        }
        try
        {
            _base = ShapeCodec.Baseline(_preview.Base!.Value.Json);
            SetRig(_environment.ReadRig(local));
            _actor = local;
            _wearing = Send(Compose(DocumentOf(shape)));
            _lastWorn = shape.Id;
        }
        catch (Exception e) { _environment.Report(e); }
        if (!_wearing)
        {
            _suspendWear = true;
            EndWear();
            SetNote("The saved shape could not be worn safely.");
        }
    }

    private EditLayer? _blendLayer;
    private JObject? _blendFrom, _blendTo;
    public bool Blending => _blendLayer != null;
    public void BeginBlend(SculptShape? target)
    {
        if (!Active || Blending || Document.Layers.Count >= LayerDocument.Limit) return;
        AddLayer(Loc.T("Blend"));
        _blendLayer = Layer;
        _blendFrom = Compose();
        _blendTo = target == null ? _base : ComparisonOutput(target);
        Changed();
    }
    public void SetBlend(float t)
    {
        if (_blendFrom == null || _blendTo == null || _blendLayer != Layer || !Editable) return;
        t = Math.Clamp(t, -.5f, 1.5f);
        var delta = LayerComposer.Difference(Layer.Name, _blendFrom, _blendTo, true);
        RestoreTailDelta(delta,_blendFrom,_blendTo,true,true);
        var hand = new JObject();
        foreach (var p in delta.Hand.Properties())
        {
            if (!CanChange(p.Name)) continue;
            var value = LayerComposer.Combine(TransformValue.Identity, TransformValue.Read(p.Value), t);
            value.Write(hand, p.Name);
            if (t >= .5f && p.Value["Options"] is { } flags) hand[p.Name]!["Options"] = flags.DeepClone();
        }
        Layer.Hand = hand;
        Layer.TailJoints = delta.TailJoints?.Where(n => hand.ContainsKey(n)).ToHashSet(StringComparer.Ordinal);
        Layer.TailSpacing = t == 0 ? null : delta.TailSpacing?.ToDictionary(k => k.Key,
            k => Math.Clamp(MathF.Pow(k.Value,t),.3125f,3.2f),StringComparer.Ordinal);
        Changed();
    }
    public void EndBlend()
    {
        _blendLayer = null;
        _blendFrom = _blendTo = null;
    }
}
