using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Forma;

public sealed partial class SculptWindow
{
    private EditorAction? _binding;
    private KeyChord _pendingChord;
    private string _bindingNote = "";
    private bool KeyboardAllowed()
    {
        if (!IsOpen || !Sculptor.Active || _binding.HasValue || _viewport.Hidden) return false;
        var io = ImGui.GetIO();
        if (io.WantTextInput || io.KeySuper || _viewport.TextInput || ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup)) return false;
        return ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) || _grabHovered || _dragging != null || _benchMode != 0;
    }
    private string ActionLabel(EditorAction action) => ActionTitle(action) + "  ·  " + Config.Bindings[action];
    private static string ActionTitle(EditorAction action) => action switch
    {
        EditorAction.Original => Loc.T("Hold for original"),
        EditorAction.Compare => Loc.T("Hold to compare"),
        EditorAction.HidePoint => Loc.T("Hide point"),
        EditorAction.Emergency => Loc.T("Emergency reset"),
        EditorAction.Fine => Loc.T("Fine adjustment"),
        EditorAction.Depth => Loc.T("Depth"),
        EditorAction.AddSelection => Loc.T("Add to selection"),
        EditorAction.CycleHit => Loc.T("Cycle overlapping areas"),
        EditorAction.Compact => Loc.T("Compact window"),
        EditorAction.Left => Loc.T("Nudge left"),
        EditorAction.Right => Loc.T("Nudge right"),
        EditorAction.Up => Loc.T("Nudge up"),
        EditorAction.Down => Loc.T("Nudge down"),
        _ => Loc.Name(action)
    };

    private bool Held(EditorAction action)
    {
        if (KeyChord.Pointer(action) && (_binding.HasValue || !Sculptor.Active || ImGui.GetIO().WantTextInput)) return false;
        if (!KeyChord.Pointer(action) && !_keyboardActive) return false;
        var key = Config.Bindings[action];
        var io = ImGui.GetIO();
        return key.Matches(io.KeyCtrl, io.KeyShift, io.KeyAlt, key.Key != ImGuiKey.None && ImGui.IsKeyDown(key.Key), KeyChord.Pointer(action));
    }
    private void Suppress(ImGuiKey key)
    {
        if (key == ImGuiKey.None) return;
        var vk = Dalamud.Interface.Utility.ImGuiHelpers.ImGuiKeyToVirtualKey(key);
        if (_plugin.Keys.IsVirtualKeyValid(vk)) _plugin.Keys[vk] = false;
    }

    private void Hotkeys(Dictionary<string, LiveBone> bones)
    {
        var io = ImGui.GetIO();
        var pressed = Enum.GetValues<EditorAction>();
        foreach (var action in pressed)
        {
            if (KeyChord.Pointer(action)) continue;
            var key = Config.Bindings[action];
            if (KeyChord.Held(action))
            {
                if (!Held(action)) continue;
                if (action == EditorAction.Original && key.Key == ImGuiKey.None && KeyChord.Keys.Any(k => ImGui.IsKeyDown(k))) continue;
                if (action == EditorAction.Original) _originalHeld = true;
                if (action == EditorAction.Compare) _compareHeld = true;
                Suppress(key.Key);
                continue;
            }
            if (key.Key == ImGuiKey.None || !key.Matches(io.KeyCtrl, io.KeyShift, io.KeyAlt, ImGui.IsKeyDown(key.Key))) continue;
            var nudge = action >= EditorAction.Left && action <= EditorAction.Down;
            Suppress(key.Key);
            if (!ImGui.IsKeyPressed(key.Key, nudge)) continue;
            switch (action)
            {
                case <= EditorAction.Custom: Switch((EditorMode)action); break;
                case EditorAction.Undo: EndStroke(false); Sculptor.Undo(); break;
                case EditorAction.Redo: EndStroke(false); Sculptor.Redo(); break;
                case EditorAction.Cancel:
                    if (Sculptor.InGesture)
                    {
                        EndStroke(true);
                        _cancelledPress = ImGui.IsMouseDown(ImGuiMouseButton.Left) || ImGui.IsMouseDown(ImGuiMouseButton.Right);
                        _benchMode = 0;
                        _benchDrag = null;
                    }
                    else if (Sculptor.Evolving) Sculptor.EvolveEnd(false);
                    else if (Sculptor.Blending) Sculptor.Undo();
                    else { _selection.Clear(); _selected = null; _zone = null; }
                    break;
                case EditorAction.Freeze:
                    if (_plugin.AnimationAllowed) Sculptor.Frozen = !Sculptor.Frozen;
                    break;
                case EditorAction.HidePoint:
                    if (_selected != null && Modes.Has(Tools.Points)) SetDotHidden(_selected, true);
                    break;
                case EditorAction.Save: OpenSave(); break;
                case EditorAction.Symmetry: Sculptor.Symmetry = !Sculptor.Symmetry; _plugin.SaveConfig(); break;
                case EditorAction.Compact: ToggleSmall(); break;
                case EditorAction.Emergency: Sculptor.Emergency(); return;
                default:
                    if (nudge && _selected != null && bones.TryGetValue(_selected, out var bone))
                        NudgeSelection(bone, action switch
                        {
                            EditorAction.Up => -Vector2.UnitY,
                            EditorAction.Down => Vector2.UnitY,
                            EditorAction.Left => -Vector2.UnitX,
                            _ => Vector2.UnitX
                        });
                    break;
            }
        }
    }

    private void BindingsPanel(float s)
    {
        Wrapped(Theme.Muted, Loc.T("Shortcuts work only in the active editor. Click a binding, press the new combination, then apply."));
        if (_binding is { } binding)
        {
            ImGui.TextColored(Theme.Accent, ActionTitle(binding) + "   " + _pendingChord);
            var io = ImGui.GetIO();
            if (!io.WantTextInput && !_viewport.TextInput && ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
            {
                foreach (var k in KeyChord.Keys)
                    if (ImGui.IsKeyPressed(k, false))
                    {
                        _pendingChord = new KeyChord(k, io.KeyCtrl, io.KeyShift, io.KeyAlt);
                        Suppress(k);
                    }
                if (KeyChord.Held(binding) && (io.KeyAlt || io.KeyShift || io.KeyCtrl) && !KeyChord.Keys.Any(k => ImGui.IsKeyDown(k)))
                    if (ImGui.IsKeyPressed(ImGuiKey.LeftAlt, false) || ImGui.IsKeyPressed(ImGuiKey.LeftCtrl, false) ||
                        ImGui.IsKeyPressed(ImGuiKey.LeftShift, false) || ImGui.IsKeyPressed(ImGuiKey.RightAlt, false) ||
                        ImGui.IsKeyPressed(ImGuiKey.RightCtrl, false) || ImGui.IsKeyPressed(ImGuiKey.RightShift, false))
                        _pendingChord = new KeyChord(ImGuiKey.None, io.KeyCtrl, io.KeyShift, io.KeyAlt);
            }
            if (ImGui.Button(Loc.T("Apply") + "##binding"))
            {
                if (_pendingChord != default && !KeyChord.Pointer(binding) && Config.Bindings.Any(b => b.Key != binding && !KeyChord.Pointer(b.Key) && b.Value == _pendingChord))
                    _bindingNote = Loc.T("This shortcut is already in use.");
                else { Config.Bindings[binding] = _pendingChord; _plugin.SaveConfig(); _binding = null; _bindingNote = ""; }
            }
            ImGui.SameLine();
            if (ImGui.Button(Loc.T("Clear") + "##binding")) _pendingChord = default;
            ImGui.SameLine();
            if (ImGui.Button(Loc.T("Cancel") + "##binding")) { _binding = null; _bindingNote = ""; }
            if (_bindingNote != "") Wrapped(Theme.Warn, _bindingNote);
        }
        foreach (var action in Enum.GetValues<EditorAction>())
        {
            var chord = Config.Bindings[action];
            if (ImGui.Button(chord + "##key" + action, new Vector2(158 * s, 0)))
            {
                _binding = action;
                _bindingNote = "";
                _pendingChord = chord;
                ImGui.SetScrollY(0);
            }
            ImGui.SameLine();
            ImGui.TextWrapped(ActionTitle(action));
        }
        if (ImGui.SmallButton(Loc.T("Restore default shortcuts"))) { Config.Bindings = KeyChord.Defaults(); _binding = null; _plugin.SaveConfig(); }
    }
}
