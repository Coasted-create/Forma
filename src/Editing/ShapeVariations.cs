// Adapted for Forma from Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Newtonsoft.Json.Linq;

namespace Forma;

public sealed partial class Sculptor
{
    public sealed record Region(string Key, string[] Families, string[] Bones, float Size, float Move, bool EvenSize, bool Thickness);

    public static readonly Region[] Regions =
    {
        new("lips", new[] { "Lips" }, None, 0.10f, 0.0012f, false, false),
        new("eyes", new[] { "Eyes" }, Both("j_f_mayu", "j_f_miken", "j_f_miken_01", "j_f_miken_02", "j_f_eye"), 0.07f, 0.0010f, false, false),
        new("nose", None, new[] { "j_f_hana", "j_f_hana_l", "j_f_hana_r", "j_f_uhana" }, 0.10f, 0.0012f, false, false),
        new("cheeks", new[] { "Cheeks", "Jaw" }, None, 0.08f, 0.0015f, false, false),
        new("ears", new[] { "Ears" }, None, 0.12f, 0f, true, false),
        new("chest", None, Both("j_mune"), 0.14f, 0f, false, false),
        new("torso", None, new[] { "j_kosi", "j_sebo_a", "j_sebo_b", "j_sebo_c", "iv_shiri_l", "iv_shiri_r" }, 0.07f, 0f, false, true),
        new("limbs", None, Both("j_ude_a", "j_ude_b", "j_asi_a", "j_asi_b", "j_asi_c"), 0.07f, 0f, false, true),
        new("tail", new[] { "Tail" }, None, 0.15f, 0f, true, false),
        new("size", None, new[] { "n_root" }, 0.04f, 0f, true, false),
    };

    /// <summary>
    /// Rolls the chosen regions: sizes a few percent up or down and, in the face, small moves; both sides the same. Locked
    /// bones and unticked regions stay as they are. Strength 1 is clearly visible but still you; 2 is a different person.
    /// </summary>
    public void Randomize(IReadOnlySet<string> regions, float strength, bool fromCurrent)
    {
        if (!Editable) return;
        Checkpoint("Variations");
        var count = RollRegions(regions, strength, fromCurrent);
        if (count == 0) SetNote("Nothing to roll: tick at least one part.");
        else SetNote("Rolled {0} part(s). Not you? Undo, or roll again.", count);
    }

    private int RollRegions(IReadOnlySet<string> regions, float strength, bool fromCurrent)
    {
        var done = new HashSet<string>(StringComparer.Ordinal);
        var count = 0;
        foreach (var region in Regions.Where(r => regions.Contains(r.Key)))
        {
            foreach (var bone in Live.Values)
            {
                var info = SculptBones.Info(bone.Name);
                var inRegion = region.Bones.Contains(bone.Name) || info is not null && region.Families.Contains(info.Family);
                if (!inRegion || Locked.Contains(bone.Name) || !done.Add(bone.Name))
                    continue;
                var twin = Mirrors(bone.Name) ? SculptBones.MirrorOf(bone.Name) : null;
                if (twin is not null)
                    done.Add(twin);

                var even = Gauss() * region.Size * strength;
                // in the model's directions: wide, high, deep (limbs and torso keep their length)
                var whd = region.EvenSize
                    ? new Vector3(even)
                    : region.Thickness
                        ? new Vector3(even + Gauss() * region.Size * 0.3f * strength, 0, even + Gauss() * region.Size * 0.3f * strength)
                        : new Vector3(even) + new Vector3(Gauss(), Gauss(), Gauss()) * region.Size * 0.4f * strength;
                whd = Clamp(whd, -0.5f, 0.5f);
                var move = region.Move > 0
                    ? new Vector3(twin is null ? 0 : Gauss(), Gauss(), Gauss()) * region.Move * strength
                    : Vector3.Zero;

                Roll(bone, whd, move, fromCurrent);
                if (twin is not null && Live.TryGetValue(twin, out var other) && !Locked.Contains(twin))
                    Roll(other, whd, move with { X = -move.X }, fromCurrent);
                count++;
            }
        }

        return count;
    }

    // ---- evolve: pick the best of a few, the next few vary around it ----

    private JObject? _evolveParent;
    private readonly List<JObject> _evolveKids = new();
    private HashSet<string> _evolveRegions = new();
    private float _evolveStrength;

    public bool Evolving => _evolveParent is not null;
    public int EvolveCount => _evolveKids.Count;
    public int EvolveShown { get; private set; } = -1;
    public int EvolveRound { get; private set; }

    /// <summary> Starts from how you look now and makes the first few variations. </summary>
    public void EvolveStart(IReadOnlySet<string> regions, float strength, int count)
    {
        if (regions.Count == 0 || Live.Count == 0 || Evolving)
        {
            SetNote("Nothing to roll: tick at least one part.");
            return;
        }

        if (!Editable) return;
        Checkpoint("Variations");
        _evolveParent = (JObject)_hand.DeepClone();
        _evolveRegions = new HashSet<string>(regions);
        _evolveStrength = strength;
        EvolveRound = 0;
        Breed(count);
    }

    private void Breed(int count)
    {
        _evolveKids.Clear();
        for (var i = 0; i < count; ++i)
        {
            _hand = (JObject)_evolveParent!.DeepClone();
            RollRegions(_evolveRegions, _evolveStrength, true);
            _evolveKids.Add(_hand);
        }

        EvolveRound++;
        EvolveShow(0);
        SetNote("Round {0}: look at each one, then take the one you like best.", EvolveRound);
    }

    /// <summary> Puts one of the variations on (−1: the one they all came from). </summary>
    public void EvolveShow(int index)
    {
        if (!Editable || _evolveParent is null)
            return;
        EvolveShown = index;
        _hand = (JObject)(index >= 0 && index < _evolveKids.Count ? _evolveKids[index] : _evolveParent).DeepClone();
        Changed();
    }

    /// <summary> The shown one becomes the starting point; the next few vary around it, a little less each round. </summary>
    public void EvolvePick()
    {
        if (!Editable || _evolveParent is null)
            return;
        if (EvolveShown >= 0 && EvolveShown < _evolveKids.Count)
            _evolveParent = _evolveKids[EvolveShown];
        _evolveStrength = MathF.Max(0.25f, _evolveStrength * 0.8f);
        Breed(_evolveKids.Count);
    }

    /// <summary> New variations around the same starting point (none of these was it). </summary>
    public void EvolveAgain()
    {
        if (_evolveParent is not null)
            Breed(_evolveKids.Count);
    }

    /// <summary> Ends evolving: with keep, what is shown stays; without, you are back where the last pick left you. </summary>
    public void EvolveEnd(bool keep)
    {
        if (_evolveParent is null)
            return;
        if (!keep)
            _hand = _evolveParent;
        _evolveParent = null;
        _evolveKids.Clear();
        EvolveShown = -1;
        Changed();
    }

    // ---- presets: a few sliders at once ----

    public static readonly (string Key, string Group, (string Slider, float Value)[] Moves)[] Presets =
    {
        ("softer", "Face", new[] { ("cheeks", 0.5f), ("jaw", -0.4f), ("lips", 0.3f), ("eyes", 0.3f), ("chin", -0.3f), ("nose", -0.2f) }),
        ("sharper", "Face", new[] { ("cheeks", -0.4f), ("jaw", -0.2f), ("chin", 0.4f), ("nose", 0.1f), ("brows", 0.2f) }),
        ("doll", "Face", new[] { ("eyes", 0.8f), ("lips", 0.4f), ("nose", -0.5f), ("jaw", -0.5f), ("chin", -0.4f), ("mouth", -0.3f), ("head", 0.3f) }),
        ("mature", "Face", new[] { ("eyes", -0.3f), ("chin", 0.3f), ("cheeks", -0.3f), ("nose", 0.2f), ("lips", -0.1f) }),
        ("curvier", "Body", new[] { ("chest", 0.5f), ("hips", 0.6f), ("waist", -0.5f), ("thighs", 0.4f) }),
        ("athletic", "Body", new[] { ("arms", 0.4f), ("thighs", 0.3f), ("calves", 0.3f), ("shoulders", 0.4f), ("waist", -0.2f) }),
        ("slender", "Body", new[] { ("waist", -0.4f), ("arms", -0.3f), ("thighs", -0.3f), ("calves", -0.3f), ("hips", -0.2f) }),
    };

    /// <summary> Adds a preset to where the sliders stand (strength 1: as written; negative: the opposite). </summary>
    public void ApplyPreset(string key, float strength)
    {
        var preset = Array.Find(Presets, p => p.Key == key);
        if (preset.Moves is null)
            return;
        if (!Editable) return;
        Checkpoint("Variations");
        foreach (var (slider, value) in preset.Moves)
            SetSlider(slider, SliderValue(slider) + value * strength);
    }

    // ---- one side onto the other ----

    /// <summary> Copies what you did by hand on one side onto the other, mirrored (fromLeft: the parts ending in _l are the model). </summary>
    public int MirrorSide(bool fromLeft)
    {
        if (!Editable) return 0;
        Checkpoint("Variations");
        var count = 0;
        foreach (var bone in Live.Values)
        {
            var isLeft = bone.Name.EndsWith("_l", StringComparison.Ordinal);
            if (isLeft != fromLeft || !bone.Name.EndsWith(fromLeft ? "_l" : "_r", StringComparison.Ordinal))
                continue;
            if (!CanChange(bone.Name) || SculptBones.MirrorOf(bone.Name) is not { } twin || !CanChange(twin) || !Live.TryGetValue(twin, out var other))
                continue;
            var (m, t, s) = Get(bone.Name);
            var (m0, t0, s0) = Read(null);
            var (bm, bt, bs) = Read(null);

            // the move, in the model's directions, flipped left to right
            var move = Vector3.Transform(m - m0, Stand(bone));
            var mine = ToLocal(other, move with { X = -move.X });

            // the turn: as a turn in the model, flipped (a mirror keeps X and W and flips Y and Z), back into the twin's own directions
            var dq = Quaternion.Inverse(ToQuaternion(t0)) * ToQuaternion(t);
            var local = SculptMath.MirrorTurn(dq, Stand(bone), Stand(other));
            var turn = ToEuler(ToQuaternion(bt) * local);

            var size = new Vector3(bs.X * Safe(s.X, s0.X), bs.Y * Safe(s.Y, s0.Y), bs.Z * Safe(s.Z, s0.Z));
            Set(twin, bm + mine, turn, size);
            count++;
        }

        if (count == 0) SetNote("No left and right parts found.");
        else SetNote("{0} part(s) copied to the other side.", count);
        return count;

        static float Safe(float a, float b)
            => b <= 0.0001f ? 1 : a / b;
    }

    /// <summary> A touch of difference between left and right in the face, as real faces have. </summary>
    public void TouchOfAsymmetry()
    {
        if (!Editable) return;
        Checkpoint("Variations");
        var count = 0;
        foreach (var bone in Live.Values)
        {
            if (!bone.Name.EndsWith("_l", StringComparison.Ordinal) || Locked.Contains(bone.Name))
                continue;
            if (SculptBones.Info(bone.Name) is not { Family: "Face" or "Eyes" or "Cheeks" or "Lips" or "Jaw" })
                continue;
            var side = _random.Next(2) == 0 ? bone.Name : SculptBones.MirrorOf(bone.Name);
            if (side is null || !Live.TryGetValue(side, out var one))
                continue;
            var (m, t, s) = Get(one.Name);
            Set(one.Name, m + ToLocal(one, new Vector3(Gauss(), Gauss(), Gauss()) * 0.00025f), t, s * new Vector3(MathF.Exp(Gauss() * 0.012f)));
            count++;
        }

        SetNote("{0} part(s) nudged a hair, each on one side only.", count);
    }

    private void Roll(LiveBone bone, Vector3 wideHighDeep, Vector3 modelMove, bool fromCurrent)
    {
        var (m, t, s) = fromCurrent ? Get(bone.Name) : Read(null);
        Set(bone.Name, m + ToLocal(bone, modelMove), t, s * LocalSize(bone, wideHighDeep));
    }

    private float Gauss()
    {
        // two uniform numbers make one bell-shaped one, cut at 2.5 so nothing goes wild
        var u = 1.0 - _random.NextDouble();
        var v = _random.NextDouble();
        return (float)Math.Clamp(Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v), -2.5, 2.5);
    }

}
