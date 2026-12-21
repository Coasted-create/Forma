using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

/// <summary>Values are relative to identity. A layer never contains an editable copy of the user's saved profile.</summary>
public sealed class EditLayer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public Guid? VariantGroup { get; set; }
    public string Name { get; set; } = "Layer";
    public bool Visible { get; set; } = true;
    public bool Locked { get; set; }
    public float Strength { get; set; } = 1;
    public JObject Hand { get; set; } = new();
    public Dictionary<string, float> Sliders { get; set; } = new(StringComparer.Ordinal);
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<string, float>? FaceWeightsV1 { get; set; }
    // Holds a slider's previous value on protected bones. Unlocking alone must not change the result.
    public Dictionary<string, Dictionary<string, float>> Exclusions { get; set; } = new(StringComparer.Ordinal);
    [JsonIgnore] public bool Editable => Visible && !Locked && Strength > 0;
    [JsonIgnore] public bool HasEdits => Hand.Count + Sliders.Count + Exclusions.Count > 0;
    internal void Clear()
    {
        Hand = new();
        Sliders.Clear();
        FaceWeightsV1 = null;
        Exclusions.Clear();
    }
}

public sealed class LayerDocument
{
    public const int Limit = 32;
    public const int CurrentVersion = 2;
    public int Version { get; set; } = CurrentVersion;
    public List<EditLayer> Layers { get; set; } = [];
    public Guid Selected { get; set; }
    public HashSet<string> Masks { get; set; } = new(StringComparer.Ordinal);
    [JsonIgnore] public EditLayer Current => Layers.First(l => l.Id == Selected);
    [JsonIgnore] public bool HasChanges => Layers.Any(l => l.HasEdits);
    public static LayerDocument Empty()
    {
        var document = new LayerDocument();
        document.Add(new() { Name = Loc.T("Proportions") });
        return document;
    }

    internal bool Add(EditLayer layer)
    {
        if (Layers.Count >= Limit) return false;
        if (layer.Id == Guid.Empty || Layers.Any(x => x.Id == layer.Id)) layer.Id = Guid.NewGuid();
        Layers.Add(layer);
        Selected = layer.Id;
        return true;
    }
    internal bool Remove(Guid id)
    {
        var i = Layers.FindIndex(x => x.Id == id);
        if (i < 0 || Layers.Count == 1 || Layers[i].Locked) return false;
        Layers.RemoveAt(i);
        if (Selected == id) Selected = Layers[Math.Min(i, Layers.Count - 1)].Id;
        return true;
    }
    internal bool Move(Guid id, int offset)
    {
        int i = Layers.FindIndex(x => x.Id == id), j = i + offset;
        if (offset is not (-1 or 1) || i < 0 || j < 0 || j >= Layers.Count || Layers[i].Locked || Layers[j].Locked) return false;
        (Layers[i], Layers[j]) = (Layers[j], Layers[i]);
        return true;
    }
    internal string Snapshot() => JsonConvert.SerializeObject(this, Formatting.None, ShapeCodec.Settings);
    internal static LayerDocument Parse(string snapshot)
    {
        var root = ShapeCodec.ParseObject(snapshot);
        var version = (int?)root["Version"] ?? 1;
        if (version > CurrentVersion) throw new NotSupportedException("A newer version of Forma is required.");
        if (version < 1) throw new InvalidDataException("Unsupported layer version.");
        if (version == 1 && root["Layers"] == null && root["h"] is JObject hand)
        {
            var migrated = Empty();
            migrated.Current.Hand = hand;
            migrated.Current.Sliders = root["s"]?.ToObject<Dictionary<string, float>>() ?? new();
            migrated.Validate();
            return migrated;
        }
        if (root["Layers"] is not JArray layers || layers.Count is < 1 or > Limit)
            throw new InvalidDataException("Invalid layer list.");
        var doc = root.ToObject<LayerDocument>(JsonSerializer.Create(ShapeCodec.Settings)) ?? throw new InvalidDataException();
        if (version == 1 && doc.Selected == Guid.Empty) doc.Selected = doc.Layers[0].Id;
        doc.Version = CurrentVersion;
        doc.Validate();
        return doc;
    }

    internal void Validate()
    {
        if (Layers == null || Layers.Count is < 1 or > Limit || Layers.Any(x => x == null || x.Id == Guid.Empty) ||
            Layers.Select(x => x.Id).Distinct().Count() != Layers.Count || !Layers.Any(x => x.Id == Selected) ||
            Masks == null || Masks.Count > 4096 || Masks.Any(k => !ShapeCodec.IsBone(k))) throw new InvalidDataException("Invalid layer document.");
        var entries = 0;
        foreach (var layer in Layers)
        {
            if (string.IsNullOrWhiteSpace(layer.Name) || layer.Name.Length > 96 || layer.Name.Any(c => char.IsControl(c) || c == '#') ||
                !float.IsFinite(layer.Strength) || layer.Strength is < 0 or > 1 || layer.Hand == null ||
                layer.Sliders == null || layer.Exclusions == null) throw new InvalidDataException("Invalid layer.");
            ShapeCodec.ValidateBones(layer.Hand, true);
            if (layer.FaceWeightsV1 is { } weights && (weights.Count is < 1 or > 512 ||
                weights.Any(p => !p.Key.StartsWith("j_f_", StringComparison.Ordinal) || !ShapeCodec.IsBone(p.Key) ||
                    !float.IsFinite(p.Value) || p.Value is < .02f or > 1)))
                throw new InvalidDataException("Invalid face mesh weights.");
            entries += layer.Hand.Count;
            foreach (var (key, value) in layer.Sliders) CheckSlider(key, value);
            foreach (var (key, values) in layer.Exclusions)
            {
                if (values == null || values.Count > 4096) throw new InvalidDataException();
                CheckSlider(key, 0);
                entries += values.Count;
                foreach (var (name, value) in values)
                {
                    if (!ShapeCodec.IsBone(name)) throw new InvalidDataException();
                    CheckSlider(key, value);
                }
            }
        }
        if (entries > 16384) throw new InvalidDataException("Too many layer entries.");
        static void CheckSlider(string key, float value)
        {
            if (!float.IsFinite(value) || Math.Abs(value) > 2 || !Sculptor.Sliders.Any(s => s.Key == key)) throw new InvalidDataException("Invalid slider.");
        }
    }
}
