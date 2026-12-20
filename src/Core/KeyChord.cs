using Dalamud.Bindings.ImGui;
using Newtonsoft.Json;

namespace Forma;

public enum EditorAction
{
    Direct, Points, Precision, Sculpt, Sliders, Custom, Undo, Redo, Cancel, Original, Compare, Freeze, HidePoint,
    Left, Right, Up, Down, Save, Symmetry, Compact, Emergency, Fine, Depth, AddSelection, CycleHit
}

/// <summary>Exact keyboard chords. Modifier-only gestures are reserved for held actions.</summary>
public readonly record struct KeyChord(ImGuiKey Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    [JsonIgnore] public bool IsValid => Key == ImGuiKey.None || Keys.Contains(Key);
    public static readonly ImGuiKey[] Keys = Enum.GetValues<ImGuiKey>().Where(k =>
        k is >= ImGuiKey.Key0 and <= ImGuiKey.Key9 or >= ImGuiKey.A and <= ImGuiKey.Z or >= ImGuiKey.F1 and <= ImGuiKey.F12
        or >= ImGuiKey.Keypad0 and <= ImGuiKey.Keypad9 or ImGuiKey.LeftArrow or ImGuiKey.RightArrow or ImGuiKey.UpArrow
        or ImGuiKey.DownArrow or ImGuiKey.Escape or ImGuiKey.Home or ImGuiKey.End or ImGuiKey.Insert or ImGuiKey.Delete
        or ImGuiKey.PageUp or ImGuiKey.PageDown or ImGuiKey.Space or ImGuiKey.Backspace or ImGuiKey.Tab).Distinct().ToArray();
    public static Dictionary<EditorAction, KeyChord> Defaults() => new()
    {
        [EditorAction.Direct] = new(ImGuiKey.Key1),
        [EditorAction.Points] = new(ImGuiKey.Key2),
        [EditorAction.Precision] = new(ImGuiKey.Key3),
        [EditorAction.Sculpt] = new(ImGuiKey.Key4),
        [EditorAction.Sliders] = new(ImGuiKey.Key5),
        [EditorAction.Custom] = new(ImGuiKey.Key6),
        [EditorAction.Undo] = new(ImGuiKey.Z, Ctrl: true),
        [EditorAction.Redo] = new(ImGuiKey.Y, Ctrl: true),
        [EditorAction.Cancel] = new(ImGuiKey.Escape),
        [EditorAction.Original] = new(ImGuiKey.None, Alt: true),
        [EditorAction.Compare] = new(ImGuiKey.B, Alt: true),
        [EditorAction.Freeze] = new(ImGuiKey.F, Alt: true),
        [EditorAction.HidePoint] = new(ImGuiKey.H, Alt: true),
        [EditorAction.Left] = new(ImGuiKey.LeftArrow, Alt: true),
        [EditorAction.Right] = new(ImGuiKey.RightArrow, Alt: true),
        [EditorAction.Up] = new(ImGuiKey.UpArrow, Alt: true),
        [EditorAction.Down] = new(ImGuiKey.DownArrow, Alt: true),
        [EditorAction.Save] = new(ImGuiKey.S, Ctrl: true),
        [EditorAction.Symmetry] = new(ImGuiKey.M, Ctrl: true),
        [EditorAction.Compact] = new(ImGuiKey.Tab, Ctrl: true),
        [EditorAction.Emergency] = new(ImGuiKey.End, Ctrl: true, Shift: true),
        [EditorAction.Fine] = new(ImGuiKey.None, Ctrl: true),
        [EditorAction.Depth] = new(ImGuiKey.None, Shift: true),
        [EditorAction.AddSelection] = new(ImGuiKey.None, Ctrl: true),
        [EditorAction.CycleHit] = new(ImGuiKey.None, Ctrl: true)
    };
    public static bool Pointer(EditorAction action) => action is EditorAction.Fine or EditorAction.Depth or EditorAction.AddSelection or EditorAction.CycleHit;
    public static bool Held(EditorAction action) => Pointer(action) || action is EditorAction.Original or EditorAction.Compare;
    public bool Matches(bool ctrl, bool shift, bool alt, bool keyDown, bool allowExtra = false)
        => this != default && (allowExtra ? (!Ctrl || ctrl) && (!Shift || shift) && (!Alt || alt) : (Ctrl, Shift, Alt) == (ctrl, shift, alt)) &&
            (Key == ImGuiKey.None || keyDown);
    public override string ToString()
    {
        if (this == default) return "—";
        var parts = new List<string>();
        if (Ctrl) parts.Add(Loc.T("Ctrl"));
        if (Shift) parts.Add(Loc.T("Shift"));
        if (Alt) parts.Add("Alt");
        if (Key != ImGuiKey.None) parts.Add(Key is >= ImGuiKey.Key0 and <= ImGuiKey.Key9 ? Key.ToString()[3..] : Key.ToString());
        return string.Join("+", parts);
    }
}
