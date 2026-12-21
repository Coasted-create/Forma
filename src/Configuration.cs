// Rewritten for Forma from Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Dalamud.Configuration;
using Newtonsoft.Json;

namespace Forma;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public const int CurrentVersion = 2;
    public int Version { get; set; } = CurrentVersion;
    public string Language { get; set; } = "auto";
    [JsonProperty] internal AssistantApp PreferredAssistant { get; set; }
    public string AssistantStyle { get; set; } = "";
    public string AvoidStyle { get; set; } = "";
    public int PreferredIntensity { get; set; } = 35;
    [JsonProperty] internal List<DesignBrief> Briefs { get; set; } = [];
    [JsonProperty] internal List<BoneGroup> BoneGroups { get; set; } = [];
    public Vector3 Accent { get; set; } = new(.36f, .84f, .78f);
    public bool Natural { get; set; } = true;
    public bool Symmetry { get; set; } = true;
    public HashSet<string> AsymmetricRegions { get; set; } = [];
    public bool Frozen { get; set; }
    public float Speed { get; set; } = 1;
    public bool FocusOnZone { get; set; } = true;
    public bool SkinDots { get; set; } = true;
    public bool BenchPull { get; set; } = true;
    public bool BenchHair { get; set; }
    public float NudgeStep { get; set; } = .2f;
    public bool HideFarSide { get; set; } = true;
    public float DotSize { get; set; } = 1;
    public float HighlightOpacity { get; set; } = .36f;
    public bool TestLine { get; set; }
    public EditorMode LastMode { get; set; }
    public EditorMode DefaultMode { get; set; }
    public bool RememberMode { get; set; } = true;
    public bool CompactNavigation { get; set; }
    public bool ShowHints { get; set; } = true;
    public bool CapturePictures { get; set; } = true;
    public bool GalleryGrid { get; set; }
    public bool AllowWardrobe { get; set; }
    public bool AllowOutfitFit { get; set; }
    public bool AlwaysShowCamera { get; set; }
    public Dictionary<EditorMode, ModeSettings> Modes { get; set; } = [];
    public Dictionary<EditorAction, KeyChord> Bindings { get; set; } = KeyChord.Defaults();
    [JsonIgnore] public ModeSettings Current => For(LastMode);
    [JsonIgnore] public HashSet<string> Dots => Current.Groups;
    [JsonIgnore] public HashSet<string> HiddenDots => Current.Hidden;
    [JsonIgnore] public float Brush => LastMode == EditorMode.Sculpt || LastMode == EditorMode.Custom && Current.Custom.HasFlag(Tools.Brush) ? Current.Radius : 0;
    public ModeSettings For(EditorMode mode)
    {
        if (!Modes.TryGetValue(mode, out var result) || result == null)
            Modes[mode] = result = new() { Space = mode == EditorMode.Precision ? AxisSpace.Local : AxisSpace.Body };
        return result;
    }
    public void Migrate()
    {
        if (Version > CurrentVersion) throw new NotSupportedException("A newer version of Forma is required.");
        Modes ??= [];
        Bindings ??= [];
        AsymmetricRegions ??= [];
        AssistantStyle = CleanStyle(AssistantStyle);
        AvoidStyle = CleanStyle(AvoidStyle);
        PreferredIntensity = Math.Clamp(PreferredIntensity, 5, 100);
        BoneGroups = BoneGroup.Normalize(BoneGroups);
        Briefs = (Briefs ?? []).Where(b => b != null && !string.IsNullOrWhiteSpace(b.Name))
            .Select(b => DesignBrief.Create(b.Name, b.Style, b.Avoid, b.Intensity))
            .Where(b => b.Name.Length > 0).DistinctBy(b => b.Name, StringComparer.OrdinalIgnoreCase).Take(24).ToList();
        if (!Enum.IsDefined(LastMode)) LastMode = EditorMode.Direct;
        if (!Enum.IsDefined(PreferredAssistant)) PreferredAssistant = AssistantApp.Codex;
        if (!Enum.IsDefined(DefaultMode)) DefaultMode = EditorMode.Direct;
        if (Language is not ("de" or "en" or "auto")) Language = "auto";
        if (!float.IsFinite(Accent.LengthSquared())) Accent = new(.36f, .84f, .78f);
        Accent = Vector3.Clamp(Accent, Vector3.Zero, Vector3.One);
        Speed = Finite(Speed, .05f, 1, 1);
        NudgeStep = Finite(NudgeStep, .05f, 2, .2f);
        DotSize = Finite(DotSize, .5f, 2.5f, 1);
        HighlightOpacity = Finite(HighlightOpacity, 0, 1, .36f);
        var used = new HashSet<KeyChord>();
        foreach (var (action, defaultKey) in KeyChord.Defaults())
        {
            if (!Bindings.TryGetValue(action, out var key) || !key.IsValid) key = defaultKey;
            Bindings[action] = KeyChord.Pointer(action) || used.Add(key) ? key : default;
        }
        foreach (var mode in Enum.GetValues<EditorMode>())
        {
            var p = For(mode);
            p.Groups ??= new ModeSettings().Groups;
            p.Hidden ??= [];
            p.Sensitivity = Finite(p.Sensitivity, .1f, 3, 1);
            p.Radius = Finite(p.Radius, .002f, .4f, .04f);
            p.Strength = Finite(p.Strength, .01f, 1, .65f);
            p.Hardness = Finite(p.Hardness, 0, 1, .35f);
            p.Smoothing = Finite(p.Smoothing, 0, 1, .4f);
            p.Spread = Finite(p.Spread, 0, 1, .45f);
            p.LockedAxes &= 7;
            p.Custom &= Tools.Surface | Tools.Points | Tools.Gizmo | Tools.Brush | Tools.Sliders | Tools.Expert | Tools.Smart;
            if ((p.Custom & (Tools.Brush | Tools.Smart)) != 0) p.Custom |= Tools.Surface;
            if (p.Custom == 0) p.Custom = Tools.Surface;
            if (mode == EditorMode.Custom)
            {
                if (p.Custom.HasFlag(Tools.Brush)) p.Custom &= ~Tools.Smart;
                p.Smart = p.Custom.HasFlag(Tools.Smart);
            }
            p.SliderCategory = Math.Clamp(p.SliderCategory, 0, 4);
            if (!Enum.IsDefined(p.SliderSide)) p.SliderSide = EditSide.Both;
            if (!Enum.IsDefined(p.Operation)) p.Operation = Operation.Move;
            if (!Enum.IsDefined(p.Space)) p.Space = AxisSpace.Body;
            if (!Enum.IsDefined(p.Brush)) p.Brush = BrushTool.Pull;
            if (!Enum.IsDefined(p.Reach)) p.Reach = BrushReach.Connected;
        }
        Version = CurrentVersion;
        static float Finite(float v, float min, float max, float fallback) => float.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;
    }

    internal static string CleanStyle(string? text)
        => new string((text ?? "").Where(c => !char.IsControl(c) && !char.IsSurrogate(c)).Take(160).ToArray());
}
