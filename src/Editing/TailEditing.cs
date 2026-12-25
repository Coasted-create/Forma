using System.Numerics;
using Newtonsoft.Json.Linq;

namespace Forma;

// Accumulate relative tail intent separately from the native child flags.
// Apply it once after blending so, for example, a 30% layer still bends the tip.
internal sealed class TailBlend(TailChain chain, LayerDocument document)
{
    private readonly HashSet<string> _turns = new(StringComparer.Ordinal);
    private readonly HashSet<string> _edited = new(StringComparer.Ordinal);
    private float[]? _length;
    private TransformValue? _legacyRoot;

    // Earlier drafts stored hand turns directly, without TailJoints. Their
    // rotated local offsets already define the attachment that the user sees.
    // Reconstruct that frame independently of new bends and their layer order.
    internal void RememberAttachment(EditLayer layer, JObject baseline)
    {
        var root = chain.Root;
        if (layer.TailJoints?.Contains(root) == true || layer.Hand[root] is not { } raw) return;
        var hand = TransformValue.Read(raw);
        if (hand.Turn == Vector3.Zero) return;
        _legacyRoot = LayerComposer.Combine(_legacyRoot ?? TransformValue.Read(baseline[root]), hand, layer.Strength);
    }

    internal int? Limit(string name) => _edited.Contains(name) ? document.TailTurnLimit : null;
    internal void Include(EditLayer layer, TailSolution? solved)
    {
        if (layer.TailJoints != null)
            foreach (var name in layer.TailJoints)
            {
                if (!chain.Contains(name)) continue;
                _edited.Add(name);
                if (TransformValue.Read(layer.Hand[name]).Turn != Vector3.Zero) _turns.Add(name);
            }
        if (layer.TailSpacing == null && (solved == null ||
            solved.Steps.All(s => s.Degrees == 0 && s.Length == 1 && s.Width == 1))) return;
        _length ??= Enumerable.Repeat(1f, chain.Joints.Length).ToArray();
        for (int i=0; i<_length.Length; ++i)
        {
            var name = chain.Joints[i].Name;
            _edited.Add(name);
            bool active = solved != null && i < solved.Steps.Length;
            if (active && solved!.Steps[i].Rotation != Vector3.Zero) _turns.Add(name);
            float spacing = layer.TailSpacing?.GetValueOrDefault(name,1) ?? 1;
            _length[i] *= MathF.Pow((active ? solved!.Steps[i].Length : 1) * spacing,layer.Strength);
        }
    }

    internal void Finish(JObject result, JObject baseline, bool natural)
    {
        if (_edited.Count == 0) return;
        float inherited = 1;
        for (int i=0; i<chain.Joints.Length; ++i)
        {
            var name = chain.Joints[i].Name;
            if (!_edited.Contains(name)) continue;
            var start = TransformValue.Read(baseline[name]);
            var value = TransformValue.Read(result[name]);
            bool parent = i+1 < chain.Joints.Length;
            bool rotate = _turns.Contains(name) && value.Turn != start.Turn;
            if (i == 0 && _turns.Contains(name) && value.Move != Vector3.Zero)
            {
                // Customize+ applies translation in the rotated frame. Keep the
                // composed legacy attachment even if a new bend cancels its turn.
                var anchor = start.Turn;
                if (_legacyRoot is { } legacy)
                    anchor = ConstraintService.Safe(start,natural ? ConstraintService.Limit(name,start,legacy) : legacy).Turn;
                if (value.Turn != anchor)
                {
                    var correction = Quaternion.Inverse(SculptMath.ToQuaternion(value.Turn)) * SculptMath.ToQuaternion(anchor);
                    value = value with { Move = Vector3.Transform(value.Move,correction) };
                }
            }
            float length = Math.Clamp(_length?[i] ?? 1, .5f, 1.6f);
            float ratio = length / inherited;
            bool sharedScale = (bool?)result[name]?["PropagateScale"] == true;
            bool independent = (bool?)result[name]?["ChildScaleIndependent"] == true;
            bool isolate = sharedScale && !independent &&
                (value.Size != start.Size || inherited != 1);
            if (result[name] == null && inherited == 1 && ratio == 1) continue;
            // Child scaling propagates to all descendants in model axes. A
            // uniform factor changes joint spacing without skewing a bent chain.
            // Remove that inherited scale on each child's own mesh.
            value = value with { Size = value.Size / inherited };
            ConstraintService.Safe(start,value).Write(result,name);
            var bone = (JObject)result[name]!;
            if (parent && rotate) bone["PropagateRotation"] = true;
            if (parent && (Math.Abs(ratio-1) > .000001f || isolate))
            {
                var old = !sharedScale ? Vector3.One : independent
                    ? TransformValue.Vec(bone["ChildScaling"],1) : start.Size;
                bone["ChildScaleIndependent"] = true;
                var previous = TransformValue.Identity with { Size=old };
                bone["ChildScaling"] = TransformValue.Json(ConstraintService.Safe(previous,previous with { Size=old*ratio }).Size);
                bone["PropagateScale"] = true;
            }
            inherited = length;
        }
    }
}

public sealed partial class Sculptor
{
    internal TailChain? Tail { get; private set; }

    internal IReadOnlyDictionary<string,float>? TailWeights { get; private set; }
    internal string? TailMeshEnd { get; private set; }
    internal void ReadTail()
    {
        Tail = TailChain.Read(Live,Rest);
        TailWeights = null;
        TailMeshEnd = null;
    }

    internal void ObserveTailMesh(IReadOnlyDictionary<string,float>? mesh)
    {
        if (Tail == null || ReferenceEquals(mesh,TailWeights)) return;
        TailWeights = mesh;
        var old = TailMeshEnd;
        TailMeshEnd = null;
        if (mesh != null)
            for (int i=Tail.Joints.Length-1; i>=0; --i)
            {
                string name = Tail.Joints[i].Name;
                if (!(mesh.GetValueOrDefault(name) > 0)) continue;
                if (i < Tail.Joints.Length-1) TailMeshEnd = name;
                break;
            }
        if (old != TailMeshEnd) ++_rigVersion;
    }
    internal int? TailLimit(string name) => Tail?.Contains(name) == true ? Document.TailTurnLimit : null;
    internal bool BasePinned(string name) => Document.TailBaseLocked && Tail?.Root == name;
    internal bool TailProtected => Tail == null || Tail.Joints.Any(j => Locked.Contains(j.Name));
    internal bool CanBend(string name)
    {
        if (Tail == null) return false;
        int index = Tail.Index(name);
        if (index < 0) return false;
        for (int i=index; i<Tail.Joints.Length; ++i)
            if (Locked.Contains(Tail.Joints[i].Name)) return false;
        return true;
    }

    internal bool SetTail(TailShape pose)
    {
        if (!Editable || TailProtected || !pose.Valid) return false;
        var next = pose == TailShape.Neutral ? null : pose;
        if (Layer.Tail == next && (next == null || Layer.TailEnd == TailMeshEnd)) return false;
        Layer.Tail = next;
        Layer.TailEnd = next == null ? null : TailMeshEnd;
        Changed();
        return true;
    }

    internal void TrackTailJoint(EditLayer layer, string bone, TransformValue value)
    {
        if (Tail?.Contains(bone) != true) return;
        if (value.Turn != Vector3.Zero || value.Size != Vector3.One)
            (layer.TailJoints ??= new(StringComparer.Ordinal)).Add(bone);
        else ForgetTailJoint(layer,bone);
    }

    private static void ForgetTailJoint(EditLayer layer, string bone)
    {
        layer.TailJoints?.Remove(bone);
        if (layer.TailJoints?.Count == 0) layer.TailJoints = null;
    }

    // Always use the same path for editor, temporary preview, named presets,
    // comparison and the wardrobe overlay.
    private JObject ComposeLayers(LayerDocument document, IEnumerable<EditLayer> layers,
        Action<string,TransformValue,int?>? beforeLimits = null)
    {
        TailBlend? tail = Tail == null ? null : new(Tail,document);
        return LayerComposer.Compose(_base,layers, l => EvaluateLayer(l,document.TailTurnLimit,tail), Supported,
            Config.Natural,beforeLimits,tail);
    }

    private void ApplyTail(EditLayer layer, JObject output, int limit, TailBlend? blend)
    {
        if (Tail is not { } chain) return;
        var solution = layer.Tail == null ? null : chain.Solve(layer.Tail,limit,layer.TailEnd);
        blend?.Include(layer,solution);
        if (solution == null) return;
        for (int i=0; i<solution.Steps.Length; ++i)
        {
            var joint = chain.Joints[i];
            var step = solution.Steps[i];
            // Project axial and radial log-scale onto each joint's local axes.
            var size = new Vector3(step.Length) *
                SculptMath.AroundSize(joint.Rest,joint.Along,MathF.Log(step.Width / step.Length));
            var delta = new TransformValue(Vector3.Zero,step.Rotation,size);
            if (delta == TransformValue.Identity) continue;
            LayerComposer.Combine(TransformValue.Read(output[joint.Name]),delta,1).Write(output,joint.Name);
        }
    }

    // Rotate the preceding joint toward the dragged endpoint, keeping its
    // length. At the attachment the first outgoing segment is the lever.
    internal void BendTail(string name, Vector3 motion, ModeSettings settings, Quaternion root)
    {
        if (Tail is not { } chain || !CanChange(name)) return;
        int index = chain.Index(name);
        if (index < 0) return;
        int from = Math.Max(0,index-1);
        string pivot = chain.Joints[from].Name;
        if (!CanBend(pivot) || !Live.TryGetValue(pivot,out var bone) ||
            !Live.TryGetValue(chain.Joints[from+1].Name,out var next)) return;
        var arm = next.Model - bone.Model;
        var axis = Vector3.Cross(arm,motion);
        axis = Constrain(bone,axis,settings,root);
        if (!(arm.LengthSquared() > .0000001f && axis.LengthSquared() > 1e-14f)) return;
        float angle = MathF.Atan2(axis.Length(),Vector3.Dot(arm,arm+motion));
        TurnModel(bone,Vector3.Normalize(axis),Math.Min(angle,.3f));
    }

    internal void ThickenTail(string name, float power, int locks = 0)
    {
        if (Tail is not { } chain || !CanChange(name)) return;
        int index = chain.Index(name);
        if (index < 0) return;
        var joint = chain.Joints[index];
        var (move,turn,size) = Get(name);
        var factor = SculptMath.AroundSize(joint.Rest,joint.Along,power);
        for (int i=0; i<3; ++i) if ((locks & (1<<i)) != 0) factor[i]=1;
        Set(name,move,turn,size*factor);
    }
}
