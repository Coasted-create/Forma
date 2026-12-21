using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace Forma;

public sealed partial class SculptWindow
{
    private bool _bodyStudioOpen, _studioFailure, _studioHair = true, _studioPoseApplied = true;
    private BodyStudioFeed? _studioFeed;
    private bool _studioTextures;
    private StudioBackdrop _backdrop;
    private float _studioRim = 16, _studioWarmth;
    private IReadOnlyList<Model.LiveModel>? _studioSource;
    private int _texturedCount, _visibleCount;
    private IDalamudTextureWrap? _studioTexture;
    private StudioLighting _studioLight = StudioLighting.Soft;
    private StudioPose _studioPose;
    private int _studioFit, _studioOmitted;
    private uint _studioHiddenSlots;
    private Vector2 _studioPan;
    private float _studioZoom = 1, _studioYaw, _studioPitch;

    private void DrawBodyStudioButton()
    {
        if (ImGui.Button(_bodyStudioOpen ? Loc.T("Close body studio") : Loc.T("Open body studio")))
        {
            if (_bodyStudioOpen) CloseBodyStudio();
            else _bodyStudioOpen = true;
        }
        Tip(Loc.T("Inspect your character in clay or with local textures. Studio poses and lighting only affect this window."));
    }

    private void CloseBodyStudio()
    {
        _bodyStudioOpen = false;
        _studioPose = StudioPose.Current;
        _studioYaw = _studioPitch = 0;
        DropStudioFrame();
    }

    private void DropStudioFrame()
    {
        ResetStudioMaterials();
        _studioHiddenSlots = 0;
        _studioHair = true;
        _studioTexture?.Dispose();
        _studioTexture = null;
        _studioFailure = false;
        _studioPoseApplied = true;
        _studioOmitted = 0;
        FitBodyStudio();
    }

    private void ResetStudioMaterials()
    {
        _studioFeed?.Dispose();
        _studioFeed = null;
        _studioSource = null;
        _visibleCount = _texturedCount = 0;
    }

    private void FitBodyStudio()
    {
        _studioFit++;
        _studioZoom = 1;
        _studioPan = Vector2.Zero;
    }

    private void DrawBodyStudio(Dictionary<string, LiveBone> bones, float s)
    {
        ImGui.SetNextWindowSize(new Vector2(510, 700) * s, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(390, 350) * s, new Vector2(3600, 3600));
        bool open = true;
        try
        {
            if (ImGui.Begin("Forma  /  " + Loc.T("Body studio") + "###formaBodyStudio", ref open,
                ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            {
                try { BodyStudioCanvas(bones, s); }
                catch (Exception ex)
                {
                    _plugin.Log.Warning(ex, "Forma body studio preview stopped.");
                    DropStudioFrame();
                    _studioFailure = true;
                }
            }
        }
        finally { ImGui.End(); }
        if (!open) CloseBodyStudio();
    }

    private void BodyStudioCanvas(Dictionary<string, LiveBone> bones, float s)
    {
        var current = _surface.Current;
        if (_studioFeed != null && (!ReferenceEquals(current?.Picker, _studioFeed.Source) || !Sculptor.ByRestPose))
            DropStudioFrame();
        if (current == null || current.Picker.MeshCount == 0 || !Sculptor.ByRestPose)
        {
            Wrapped(Theme.Muted, _surface.Loading ? Loc.T("Loading model…") :
                Loc.T("A matching skeleton and a weighted model are required. Reload the model under Settings."));
            return;
        }
        if (_studioFailure)
        {
            Wrapped(Theme.Warn, Loc.T("The clay preview stopped. Retry with the default framing or reload the model under Settings."));
            if (ImGui.Button(Loc.T("Retry preview"))) DropStudioFrame();
            return;
        }
        float gap = 4 * s;
        var width = (ImGui.GetContentRegionAvail().X - 4 * gap) / 5;
        void View(string title, float yaw)
        {
            if (Theme.Button(title, new(width, ImGui.GetFrameHeight())))
            {
                _studioPitch = 0;
                _studioYaw = yaw;
                FitBodyStudio();
            }
            ImGui.SameLine(0, gap);
        }
        View(Loc.T("Front"), 0);
        View(Loc.T("¾"), -MathF.PI / 4);
        View(Loc.T("Side"), -MathF.PI / 2);
        View(Loc.T("Back"), MathF.PI);
        if (Theme.Button(Loc.T("Fit"), new(width, ImGui.GetFrameHeight()))) FitBodyStudio();

        static string PoseName(StudioPose pose) => pose switch
        {
            StudioPose.A => Loc.T("A-pose"),
            StudioPose.T => Loc.T("T-pose"),
            StudioPose.Relaxed => Loc.T("Relaxed"),
            StudioPose.Forward => Loc.T("Arms forward"),
            StudioPose.Raised => Loc.T("Raised arms"),
            StudioPose.Hips => Loc.T("Bent elbows"),
            StudioPose.Stride => Loc.T("Mid-stride"),
            StudioPose.Seated => Loc.T("Seated"),
            StudioPose.Crouch => Loc.T("Crouching"),
            _ => Loc.T("Live pose")
        };
        float right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        ImGui.SetNextItemWidth(138 * s);
        if (ImGui.BeginCombo("##studioPose", PoseName(_studioPose)))
        {
            try
            {
                foreach (var pose in Enum.GetValues<StudioPose>())
                    if (ImGui.Selectable(PoseName(pose), pose == _studioPose))
                    {
                        _studioPose = pose;
                        FitBodyStudio();
                    }
            }
            finally { ImGui.EndCombo(); }
        }
        Tip(Loc.T("Pose previews affect only this window. Your in-game animation stays active."));
        ImGui.SameLine(0, gap);
        if (ImGui.Button(Loc.T("Light"))) ImGui.OpenPopup("##bodyLight");
        if (ImGui.BeginPopup("##bodyLight"))
        {
            try
            {
                void Preset(string label, StudioLighting light, float rim, float warmth, StudioBackdrop sky)
                {
                    if (ImGui.Button(label))
                        (_studioLight, _studioRim, _studioWarmth, _backdrop) = (light, rim, warmth, sky);
                }
                Preset(Loc.T("Golden hour"), new(-45, 16, 44, 26), 42, .8f, StudioBackdrop.Dawn);
                ImGui.SameLine();
                Preset(Loc.T("Moonlight"), new(46, 38, 28, 12), 72, -.7f, StudioBackdrop.Midnight);
                ImGui.SameLine();
                Preset(Loc.T("Catalogue"), new(-16, 14, 62, 48), 20, 0, StudioBackdrop.Mist);
                ImGui.Separator();
                _studioLight = DrawStudioLighting(s, _studioLight);
                ImGui.SetNextItemWidth(168 * s);
                ImGui.SliderFloat(Loc.T("Rim light"), ref _studioRim, 0, 110, "%.0f", ImGuiSliderFlags.AlwaysClamp);
                ImGui.SetNextItemWidth(168 * s);
                ImGui.SliderFloat(Loc.T("Warmth"), ref _studioWarmth, -1, 1, "%.2f", ImGuiSliderFlags.AlwaysClamp);
                ImGui.SetNextItemWidth(168 * s);
                if (ImGui.BeginCombo(Loc.T("Background"), Loc.Name(_backdrop)))
                {
                    foreach (var value in Enum.GetValues<StudioBackdrop>())
                        if (ImGui.Selectable(Loc.Name(value), value == _backdrop)) _backdrop = value;
                    ImGui.EndCombo();
                }
                if (ImGui.Button(Loc.T("Reset lighting")))
                {
                    _studioRim = 16;
                    _studioWarmth = 0;
                    _backdrop = StudioBackdrop.Plain;
                    _studioLight = StudioLighting.Soft;
                }
            }
            finally { ImGui.EndPopup(); }
        }
        DrawStudioParts(current.Picker.StudioParts, right, gap, s);
        if (ImGui.Checkbox(Loc.T("Textures"), ref _studioTextures)) ResetStudioMaterials();
        Tip(Loc.T("Local material preview. Game dyes, shaders and character colors can differ. Unsupported meshes stay in clay."));
        var source = _studioTextures ? _surface.Materials : null;
        if (!ReferenceEquals(_studioSource, source)) ResetStudioMaterials();
        if (_studioTextures)
        {
            ImGui.SameLine();
            ImGui.TextColored(_texturedCount == 0 ? Theme.Warn : Theme.Muted, _visibleCount == 0 || source == null
                ? Loc.T("Loading…") : Loc.F("{0}/{1} textured meshes", _texturedCount, _visibleCount));
        }

        if (!_studioPoseApplied) Wrapped(Theme.Warn, Loc.T("Arm joints unavailable. Showing the live pose."));
        if (current.Unfitted != 0)
            Wrapped(Theme.Warn, Loc.T("Missing fit data for some equipment. Check the affected pieces under Parts."));
        if (_studioOmitted != 0 || current.Failed != 0 || current.Picker.Skipped != 0)
            Wrapped(Theme.Warn, Loc.T("Some unsupported parts are hidden in this preview."));
        var size = ImGui.GetContentRegionAvail();
        size.Y -= ImGui.GetTextLineHeightWithSpacing();
        if (size.X < 60 || size.Y < 60) return;
        var min = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##bodyCanvas", size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        var io = ImGui.GetIO();
        bool scrolling = ImGui.IsItemHovered() && io.MouseWheel != 0;
        if (scrolling)
        {
            var mouse = (io.MousePos - min) / size - new Vector2(.5f);
            var prior = _studioZoom;
            _studioZoom = Math.Clamp(prior * MathF.Pow(1.15f, io.MouseWheel), .5f, 9f);
            _studioPan += (mouse - _studioPan) * (1f - _studioZoom / prior);
        }
        if (ImGui.IsItemActive() && !ImGui.IsItemActivated())
        {
            if (ImGui.IsMouseDown(ImGuiMouseButton.Middle)) _studioPan += io.MouseDelta / size;
            else
            {
                _studioYaw = MathF.IEEERemainder(_studioYaw + io.MouseDelta.X * .01f, MathF.Tau);
                _studioPitch = Math.Clamp(_studioPitch + io.MouseDelta.Y * .01f, -1.5f, 1.5f);
            }
        }

        if (_studioFeed == null)
        {
            _studioSource = source;
            _studioFeed = new BodyStudioFeed(current.Picker, Sculptor.Rest, source == null ? null :
                token => StudioMaterials.Load(source, path => _plugin.Data.GetFile(path)?.Data, token));
        }
        var (w, h) = BodyStudioView.Resolution(size, scrolling || ImGui.IsItemActive());
        var view = new BodyStudioView(w, h, _studioYaw, _studioPitch, _studioPan, _studioZoom,
            _studioPose, _studioLight, _studioHair, _studioFit, _studioHiddenSlots, _backdrop, _studioRim, _studioWarmth);
        _studioFeed.Update(view, bones, Environment.TickCount64, UploadStudio);
        var draw = ImGui.GetWindowDrawList();
        if (_studioTexture is { } texture) draw.AddImage(texture.Handle, min, min + size);
        else
        {
            draw.AddRectFilled(min, min + size, Theme.U32(_studioLight.Background));
            draw.AddText(min + new Vector2(12 * s), Theme.U32(Theme.Text), Loc.T("Loading model…"));
        }
        var help = Loc.T("Drag to orbit · Wheel to zoom · Middle drag to pan");
        ImGui.TextColored(Theme.Faint, ImGui.CalcTextSize(help).X <= size.X ? help : Loc.T("Mouse controls"));
        Tip(help);
    }

    private void DrawStudioParts(uint present, float right, float gap, float s)
    {
        if ((present & BodyStudioView.HairPart) != 0)
        {
            ImGui.SameLine(0, gap + 3 * s);
            ImGui.BeginDisabled(BodyStudioView.Visible(present, _studioHiddenSlots, false) == 0);
            if (ImGui.Checkbox(Loc.T("Hair"), ref _studioHair)) FitBodyStudio();
            ImGui.EndDisabled();
        }

        var gear = present & BodyStudioView.Gear;
        if (gear == 0) return;
        var label = Loc.T("Parts");
        var width = ImGui.CalcTextSize(label).X + ImGui.GetStyle().FramePadding.X * 2;
        if (ImGui.GetItemRectMax().X + gap + width <= right) ImGui.SameLine(0, gap);
        if (Theme.Button(label, new(width, ImGui.GetFrameHeight()),
                _studioHiddenSlots == 0 ? Theme.Kind.Secondary : Theme.Kind.Primary, id: "##studioPartsButton"))
            ImGui.OpenPopup("##studioParts");
        Tip(Loc.T("Hide overlapping gear in the preview. Your in-game outfit stays unchanged."));
        if (!ImGui.BeginPopup("##studioParts")) return;
        try
        {
            if (ImGui.Button(Loc.T("Show all")))
            {
                _studioHiddenSlots = 0;
                _studioHair = true;
            }
            ImGui.Separator();
            while (gear != 0)
            {
                int slot = BitOperations.TrailingZeroCount(gear);
                uint bit = 1u << slot;
                gear &= ~bit;
                var name = slot switch
                {
                    0 => Loc.T("Headgear"), 1 => Loc.T("Top"), 2 => Loc.T("Hands"),
                    3 => Loc.T("Legs"), 4 => Loc.T("Feet"), 5 => Loc.T("Earrings"),
                    6 => Loc.T("Necklace"), 7 => Loc.T("Bracelet"), 8 => Loc.T("Right ring"),
                    9 => Loc.T("Left ring"), 16 => Loc.T("Facewear"), _ => Loc.T("Facewear 2")
                };
                bool show = (_studioHiddenSlots & bit) == 0;
                ImGui.BeginDisabled(BodyStudioView.Visible(present, _studioHiddenSlots | bit, _studioHair) == 0);
                if (ImGui.Checkbox(name, ref show)) _studioHiddenSlots ^= bit;
                ImGui.EndDisabled();
            }
            ImGui.PushTextWrapPos(220 * s);
            ImGui.TextColored(Theme.Muted, Loc.T("Hiding a piece also hides any skin built into it."));
            ImGui.PopTextWrapPos();
        }
        finally { ImGui.EndPopup(); }
    }

    // Keep host-specific texture creation on the UI thread, separate from the renderer.
    internal Func<Plugin, StudioImage, IDalamudTextureWrap> CreateStudioTexture { get; set; }
        = static (plugin, frame) => plugin.Textures.CreateFromRaw(
            RawImageSpecification.Rgba32(frame.Width, frame.Height), frame.Pixels, "Forma.BodyStudio");

    private void UploadStudio(StudioImage frame)
    {
        var texture = CreateStudioTexture(_plugin, frame);
        _studioTexture?.Dispose();
        _studioTexture = texture;
        _texturedCount = frame.Textured;
        _visibleCount = frame.Visible;
        _studioOmitted = frame.Omitted;
        _studioPoseApplied = frame.PoseApplied;
    }
}
