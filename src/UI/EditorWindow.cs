using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Forma;

public sealed partial class SculptWindow
{
    private static readonly string BuildVersion = typeof(Plugin).Assembly.GetName().Version!.ToString();
    private enum Panel { Tools, Layers, Presets, Variations, History, Reference, Studio, Camera, Designer, Guide, Settings }
    private Panel _panel;
    private EditorModeManager Modes => _plugin.Modes;
    private ModeSettings Prefs => Modes.Preferences;
    private readonly HashSet<string> _selection = new(StringComparer.Ordinal);
    private string? _context;
    private string? _surfacePick;
    private string? _isolated;
    private bool _keyboardActive;
    private bool _cancelledPress;
    private bool _originalHeld, _compareHeld;
    private int _missingRig;
    private ulong _sessionCharacter;
    internal long LastDraw { get; private set; }

    private void Select(string name, bool multi)
    {
        if (!multi) _selection.Clear();
        if (multi && _selection.Contains(name) && _selection.Count > 1)
        {
            _selection.Remove(name);
            _selected = _selection.First();
        }
        else { _selection.Add(name); _selected = name; }
        _zone = _zoneOfPart == _selected && _zone != null ? _zone : GroupOf(_selected);
        _zoneOfPart = _selected;
    }

    private void Switch(EditorMode mode)
    {
        _isolated = null;
        ReleaseGroup();
        EndStroke(false);
        _benchMode = 0;
        _benchDrag = null;
        Go(Panel.Tools);
        Modes.Switch(mode);
        _binding = null;
        _surfacePick = null;
        _panel = Panel.Tools;
        _plugin.SaveConfig();
    }
    private void DrawContent()
    {
        LastDraw = Environment.TickCount64;
        var s = Theme.S;
        if (!Sculptor.Active)
        {
            DrawWelcome(s);
            return;
        }
        if (Sculptor.Actor is not { } current || current != _plugin.CurrentActor())
        {
            Sculptor.Stop(false);
            return;
        }
        var bones = SculptBones.Read(current.Address, out _rootRotation, out _rootScale);
        if (!bones.ContainsKey("j_kao") || !bones.ContainsKey("j_kosi") || bones.Count < 16)
        {
            Sculptor.Views?.Discard();
            _missingRig++;
            Wrapped(Theme.Warn, Loc.T("Waiting for the character model."));
            if (_missingRig > 120 || ImGui.Button(Loc.T("Emergency reset"))) Sculptor.Emergency();
            return;
        }
        var newRig = _missingRig > 0 || _sessionCharacter != current.ContentId ||
            bones.Count != Sculptor.Live.Count ||
            bones.Any(p => !Sculptor.Live.TryGetValue(p.Key,out var last) || last.Parent != p.Value.Parent);
        _missingRig = 0;
        _sessionCharacter = current.ContentId;
        if (newRig) _surface.Clear();
        _surface.WantMaterials = _bodyStudioOpen && _studioTextures;
        if (_surface.Refresh(current.Address, LastDraw, bones) || newRig)
        {
            _isolated = null;
            ReleaseGroup();
            Sculptor.Views?.Discard();
            EndStroke(true);
            _bench?.Clear();
            _skin.Clear();
            _selection.RemoveWhere(n => !bones.ContainsKey(n));
            if (_selected != null && !_selection.Contains(_selected)) _selected = _selection.FirstOrDefault();
            Sculptor.RefreshRig();
        }
        Sculptor.Live = bones;
        Sculptor.FaceWeights = _surface.Current?.FaceWeights;
        Sculptor.ObserveTailMesh(_surface.Current?.TailWeights);
        Sculptor.ObserveFaceEdit();
        Sculptor.BodyFamilies = _surface.Current?.BodyFamilies ?? [];
        Sculptor.SkinFamilies = _surface.Current?.SkinFamilies ?? [];
        SkinTick(bones);
        ReviewTick();
        ComparisonTick();
        DrawInteractive(bones, s);
    }
    internal void DrawInteractive(Dictionary<string, LiveBone> bones, float s)
    {
        if (Sculptor.Views is { Turning: true } views)
        {
            var io = ImGui.GetIO();
            views.UpdateTurn(_viewport.Hidden || _viewport.TextInput || io.WantTextInput ||
                ImGui.IsAnyItemActive() || ImGui.IsMouseDown(ImGuiMouseButton.Left) ||
                ImGui.IsMouseDown(ImGuiMouseButton.Right) || io.MouseWheel != 0 ||
                ImGui.IsKeyPressed(ImGuiKey.Escape) || ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup) ||
                Sculptor.InGesture || Sculptor.PreviewPending || Sculptor.ShowOriginal || Sculptor.Compare != null);
        }
        if (Sculptor.ClosetPreview is { } linked)
        {
            Wrapped(Theme.Accent,Loc.F("Outfit preview · {0}",linked));
            Wrapped(Theme.Muted,Loc.T("Your layers are paused. Revert in Forma Closet to return. A kept shape is worn when this editor closes."));
            if (ImGui.Button(Loc.T("End linked preview"))) Sculptor.ReleaseCloset();
            if (ImGui.Button(Loc.T("Emergency reset"))) Sculptor.Emergency();
            if (!_viewport.Hidden && !_viewport.TextInput && !ImGui.IsAnyItemActive() && !ImGui.GetIO().WantTextInput &&
                !ImGui.IsPopupOpen("",ImGuiPopupFlags.AnyPopup)) Sculptor.PumpChat();
            return;
        }
        if (_viewport.Hidden || _viewport.TextInput)
        {
            if (_dragging != null || _benchDrag != null || Sculptor.InGesture)
            {
                EndStroke(true);
                _benchMode = 0;
                _benchDrag = null;
                _cancelledPress = true;
            }
            _grabHovered = false;
            _grabMin = null;
            _keyboardActive = _originalHeld = _compareHeld = false;
            Sculptor.ShowOriginal = false;
            Sculptor.Compare = null;
            if (!_viewport.Hidden)
            {
                ImGui.BeginDisabled();
                try { DrawPanels(bones, s); }
                finally { ImGui.EndDisabled(); }
            }
            return;
        }
        _keyboardActive = KeyboardAllowed();
        _originalHeld = _compareHeld = false;
        if (_keyboardActive) Hotkeys(bones);
        if (!Sculptor.Active) return;
        if (_cancelledPress)
        {
            // ImGui retains a slider's active ID until button-up. Do not feed the
            // cancelled gesture back through the same control on subsequent frames.
            ImGui.BeginDisabled();
            try { DrawPanels(bones, s); }
            finally { ImGui.EndDisabled(); }
            _cancelledPress = ImGui.IsMouseDown(ImGuiMouseButton.Left) || ImGui.IsMouseDown(ImGuiMouseButton.Right);
            _grabHovered = false;
            return;
        }
        DrawPanels(bones, s);
        if (!Sculptor.Active) return;
        if (!_hideDots)
        {
            if (_panel == Panel.Variations) EvolveTick();
            PictureTick(bones);
        }
        CameraTick(bones);
        if (!_hideDots) ReferenceWindow(s);
        if (!_hideDots && (Modes.Has(Tools.Points) || Modes.Has(Tools.Surface) || Modes.Has(Tools.Gizmo)))
            DrawHandles(bones, s);
        else if (_dragging != null) EndStroke(false);
        if (!_hideDots) DrawWorkbench(bones, s);
        if (Sculptor.InGesture && _dragging == null && _benchDrag == null && !ImGui.IsAnyItemActive()) Sculptor.EndGesture();
        // Only service this session's local requests while the editor is
        // visible, the rig is current, and no UI interaction is in progress.
        if (Sculptor.ChatEnabled && !ImGui.IsAnyItemActive() && !ImGui.GetIO().WantTextInput &&
            !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup)) Sculptor.PumpChat();
    }
    internal void DrawPanels(Dictionary<string, LiveBone> bones, float s)
    {
        Toolbar(s);
        if (!Sculptor.Active) return;
        var comparison = _compareVersion ?? Sculptor.Comparison;
        Sculptor.ShowOriginal = _originalHeld;
        Sculptor.Compare = !_originalHeld && _compareHeld ? comparison : null;
        _hideDots = _originalHeld || Sculptor.Compare != null;
        if (!_small)
        {
            bool shortWindow = ImGui.GetContentRegionAvail().Y < 475 * s;
            if (!shortWindow)
            {
                DrawModes(s);
                Theme.Divider();
            }
            var footer = ImGui.GetTextLineHeightWithSpacing() * (shortWindow ? 1 : 2) + 12 * s;
            var height = MathF.Max(66 * s, ImGui.GetContentRegionAvail().Y - footer);
            if (shortWindow || height < 350 * s)
            {
                if (shortWindow)
                {
                    ImGui.SetNextItemWidth((ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) * .46f);
                    if (ImGui.BeginCombo("##modes", Modes.Current.Label))
                    {
                        foreach (var m in EditorModeManager.Modes)
                        {
                            if (ImGui.Selectable(m.Label, m.Mode == Modes.Mode)) Switch(m.Mode);
                            Tip(m.Hint);
                        }
                        ImGui.EndCombo();
                    }
                    ImGui.SameLine();
                }
                ImGui.SetNextItemWidth(-1);
                if (ImGui.BeginCombo("##sections", Loc.Name(_panel)))
                {
                    foreach (var panel in Enum.GetValues<Panel>())
                        if (ImGui.Selectable(Loc.Name(panel), panel == _panel)) Go(panel);
                    ImGui.EndCombo();
                }
                height = Math.Max(42 * s, height - ImGui.GetFrameHeightWithSpacing());
            }
            else
            {
                DrawNavigation(s, height);
                ImGui.SameLine(0, 10 * s);
            }
            ImGui.BeginChild("##formaPanel" + _panel, new Vector2(0, height), false);
            try
            {
                ImGui.PushID("panel" + _panel);
                try { PanelContents(bones, s); }
                finally { ImGui.PopID(); }
            }
            finally { ImGui.EndChild(); }
            Footer(bones, s, shortWindow);
        }
    }
    private void Brand(float s)
    {
        var draw = ImGui.GetWindowDrawList();
        var p = ImGui.GetCursorScreenPos();
        var a = Theme.U32(Theme.Accent);
        for (int i = 0; i < 3; i++)
        {
            var start = p + new Vector2(5 - i * 2, 4 + i * 8) * s;
            var w = (28 - i * 9) * s;
            draw.AddQuadFilled(start, start + new Vector2(w, 0), start + new Vector2(w - 3 * s, 5 * s), start + new Vector2(-s * 2, 5 * s), a);
        }
        ImGui.Dummy(new Vector2(35, 30) * s);
        ImGui.SameLine();
        _plugin.Theme.TitleText("F O R M A", Theme.Text);
    }
    private void DrawWelcome(float s)
    {
        Brand(s);
        ImGui.Spacing();
        _plugin.Theme.HeadingText(Loc.T("Your character in the live editor"));
        Wrapped(Theme.Muted, Loc.T("Shape the surface or work with individual bones. Your current Customize+ profile is the read-only starting point."));
        ImGui.Spacing();
        Theme.Divider();
        var live = Sculptor.Local;
        var ready = _plugin.GameCompatible && live != null && Sculptor.Available && !Sculptor.CleanupPending;
        if (!_plugin.GameCompatible) Wrapped(Theme.Bad, Loc.F("Game or client structures changed. This build requires {0}.", LiveEditorEnvironment.GameVersion));
        else if (live == null) Wrapped(Theme.Warn, Loc.T("Waiting for your own character or a verified GPose copy."));
        else if (!Sculptor.Available) Wrapped(Theme.Warn, Loc.T("Customize+ 2.2.1.3 with IPC 6.4 is required."));
        if (live is { InPose:true })
            Wrapped(Theme.Accent, Loc.T("GPose · Editing your copy only. Exiting GPose ends the preview and saves the draft."));
        if (_plugin.OtherSculptors > 0) Wrapped(Theme.Warn, Loc.T("Sculpt+ is loaded. Close its editor and remove any worn shape there before editing."));
        if (_plugin.OtherPoseTools) Wrapped(Theme.Muted, Loc.T("Brio or Ktisis detected. Camera and animation controls start disabled."));
        PairingPanel();
        if (Sculptor.Note.Length > 0) Wrapped(Sculptor.Paused ? Theme.Warn : Theme.Muted, Sculptor.Note);
        if (Sculptor.StorageError.Length > 0) Wrapped(Theme.Bad, Sculptor.StorageError);
        if (Sculptor.CleanupPending)
        {
            Wrapped(Theme.Bad, Loc.T("Cleanup pending. Forma will retry only its own preview ID."));
            if (ImGui.Button(Loc.T("Retry cleanup"))) Sculptor.Emergency();
        }
        ImGui.Spacing();
        if (Theme.Button(Loc.T("Start live editing"), new(ImGui.GetContentRegionAvail().X, 41 * s), Theme.Kind.Primary, FontAwesomeIcon.HandSparkles, ready, "##start"))
        {
            BeginSession(false);
            return;
        }
        if (Sculptor.StorageReady && live?.ContentId == Sculptor.Store.ContentId)
        {
            if (Sculptor.Store.Draft is { } draft)
            {
                if (Theme.Button(Loc.T("Restore draft"), new(ImGui.GetContentRegionAvail().X, 35 * s), Theme.Kind.Secondary, FontAwesomeIcon.History, ready, "##restore"))
                {
                    BeginSession(true);
                    return;
                }
                ImGui.TextColored(Theme.Faint, Loc.F("Local draft · {0:g}", draft.Utc.ToLocalTime()));
            }
            if (Sculptor.Store.Recovered) Wrapped(Theme.Warn, Loc.T("The last good backup was recovered."));
            if (Sculptor.WornShape() is { } worn)
            {
                ImGui.TextColored(Theme.Accent, Loc.F("Wear on login · {0}", worn.Name));
                if (ImGui.SmallButton(Loc.T("Take off"))) Sculptor.TakeShapeOff();
            }
        }
        ImGui.Spacing();
        if (Theme.Button(Loc.T("Start with a guided tour"), new(ImGui.GetContentRegionAvail().X, 32 * s),
            Theme.Kind.Secondary, FontAwesomeIcon.BookOpen, ready, "##tour"))
        {
            BeginSession(false);
            if (Sculptor.Active) Go(Panel.Guide);
            return;
        }
        ImGui.Spacing();
        Icons.Section(Loc.T("Start mode"));
        ModeDefaults();
        LanguageControls();
        ImGui.Spacing();
        Wrapped(Theme.Faint, Loc.T("Closing the editor removes its preview. Wearing a saved shape is a separate choice. Use /forma reset to clear both."));
        if (ImGui.SmallButton(Loc.T("Emergency reset"))) Sculptor.Emergency();
        ImGui.Spacing();
        Credits();
    }
    private void BeginSession(bool recover)
    {
        _assistantOpen = false;
        _assistantTest = null;
        Modes.Start();
        _panel = Panel.Tools;
        _sessionCharacter = 0;
        _missingRig = 0;
        _binding = null;
        _message = "";
        _originalHeld = _compareHeld = false;
        _lastWheelCheckpoint = DateTime.MinValue;
        _surface.Clear();
        Sculptor.Start(recover);
    }

    private void Toolbar(float s)
    {
        var barWidth = ImGui.GetContentRegionAvail().X;
        if (!_small)
        {
            var pos = ImGui.GetCursorScreenPos();
            ImGui.GetWindowDrawList().AddCircleFilled(pos + new Vector2(4, 8) * s, 3.8f * s, Theme.U32(Theme.Accent));
            ImGui.Indent(15 * s);
            ImGui.TextColored(Theme.Accent, "F O R M A    /    " + (Sculptor.Actor is { InPose:true } ? "GPOSE" : "LIVE") + (Sculptor.ChatEnabled ? " + AI" : ""));
            if (Sculptor.Views is { } views)
            {
                ImGui.SameLine();
                var recent = views.Turning || (views.LastRequest >= 0 && Environment.TickCount64 - views.LastRequest < 2400);
                ImGui.TextColored(recent ? Theme.Warn : Theme.Accent, recent ? Loc.T("View requested") :
                    views.AllowBody ? Loc.T("Face + body") : Loc.T("Face only"));
                Tip(Loc.T("Disable character views in Settings at any time."));
            }
            ImGui.Unindent(15 * s);
            ImGui.SameLine();
            int space = (int)(ImGui.GetContentRegionAvail().X / (9 * s));
            ImGui.TextColored(Theme.Muted, Short(Sculptor.Layer.Name, Math.Clamp(space, 2, 32)));
            Tip(Loc.T("Active layer") + " · " + Sculptor.Layer.Name);
        }
        var frozen = Sculptor.Frozen;
        bool ActionButton(string id, FontAwesomeIcon icon, string label, bool enabled = true, bool active = false, Theme.Kind kind = Theme.Kind.Ghost)
        {
            var clicked = Theme.Button("", new(36 * s, ImGui.GetFrameHeight() + 5 * s), active ? Theme.Kind.Primary : kind, icon, enabled, "##bar" + id);
            Tip(label);
            return clicked;
        }
        if (ActionButton("Undo", FontAwesomeIcon.Undo, ActionLabel(EditorAction.Undo), Sculptor.CanUndo)) Sculptor.Undo();
        ImGui.SameLine(0, 4 * s);
        if (ActionButton("Redo", FontAwesomeIcon.Redo, ActionLabel(EditorAction.Redo), Sculptor.CanRedo)) Sculptor.Redo();
        ImGui.SameLine(0, 4 * s);
        var before = Sculptor.HasChanges;
        ActionButton("before", FontAwesomeIcon.Eye, ActionLabel(EditorAction.Original), before, Sculptor.ShowOriginal);
        _originalHeld |= before && ImGui.IsItemActive();
        ImGui.SameLine(0, 4 * s);
        var compare = _compareVersion ?? Sculptor.Comparison;
        Theme.Button("A/B", new(46 * s, 0), Sculptor.Compare != null ? Theme.Kind.Primary : Theme.Kind.Ghost, FontAwesomeIcon.None, compare != null, "##barAB");
        Tip(compare == null ? Loc.T("Choose an A/B shape in the gallery.") : ActionLabel(EditorAction.Compare) + " · " + compare.Name);
        _compareHeld |= compare != null && ImGui.IsItemActive();
        ImGui.SameLine(0, 4 * s);
        if (ActionButton("freeze", FontAwesomeIcon.Snowflake, ActionLabel(EditorAction.Freeze), _plugin.AnimationAllowed, frozen && _plugin.AnimationAllowed))
            Sculptor.Frozen = !frozen;
        ImGui.SameLine(0, 4 * s);
        if (ActionButton("sym", FontAwesomeIcon.ExchangeAlt, ActionLabel(EditorAction.Symmetry), true, Sculptor.Symmetry))
        {
            Sculptor.Symmetry = !Sculptor.Symmetry;
            _plugin.SaveConfig();
        }
        ImGui.SameLine(0, 4 * s);
        if (ActionButton("save", FontAwesomeIcon.Save, ActionLabel(EditorAction.Save), true, _panel == Panel.Presets))
            OpenSave();
        ImGui.SameLine(0, 4 * s);
        if (ActionButton("settings", FontAwesomeIcon.Cog, Loc.T("Settings"), true, _panel == Panel.Settings)) Go(Panel.Settings);
        ImGui.SameLine(0, 4 * s);
        if (ActionButton("reset", FontAwesomeIcon.Stop, ActionLabel(EditorAction.Emergency), true, false, Theme.Kind.Danger))
            Sculptor.Emergency();
        if (barWidth >= 414 * s && Sculptor.Active)
        {
            ImGui.SameLine(0, 4 * s);
            if (Theme.Button(Loc.T("AI"), new(42 * s, ImGui.GetFrameHeight() + 5 * s),
                _assistantOpen || Sculptor.ChatEnabled ? Theme.Kind.Primary : Theme.Kind.Secondary, id: "##assistantShortcut"))
            {
                if (_assistantOpen) Go(Panel.Tools);
                else OpenAssistantSetup();
            }
            Tip(Loc.T("AI Assistant setup"));
        }
    }
    private void DrawModes(float s)
    {
        var available = ImGui.GetContentRegionAvail().X;
        var compact = available < 540 * s;
        var cols = compact ? 3 : 6;
        var width = (available - (cols - 1) * 4 * s) / cols;
        for (var i = 0; i < EditorModeManager.Modes.Length; i++)
        {
            var mode = EditorModeManager.Modes[i];
            if (i % cols != 0) ImGui.SameLine(0, 4 * s);
            if (Theme.Button(mode.Label, new(width, ImGui.GetFrameHeight() + 3 * s), Modes.Mode == mode.Mode ? Theme.Kind.Primary : Theme.Kind.Secondary,
                id: "##mode" + i)) Switch(mode.Mode);
            Tip(mode.Hint + "  [" + Config.Bindings[(EditorAction)i] + "]");
        }
    }
    private void Go(Panel panel)
    {
        _assistantOpen = false;
        if (_small) ToggleSmall();
        if (_panel == Panel.Variations && panel != Panel.Variations)
        {
            _evolvePlay = false;
            Sculptor.EvolveEnd(true);
            Sculptor.EndBlend();
        }
        _binding = null;
        _panel = panel;
    }
    private void DrawNavigation(float s, float height)
    {
        var compact = Config.CompactNavigation || ImGui.GetContentRegionAvail().X < 485 * s;
        var rows = Enum.GetValues<Panel>();
        var needed = rows.Length * (34 * s + ImGui.GetStyle().ItemSpacing.Y);
        var w = (compact ? 40 : 116) * s + (height < needed ? ImGui.GetStyle().ScrollbarSize : 0);
        ImGui.BeginChild("##nav", new Vector2(w, height), false);
        var icons = new[]{FontAwesomeIcon.HandSparkles,FontAwesomeIcon.LayerGroup,FontAwesomeIcon.Images,FontAwesomeIcon.Dice,
            FontAwesomeIcon.History,FontAwesomeIcon.Image,FontAwesomeIcon.Cube,FontAwesomeIcon.Camera,
            FontAwesomeIcon.Magic,FontAwesomeIcon.BookOpen,FontAwesomeIcon.Cog};
        foreach (var panel in rows)
        {
            var label = Loc.Name(panel);
            var width = ImGui.GetContentRegionAvail().X;
            var icon = !compact && ImGui.CalcTextSize(label).X > width - 34 * s ? FontAwesomeIcon.None : icons[(int)panel];
            if (Theme.Button(compact ? "" : label, new(width, 34 * s), _panel == panel ? Theme.Kind.Primary : Theme.Kind.Ghost, icon, true, "##nav" + panel))
                Go(panel);
            Tip(label + "  ·  " + PanelHint(panel));
        }
        if (!compact && ImGui.GetContentRegionAvail().Y > 90 * s)
        {
            ImGui.Spacing();
            ImGui.TextColored(Theme.Faint, Loc.F("{0} layers", Sculptor.Document.Layers.Count));
            ImGui.TextColored(Theme.Faint, Loc.F("{0} masks", Sculptor.Locked.Count));
        }
        ImGui.EndChild();
    }
    private void PanelContents(Dictionary<string, LiveBone> bones, float s)
    {
        _plugin.Theme.HeadingText(_panel == Panel.Settings && _assistantOpen ? Loc.T("AI Assistant setup") :
            _panel == Panel.Tools ? Modes.Current.Label : Loc.Name(_panel));
        if (_panel != Panel.Guide && !_assistantOpen)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("?##contextHelp")) ImGui.OpenPopup("##help");
            Tip(PanelHint(_panel));
            if (ImGui.BeginPopup("##help"))
            {
                ImGui.PushTextWrapPos(340 * s);
                ImGui.TextWrapped(PanelHint(_panel));
                ImGui.PopTextWrapPos();
                if (ImGui.Button(Loc.T("Open guide"))) { Go(Panel.Guide); ImGui.CloseCurrentPopup(); }
                ImGui.EndPopup();
            }
        }
        if (_panel == Panel.Tools && Config.ShowHints) Wrapped(Theme.Muted, Modes.Current.Hint);
        if (_hideDots) Wrapped(Theme.Accent, Sculptor.ShowOriginal ? Loc.T("Original") : Sculptor.Compare!.Name);
        if (!Sculptor.Layer.Editable && _panel == Panel.Tools)
        {
            Wrapped(Theme.Warn, Loc.T("The selected layer is hidden, locked or at zero strength."));
            if (ImGui.SmallButton(Loc.T("Layers"))) Go(Panel.Layers);
        }
        ImGui.Spacing();
        switch (_panel)
        {
            case Panel.Tools: ToolsPanel(bones, s); break;
            case Panel.Layers: LayersPanel(); break;
            case Panel.Presets: Gallery(s); break;
            case Panel.Variations:
                ImGui.BeginDisabled(!Sculptor.Editable);
                DrawRandomizer(s);
                Icons.Section(Loc.T("Left and right"));
                DrawSides();
                ImGui.EndDisabled();
                Icons.Section(Loc.T("Blend"));
                DrawBlend(s);
                break;
            case Panel.History: HistoryPanel(); break;
            case Panel.Reference: ReferenceHome(s); break;
            case Panel.Studio: StudioPanel(s); break;
            case Panel.Designer: DesignerPanel(s); break;
            case Panel.Guide: GuidePanel(s); break;
            case Panel.Camera: CameraPanel(bones, s); break;
            case Panel.Settings: SettingsPanel(bones, s); break;
        }
    }
    private void Footer(Dictionary<string, LiveBone> bones, float s, bool shortWindow)
    {
        Theme.Divider();
        var info = Sculptor.StorageError.Length > 0 ? Sculptor.StorageError : _message.Length > 0 ? _message : Sculptor.Note;
        var picker = _surface.Current?.Picker;
        var status = _surface.Loading ? Loc.T("Loading model…") : !Sculptor.ByRestPose || picker == null || picker.MeshCount == 0 || _surface.Fallback ?
            Loc.T("Anatomical fallback") : Loc.F("{0:N0} triangles", picker.Triangles);
        var stats = Loc.F("{0} bones", bones.Count) + "   ·   " + status +
            (Config.TestLine ? $"   ·   UI {_drawMs:F1} ms   ·   IPC {Sculptor.SendMs:F1} ms" : Sculptor.SavedAt > 0 ? "   ·   " + Loc.T("Draft saved") : "");
        if (info.Length > 0)
        {
            ImGui.TextColored(Sculptor.StorageError.Length > 0 ? Theme.Bad : Theme.Muted, Short(info, 60));
            Tip(shortWindow ? info + "\n" + stats : info);
            if (shortWindow) return;
        }
        ImGui.TextColored(Theme.Faint, stats);
    }
    private static string Short(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
    private static void Credits()
    {
        Wrapped(Theme.Faint, Loc.F("Forma {0} · Based on Sculpt+ by Coasted-create and contributors. Bone names from Customize+. Apache 2.0.", BuildVersion));
    }
}
