// Reworked for Forma from Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

/// <summary>Shared document and transformations. No direct writes to the game or to Customize+ templates.</summary>
public sealed partial class Sculptor : IDisposable
{
    private readonly Configuration Config;
    private readonly UndoRedoService _history = new();
    private readonly Random _random = new();
    private JObject _base = new();
    private JObject _hand { get => Layer.Hand; set => Layer.Hand = value; }
    private Dictionary<string, float> _sliders => Layer.Sliders;
    private Dictionary<string, (Vector3 Position, Quaternion Rotation)> _restPose = new();
    public IReadOnlyDictionary<string, (Vector3 Position, Quaternion Rotation)> Rest => _restPose;
    public IReadOnlyDictionary<string, LiveBone> Live { get; internal set; } = new Dictionary<string, LiveBone>();
    public LayerDocument Document { get; private set; } = LayerDocument.Empty();
    public EditLayer Layer => Document.Current;
    public HashSet<string> Locked => Document.Masks;
    public bool Editable => Active && _closet==null && Layer.Editable && !_showOriginal && _compare == null && !Paused;
    public bool Symmetry { get => Config.Symmetry; set => Config.Symmetry = value; }
    public bool CanUndo => _history.CanUndo;
    public bool CanRedo => _history.CanRedo;
    public bool InGesture => _history.InGesture;
    internal IReadOnlyList<EditStep> History => _history.Past;
    public bool HasChanges => Document.HasChanges;
    private string _noteKey = "", _noteText = "";
    private object?[] _noteArguments = [];
    private int _noteLanguage = -1;
    public string Note
    {
        get
        {
            if (_noteLanguage != Loc.Version)
            {
                _noteText = _noteArguments.Length == 0 ? Loc.T(_noteKey) : Loc.F(_noteKey, _noteArguments);
                _noteLanguage = Loc.Version;
            }
            return _noteText;
        }
    }

    private void SetNote(string key, params object?[] arguments)
    {
        _noteKey = key;
        _noteArguments = arguments;
        _noteLanguage = -1;
    }

    public long Revision { get; private set; }
    public bool Mirrors(string bone) => Symmetry && Tail?.Contains(bone) != true &&
        !Config.AsymmetricRegions.Contains(AnatomyGroups.GroupOf(bone));
    internal bool Supported(string name) => Live.ContainsKey(name);
    public bool CanChange(string name) => Editable && Supported(name) && !Locked.Contains(name);
    public void Changed()
    {
        Revision++;
        _dirty = true;
        _unsaved = true;
    }
    public void Checkpoint(string label = "Edit")
    {
        _history.Push(Document.Snapshot(), label);
    }
    public void BeginGesture(string label)
    {
        if (!_history.InGesture) _history.Begin(Document.Snapshot(), label);
    }
    public void EndGesture()
    {
        if (_history.InGesture) _history.Commit(Document.Snapshot());
    }
    public void CancelGesture()
    {
        if (_history.Cancel() is { } saved) Restore(saved);
    }
    public void Restore(string snapshot)
    {
        var next = LayerDocument.Parse(snapshot);
        FinishVariation();
        Document = next;
        Changed();
    }
    public void Undo(int count = 1)
    {
        if (InGesture) { CancelGesture(); return; }
        if (CanUndo) Restore(_history.Undo(Document.Snapshot(), count));
    }
    public void Redo()
    {
        if (CanRedo) Restore(_history.Redo(Document.Snapshot()));
    }
    private void FinishVariation()
    {
        EvolveEnd(true);
        EndBlend();
    }
    public void SelectLayer(Guid id)
    {
        if (id == Layer.Id || !Document.Layers.Any(l => l.Id == id)) return;
        EndGesture();
        FinishVariation();
        Document.Selected = id;
        _unsaved = true;
    }
    public bool AddLayer(string name, bool duplicate = false)
    {
        if (Document.Layers.Count >= LayerDocument.Limit) return false;
        FinishVariation();
        var layer = duplicate ? LayerDocument.Parse(Document.Snapshot()).Current : new EditLayer();
        layer.VariantGroup = null;
        layer.Id = Guid.NewGuid();
        layer.Name = ShapeCodec.CleanName(name);
        layer.Locked = false;
        Checkpoint("Add layer");
        if (!Document.Add(layer)) return false;
        Changed();
        return true;
    }
    public void ResetLayer()
    {
        if (Layer.Locked) return;
        FinishVariation();
        Checkpoint("Reset layer");
        Layer.Clear();
        Changed();
    }
    public void ResetAll()
    {
        if (Document.Layers.Any(x => x.Locked)) return;
        FinishVariation();
        Checkpoint("Start over");
        Document = LayerDocument.Empty();
        Changed();
    }
    public void SetLocked(string bone, bool locked)
    {
        foreach (var name in new[] { bone, Mirrors(bone) ? SculptBones.MirrorOf(bone) : null })
        {
            if (name == null || !Supported(name)) continue;
            if (locked ? Locked.Add(name) : Locked.Remove(name)) Changed();
        }
    }

    private static (Vector3 Move, Vector3 Turn, Vector3 Size) Read(JToken? value)
    {
        var v = TransformValue.Read(value);
        return (v.Move, v.Turn, v.Size);
    }
    private static Vector3 Clamp(Vector3 v, float min, float max) => Vector3.Clamp(v, new(min), new(max));
    public (Vector3 Move, Vector3 Turn, Vector3 Size) Get(string bone) => Read(_hand[bone]);
    public bool IsEdited(string bone)
    {
        if (_hand[bone] != null) return true;
        if (Layer.Tail != null && Tail?.Contains(bone) == true) return true;
        if (_sliders.Count == 0 && Layer.Exclusions.Count == 0) return false;
        foreach (var s in Sliders)
        {
            var value = _sliders.GetValueOrDefault(s.Key);
            if (Layer.Exclusions.TryGetValue(s.Key, out var held)) value = held.GetValueOrDefault(bone, value);
            if (value != 0 && s.Has(bone)) return true;
        }
        return false;
    }

    public void Set(string bone, Vector3 move, Vector3 turn, Vector3 size)
    {
        if (!CanChange(bone)) return;
        var v = new TransformValue(move, turn, size);
        if (!v.IsFinite) return;
        v = ConstraintService.Safe(TransformValue.Identity, v);
        var old = TransformValue.Read(_hand[bone]);
        var limit = TailLimit(bone);
        if (Config.Natural) v = ConstraintService.Limit(bone, TransformValue.Identity, v,limit);
        else if (limit != null) v = v with { Turn=ConstraintService.Limit(bone,TransformValue.Identity,v,limit).Turn };
        if (BasePinned(bone)) v = v with { Move=old.Move };
        if (limit.HasValue && !CanBend(bone)) v = v with { Turn=old.Turn,Move=old.Move };
        if (v == old) return;
        if (v.Turn != old.Turn || v.Turn == Vector3.Zero && v.Size != old.Size)
            TrackTailJoint(Layer,bone,v);
        if (v == TransformValue.Identity && _hand[bone]?["Options"] == null) _hand.Remove(bone);
        else v.Write(_hand, bone);
        Changed();
    }

    public bool AtLimit(string bone)
    {
        if (!Config.Natural || _hand[bone] == null) return false;
        var (move, turn, size) = Get(bone);
        var (m, r, s) = ConstraintService.Range(bone,TailLimit(bone));
        if (move.Length() >= m * .995f) return true;
        for (var i = 0; i < 3; i++)
            if (Math.Abs(turn[i]) >= r * .995f || size[i] >= s * .995f || size[i] <= 1.005f / s) return true;
        return false;
    }
    public void ResetBone(string name)
    {
        if (!CanChange(name)) return;
        foreach (var bone in new[] { name, Mirrors(name) ? SculptBones.MirrorOf(name) : null })
            if (bone != null && CanChange(bone) && _hand[bone] != null)
            {
                if (TailLimit(bone) != null && !CanBend(bone)) continue;
                var previous = TransformValue.Read(_hand[bone]);
                _hand.Remove(bone);
                ForgetTailJoint(Layer,bone);
                if (BasePinned(bone) && previous.Move != Vector3.Zero)
                    (TransformValue.Identity with { Move=previous.Move }).Write(_hand,bone);
                Changed();
            }
    }
    public float SliderValue(string key) => _sliders.GetValueOrDefault(key);
    internal static EditSide SideOfName(string name)
    {
        if (name.EndsWith("_l", StringComparison.Ordinal) || name.Contains("_l_", StringComparison.Ordinal)) return EditSide.Left;
        if (name.EndsWith("_r", StringComparison.Ordinal) || name.Contains("_r_", StringComparison.Ordinal)) return EditSide.Right;
        var label = SculptBones.Info(name)?.Display;
        if (label?.Contains(" Left", StringComparison.Ordinal) == true) return EditSide.Left;
        if (label?.Contains(" Right", StringComparison.Ordinal) == true) return EditSide.Right;
        return EditSide.Both;
    }
    internal EditSide SliderSide(Slider slider, EditSide requested)
    {
        if (requested == EditSide.Both || Symmetry && !Config.AsymmetricRegions.Contains(ZoneOf(slider.Key))) return EditSide.Both;
        return Live.Keys.Any(n => slider.Has(n) && SideOfName(n) != EditSide.Both) ? requested : EditSide.Both;
    }
    internal float SliderDisplay(Slider slider, EditSide side)
    {
        var overall = SliderValue(slider.Key);
        if (side == EditSide.Both || !Layer.Exclusions.TryGetValue(slider.Key, out var held)) return overall;
        foreach (var name in Live.Keys)
            if (slider.Has(name) && SideOfName(name) == side && !Locked.Contains(name))
                return held.GetValueOrDefault(name, overall);
        return overall;
    }
    public void SetSlider(string key, float value, EditSide requested = EditSide.Both)
    {
        if (!Editable || !float.IsFinite(value) || Array.Find(Sliders, s => s.Key == key) is not { } slider) return;
        value = Math.Clamp(value, -2, 2);
        var previous = SliderValue(key);
        if (MathF.Abs(value) < .0001f) value = 0;
        if (value != 0) PrepareFace(Layer, key);
        var exceptions = Layer.Exclusions.GetValueOrDefault(key) ?? new();
        var side = SliderSide(slider, requested);
        foreach (var name in Live.Keys.Where(slider.Has))
        {
            if (side != EditSide.Both)
            {
                if (Locked.Contains(name) || SideOfName(name) != side) continue;
                if (value == previous) exceptions.Remove(name); else exceptions[name] = value;
                continue;
            }
            if (Locked.Contains(name))
            {
                var old = exceptions.GetValueOrDefault(name, previous);
                if (old != value) exceptions[name] = old;
                else exceptions.Remove(name);
            }
            else exceptions.Remove(name);
        }
        if (exceptions.Count > 0) Layer.Exclusions[key] = exceptions;
        else Layer.Exclusions.Remove(key);
        if (side == EditSide.Both)
        {
            if (value == 0) _sliders.Remove(key);
            else _sliders[key] = value;
        }
        Changed();
    }

    public JObject Compose() => Compose(Document);
    internal JObject Compose(LayerDocument document)
        => ComposeLayers(document,document.Layers);

    internal JObject EvaluateLayer(EditLayer layer)
        => EvaluateLayer(layer, Document.TailTurnLimit, null);

    private JObject EvaluateLayer(EditLayer layer, int tailLimit, TailBlend? blend)
    {
        if (layer.Sliders.Count == 0 && layer.Exclusions.Count == 0 && !layer.HasTail)
            return layer.Hand;
        var result = (JObject)layer.Hand.DeepClone();
        var front = 1f;
        if (_restPose.TryGetValue("j_kao", out var head) && (_restPose.TryGetValue("j_f_hana", out var nose) || _restPose.TryGetValue("j_f_memoto", out nose)))
            front = nose.Position.Z < head.Position.Z ? -1 : 1;
        else if (Live.TryGetValue("j_kao", out var h) && Live.TryGetValue("j_f_hana", out var n))
            front = n.Model.Z < h.Model.Z ? -1 : 1;
        foreach (var slider in Sliders)
        {
            var key = slider.Key;
            var overall = layer.Sliders.GetValueOrDefault(key);
            var held = layer.Exclusions.GetValueOrDefault(key);
            if (overall == 0 && held == null) continue;
            var weights = layer.FaceWeightsV1;
            bool adaptive = weights != null && AdaptiveFace.Supports(key) &&
                weights.Keys.Any(n => Live.ContainsKey(n) && slider.Has(n));
            foreach (var bone in Live.Values)
            {
                if (adaptive ? !slider.Has(bone.Name) || !weights!.ContainsKey(bone.Name)
                             : !slider.OriginalTarget(bone.Name)) continue;
                var value = held?.GetValueOrDefault(bone.Name, overall) ?? overall;
                if (value == 0) continue;
                var (m, t, s) = Read(result[bone.Name]);
                if (adaptive)
                {
                    float weight = weights![bone.Name];
                    if (SculptBones.MirrorOf(bone.Name) is { } twin && weights.TryGetValue(twin, out var opposite))
                        weight = (weight + opposite) * .5f;
                    var response = AdaptiveFace.Response(slider, bone.Name, weight, SideOf(bone), front);
                    s *= LocalSize(bone, response.Size * value);
                    m += ToLocal(bone, response.Move * value);
                    new TransformValue(m, t, s).Write(result, bone.Name);
                    continue;
                }
                if (slider.Size != Vector3.Zero)
                {
                    if (key is "armlength" or "leglength" && LimbRuns(bone) is { } limb)
                        s *= new Vector3(MathF.Exp(slider.Size.X * value)) / SculptMath.AroundSize(Stand(bone), limb, slider.Size.X * value);
                    else if (key is "arms" or "upperarms" or "forearms" or "thighs" or "calves" && LimbRuns(bone) is { } along)
                        s *= SculptMath.AroundSize(Stand(bone), along, slider.Size.X * value);
                    else s *= LocalSize(bone, slider.Size * value);
                }
                if (key == "eyetilt")
                {
                    var q = Quaternion.CreateFromAxisAngle(ToLocal(bone, Vector3.UnitZ), SideOf(bone) * value * .09f);
                    t = SculptMath.ToEuler(SculptMath.ToQuaternion(t) * q);
                }
                m += ToLocal(bone, (slider.Move + new Vector3(SideOf(bone) * slider.Outward, 0, front * slider.Forward)) * value);
                new TransformValue(m, t, s).Write(result, bone.Name);
            }
        }
        if (layer.HasTail) ApplyTail(layer,result,tailLimit,blend);
        return result;
    }
}
