// Modified for Forma, based on Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace Forma;

/// <summary>
/// Forma window, shared selection and session lifecycle. Mode-specific panels live under UI.
/// </summary>
public sealed partial class SculptWindow : Window
{
    private readonly Plugin _plugin;
    private Sculptor Sculptor => _plugin.Sculptor;
    private Configuration Config => _plugin.Config;

    private string? _selected;
    private string? _dragging;
    private bool _turning;
    private float _rightTravel;
    private bool _grabHovered;
    private Vector2? _grabMin;
    private Vector2 _grabSize;
    private DateTime _lastWheelCheckpoint;
    private string _shapeName = string.Empty;
    private long _messageUntil;
    private int _messageLanguage;
    private string _notice = "";
    private string _message
    {
        get => Loc.Version == _messageLanguage && Environment.TickCount64 < _messageUntil ? _notice : "";
        set { _notice = value; _messageLanguage = Loc.Version; _messageUntil = Environment.TickCount64 + 5000; }
    }
    private string _find = string.Empty;
    private double _drawMs;
    private readonly LiveSurface _surface;
    private bool _hideDots;
    private Quaternion _rootRotation = Quaternion.Identity;
    private Vector3 _rootScale = Vector3.One;

    private readonly HashSet<string> _regions = new() { "lips", "eyes", "nose", "cheeks" };
    private float _strength = 1f;
    private bool _fromCurrent;
    private int _blendTarget = -1; // -1: how I started
    private float _blend;
    private float _presetStrength = 1f;
    private bool _evolvePlay;
    private DateTime _evolveNext;
    private SculptShape? _pictureFor;
    private int _pictureIn;

    private readonly IEditorViewport _viewport;
    public SculptWindow(Plugin plugin) : this(plugin, new LiveViewport(plugin.GameGui,()=>plugin.Sculptor.Actor is { InPose:true })) { }
    internal SculptWindow(Plugin plugin, IEditorViewport viewport)
        : base("Forma###FormaMain", ImGuiWindowFlags.NoCollapse)
    {
        _plugin = plugin;
        _viewport = viewport;
        _surface = new LiveSurface(plugin);
        AllowBackgroundBlur = false;
        RespectCloseHotkey = false;
        SizeConstraints = FullConstraints;
        Size = new Vector2(550, 780);
        SizeCondition = ImGuiCond.FirstUseEver;

        // a button in the title bar that makes the window small (the dots keep working)
        _smallButton = new TitleBarButton
        {
            Icon = FontAwesomeIcon.WindowMinimize,
            IconOffset = new Vector2(2.5f, 1f),
            Priority = 100, // next to the close button, before Dalamud's own menu button
            Click = _ => ToggleSmall(),
            ShowTooltip = () => ImGui.SetTooltip(_small
                ? Loc.T("Back to the full window")
                : Loc.T("Make the window small: only the top row stays, the dots keep working")),
        };
        TitleBarButtons.Add(_smallButton);
    }

    private const ImGuiWindowFlags FullFlags = ImGuiWindowFlags.NoCollapse;
    private static readonly WindowSizeConstraints FullConstraints = new() { MinimumSize = new Vector2(460, 390), MaximumSize = new Vector2(1050, 1800) };

    private readonly TitleBarButton _smallButton;
    private bool _small;
    private Vector2 _fullSize;
    private bool _restoreSize;

    private void ToggleSmall()
    {
        _small = !_small;
        _smallButton.Icon = _small ? FontAwesomeIcon.WindowMaximize : FontAwesomeIcon.WindowMinimize;
    }

    public override void PreDraw()
    {
        // small: as large as its one row, no minimum
        Flags = _small ? FullFlags | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoScrollbar : FullFlags;
        SizeConstraints = _small ? null : FullConstraints;
        Theme.SetAccent(Config.Accent);
        _plugin.Theme.Push();
        // The title buttons are drawn after Draw but before End. Set their spacing
        // before Begin so the ImGui stack has the same depth at both boundaries.
        var style = ImGui.GetStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.ItemInnerSpacing, new Vector2(style.FramePadding.X + 8f * Theme.S, style.ItemInnerSpacing.Y));
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar();
        _plugin.Theme.Pop();
    }

    public override void OnClose()
    {
        Sculptor.Stop();
        ReleaseScene();
        _plugin.AllowVisualsOnce = false;
        _plugin.SaveConfig();
    }
    internal void ReleaseScene()
    {
        _surface.Clear();
        _pictureFor = null;
        _selected = null;
        _selection.Clear();
        _binding = null;
        _zone = _zoneOfPart = null;
        _grabMin = null;
        _grabHovered = false;
        _cancelledPress = false;
        _benchDrag = null;
        _message = "";
        _context = null;
        _surfacePick = null;
        _isolated = null;
        ReleaseGroup();
        _evolvePlay = false;
        _shapeName = "";
        _rename = "";
        _layerRename = "";
        _category = "";
        _tags = "";
        _galleryFilter = "";
        _gallerySelection = null;
        _changeCache = null;
        _compareVersion = null;
        _saveArea = "";
        _blendTarget = -1;
        _blend = 0;
        _templates = null;
        _nextTemplates = 0;
        _requestedContext = false;
        _copied = null;
        _plugin.AllowVisualsOnce = false;
        _dragging = null;
        _dragHit = null;
        _stroke.Clear();
        _highlights.Clear();
        _projected.Clear();
        _aimGroup = null;
        SetHatHidden(false);
        CloseWorkbench();
        CloseBodyStudio();
        ClearReview();
        ClearReference();
        ClearComparison();
        ClearDesignCards();
        _timelineScales.Clear();
        _localPrompt=_localAvoid=_collection=_collectionName="";
        _briefName = "";
        _bench?.Clear();
        _skin.Clear();
        _plugin.Camera.End();
        if (_small) ToggleSmall();
    }

    public override void Draw()
    {
        // the size of the full window is remembered, and put back when you come out of the small one
        if (_small)
            _restoreSize = true;
        else if (_restoreSize)
        {
            if (_fullSize.X > 0)
                ImGui.SetWindowSize(_fullSize);
            _restoreSize = false;
        }
        else
            _fullSize = ImGui.GetWindowSize();

        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        ImGui.PushStyleVar(ImGuiStyleVar.ItemInnerSpacing, new Vector2(8, 6) * Theme.S);
        try { DrawContent(); }
        finally { ImGui.PopStyleVar(); }
        _drawMs = .9 * _drawMs + .1 * System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

}
