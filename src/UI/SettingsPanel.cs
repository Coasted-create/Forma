using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Forma;

public sealed partial class SculptWindow
{
    private void ModeDefaults()
    {
        Check(Loc.T("Remember last mode"), Config.RememberMode, v => Config.RememberMode = v);
        ImGui.BeginDisabled(Config.RememberMode);
        ImGui.SetNextItemWidth(160 * Theme.S);
        if (ImGui.BeginCombo(Loc.T("Default mode"), Loc.Name(Config.DefaultMode)))
        {
            foreach (var mode in EditorModeManager.Modes)
                if (ImGui.Selectable(mode.Label, Config.DefaultMode == mode.Mode))
                {
                    Config.DefaultMode = mode.Mode;
                    _plugin.SaveConfig();
                }
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();
    }
    private void LanguageControls()
    {
        var choices = Loc.Languages.Prepend((Code: "auto", Name: Loc.T("Like Dalamud"))).ToArray();
        ImGui.SetNextItemWidth(160 * Theme.S);
        if (ImGui.BeginCombo(Loc.T("Language") + "##language", choices.First(c => c.Code == Config.Language).Name))
        {
            foreach (var (code, name) in choices)
                if (ImGui.Selectable(name, Config.Language == code))
                {
                    Config.Language = code;
                    _plugin.ApplyLanguage();
                    _plugin.SaveConfig();
                }
            ImGui.EndCombo();
        }
    }
    private void SettingsPanel(Dictionary<string, LiveBone> bones, float s)
    {
        if (AssistantSetup(s)) return;
        ChatSettings(s);
        StyleAndProtection();
        if (ImGui.CollapsingHeader(Loc.T("Shortcuts"), _binding != null ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None))
            BindingsPanel(s);
        else _binding = null;
        if (ImGui.CollapsingHeader(Loc.T("Appearance"), ImGuiTreeNodeFlags.DefaultOpen))
        {
            LanguageControls();
            var accent = Config.Accent;
            if (ImGui.ColorEdit3(Loc.T("Accent color"), ref accent, ImGuiColorEditFlags.NoInputs))
                Config.Accent = Vector3.Clamp(accent, Vector3.Zero, Vector3.One);
            if (ImGui.IsItemDeactivatedAfterEdit()) _plugin.SaveConfig();
            ImGui.SameLine();
            if (ImGui.SmallButton(Loc.T("Default") + "##color")) { Config.Accent = new(.36f, .84f, .78f); _plugin.SaveConfig(); }
            Number(Loc.T("Highlight opacity"), Config.HighlightOpacity * 100, 0, 100, "%.0f %%", v => Config.HighlightOpacity = v / 100);
            Check(Loc.T("Compact navigation"), Config.CompactNavigation, v => Config.CompactNavigation = v);
            Check(Loc.T("Show hints"), Config.ShowHints, v => Config.ShowHints = v);
            Check(Loc.T("Camera controls in tools"), Config.AlwaysShowCamera, v => Config.AlwaysShowCamera = v);
            Check(Loc.T("Local preset pictures"), Config.CapturePictures, v => Config.CapturePictures = v);
            ModeDefaults();
        }
        if (ImGui.CollapsingHeader(Loc.T("Editing"), ImGuiTreeNodeFlags.DefaultOpen))
        {
            CommonSettings();
            SymmetryPanel();
            var brush = Modes.Has(Tools.Brush);
            if (brush || Modes.Has(Tools.Smart) && Prefs.Smart)
            {
                if (!brush || Prefs.Reach == BrushReach.Connected)
                {
                    Check(Loc.T("Follow muscle groups"), Prefs.MuscleGroups, v => Prefs.MuscleGroups = v);
                    Tip(Loc.T("Blend into nearby muscles on the same side. Masks and group filters still apply."));
                    if (brush && Prefs.MuscleGroups)
                        Number(Loc.T("Neighbors"), Prefs.Spread * 100, 0, 100, "%.0f %%", v => Prefs.Spread = v / 100);
                }
                if (Config.Natural)
                {
                    Check(Loc.T("Protect joints"), Prefs.ProtectJoints, v => Prefs.ProtectJoints = v);
                    Tip(Loc.T("Limit pulls by joint spacing. Symmetric pulls stop together."));
                }
            }
            Check(Loc.T("Dots sit on the skin they move"), Config.SkinDots, v => Config.SkinDots = v);
            Check(Loc.T("Hide face dots on the far side"), Config.HideFarSide, v => Config.HideFarSide = v);
            Number(Loc.T("Dot size"), Config.DotSize, .5f, 2.5f, "%.1f ×", v => Config.DotSize = v);
            Check(Loc.T("Allow wardrobe IPC to wear saved shapes"), Config.AllowWardrobe, v => Config.AllowWardrobe = v);
            if(Config.AllowWardrobe)Check(Loc.T("Allow temporary outfit fit adjustments"),Config.AllowOutfitFit,v=>Config.AllowOutfitFit=v);
        }
        if (ImGui.CollapsingHeader(Loc.T("Compatibility and performance"), ImGuiTreeNodeFlags.DefaultOpen))
        {
            Check(Loc.T("Show timings in the footer"), Config.TestLine, v => Config.TestLine = v);
            var health = Sculptor.Health;
            var mod = health.Additional;
            static string Tags(string[] list) => list.Length > 0 ? string.Join(", ", list) : Loc.T("Unknown");
            Wrapped(Theme.Text, Loc.F("Body model tags · {0}", Tags(Sculptor.BodyFamilies)));
            Wrapped(Theme.Muted, Loc.F("Skin material tags · {0}", Tags(Sculptor.SkinFamilies)));
            if (Config.ShowHints) Wrapped(Theme.Faint, Loc.T("Names on the loaded meshes are clues. Shared skin materials alone cannot identify a body."));
            void Detail(string title, string[] items)
            {
                if (items.Length == 0) return;
                Wrapped(Theme.Warn, title + " · " + items.Length);
                Tip(string.Join(", ", items.Take(16)) + (items.Length > 16 ? " …" : ""));
            }
            Detail(Loc.T("Missing parents"), health.Orphans);
            Detail(Loc.T("Skeleton loops"), health.Cycles);
            Detail(Loc.T("Invalid transforms"), health.Invalid);
            Detail(Loc.T("Unpaired mirror bones"), health.MissingMirrors);
            ImGui.TextColored(Theme.Muted, Loc.F("{0} bones · {1} additional", bones.Count, mod));
            ImGui.TextColored(Theme.Muted, Loc.F("{0} available sliders", Sculptor.Sliders.Count(x => bones.Keys.Any(x.Has))));
            ImGui.TextColored(Sculptor.ByRestPose ? Theme.Good : Theme.Warn, Sculptor.ByRestPose ? Loc.T("Rest pose matched") : Loc.T("Rest pose mismatch. Using anatomical points."));
            if (_surface.Current is { } result)
            {
                var picker = result.Picker;
                if (result.Unfitted > 0) Wrapped(Theme.Warn, Loc.F("{0} meshes without a race fit", result.Unfitted));
                Wrapped(Theme.Muted, Loc.F("{0} models · {1} unavailable · {2} skipped meshes", result.Models, result.Failed, picker.Skipped));
                Wrapped(Theme.Muted, Loc.F("{0:N0} vertices · {1:N0} triangles · {2} unmatched bindings", picker.Vertices, picker.Triangles, picker.Unmatched));
                ImGui.TextColored(Theme.Faint, Loc.F("Load {0:F1} ms · Pick {1:F2} ms", result.LoadMs, _surface.QueryMs));
            }
            if (_surface.Problem.Length > 0) Wrapped(Theme.Warn, _surface.Problem);
            Wrapped(Theme.Faint, Loc.F("UI {0:F2} ms · IPC {1:F2} ms · {2} previews", _drawMs, Sculptor.SendMs, Sculptor.SentCount));
            if (ImGui.SmallButton(Loc.T("Reload model")))
            {
                _surface.Clear();
                _bench?.Clear();
                Sculptor.RefreshRig();
            }
            if (_plugin.OtherSculptors != 0) Wrapped(Theme.Warn, Loc.F("Loaded Sculpt+ instances: {0}", _plugin.OtherSculptors));
            if (Config.TestLine && _plugin.GameCompatible && Sculptor.Address != 0)
            {
                Wrapped(Theme.Faint, Loc.F("Playback speed {0:F2} · {1}", AnimationSpeed.Read(Sculptor.Address), AnimationSpeed.ReadSlots(Sculptor.Address)));
                if (_plugin.Camera.On) Wrapped(Theme.Faint, _plugin.Camera.State);
            }
        }
        if (ImGui.CollapsingHeader(Loc.T("Customize+ templates · read-only"))) TemplatesPanel();
        ImGui.Spacing();
        Credits();
    }
    private List<(Guid Id, string Name, int Bones, bool On)>? _templates;
    private long _nextTemplates;
    private void TemplatesPanel()
    {
        if (LastDraw >= _nextTemplates)
        {
            _templates = Sculptor.Templates();
            _nextTemplates = LastDraw + 2000;
        }
        Wrapped(Theme.Muted, Loc.T("Forma never switches saved templates on or off."));
        if (_templates == null || _templates.Count == 0) Wrapped(Theme.Faint, Loc.T("No templates available."));
        else foreach (var (_, name, count, on) in _templates)
            Wrapped(on ? Theme.Good : Theme.Faint, Loc.F("{0} · {1} bones", name, count));
    }
    private void StudioPanel(float s)
    {
        Wrapped(Theme.Muted, PanelHint(Panel.Studio));
        DrawBodyStudioButton();
        var faceButton = _benchOpen ? Loc.T("Close face studio") : Loc.T("Open face studio");
        if (ImGui.GetItemRectSize().X + ImGui.CalcTextSize(faceButton).X + 42 * s < ImGui.GetContentRegionAvail().X) ImGui.SameLine();
        if (ImGui.Button(faceButton))
        {
            if (_benchOpen) CloseWorkbench(); else _benchOpen = true;
        }
        if (_bench is { Problem.Length: > 0 }) Wrapped(Theme.Warn, _bench.Problem);
        if (_bench is { Ready: true } && Config.TestLine) Wrapped(Theme.Faint, _bench.Info);
        Theme.Divider();
        ReviewPanel();
    }

    private void CameraPanel(Dictionary<string, LiveBone> bones, float s)
    {
        if (_plugin.OtherPoseTools && !_plugin.AllowVisualsOnce)
        {
            Wrapped(Theme.Warn, Loc.T("Brio or Ktisis detected. Only enable camera and freeze here if those tools are idle."));
            if (ImGui.Button(Loc.T("Use Forma controls this session"))) _plugin.AllowVisualsOnce = true;
        }
        DrawCammy();
        ImGui.BeginDisabled(!_plugin.VisualToolsAllowed);
        if (_plugin.VisualToolsAllowed)
        {
            if (_plugin.CameraAllowed) DrawCameraControls(bones, s);
            Icons.Section(Loc.T("Animation"));
            ImGui.BeginDisabled(!_plugin.AnimationAllowed);
            Check(Loc.T("Freeze"), Sculptor.Frozen, v => Sculptor.Frozen = v);
            if (!Sculptor.Frozen) Number(Loc.T("Movement"), Sculptor.Speed * 100, 5, 100, "%.0f %%", v => Sculptor.Speed = v / 100);
            ImGui.EndDisabled();
            if (_plugin.Speed.Limited) Wrapped(Theme.Warn, Loc.T("Freeze is limited on this client."));
            if (ImGui.CollapsingHeader(Loc.T("Check with an expression"))) DrawExpressions();
        }
        ImGui.EndDisabled();
    }
}
