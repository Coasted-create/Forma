using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Forma;

internal sealed record DesignBrief(string Name, string Style, string Avoid, int Intensity)
{
    internal static DesignBrief Create(string name, string style, string avoid, int intensity)
    {
        var label = Configuration.CleanStyle(name).Replace("#", "").Trim();
        return new(label[..Math.Min(40, label.Length)], Configuration.CleanStyle(style),
            Configuration.CleanStyle(avoid), Math.Clamp(intensity, 5, 100));
    }
}

// Holds only already authorized, delivered captures. The first matching view stays pinned as A.
// A different angle, feature or scope starts a new pair rather than comparing unlike crops.
internal sealed class DesignerPair
{
    internal sealed record Shot(string View, byte[] Jpeg);
    internal Shot? Before { get; private set; }
    internal Shot? After { get; private set; }
    internal void Add(string view, byte[] jpeg)
    {
        var shot = new Shot(view, jpeg);
        if (Before?.View == view) After = shot;
        else { Before = shot; After = null; }
    }
}

public sealed partial class SculptWindow
{
    private string _briefName = "";
    private readonly ReferencePhoto _designA = new(), _designB = new();
    private DesignerPair? _following;
    private DesignerPair.Shot? _pinnedA, _pinnedB;
    private bool _designBody;
    private CancellationTokenSource? _comparisonLife;

    private void ClearComparison()
    {
        _comparisonLife?.Cancel();
        _comparisonLife?.Dispose();
        _comparisonLife = null;
        _designA.Clear();
        _designB.Clear();
        _pinnedA = _pinnedB = null;
        if (Sculptor.Views?.Pair == _following && Sculptor.Views is { } views) views.Pair = null;
        _following = null;
    }

    private void ComparisonTick()
    {
        if (_following == null) return;
        if (Sculptor.Views?.Pair != _following) { ClearComparison(); return; }
        void Show(DesignerPair.Shot? value, ref DesignerPair.Shot? last, ReferencePhoto photo)
        {
            if (ReferenceEquals(value, last)) return;
            photo.Clear();
            if (value != null)
            {
                _comparisonLife ??= new();
                photo.Load = _plugin.Textures.CreateFromImageAsync(value.Jpeg, "Forma.Design", _comparisonLife.Token);
            }
            last = value;
        }
        try
        {
            Show(_following.Before, ref _pinnedA, _designA);
            Show(_following.After, ref _pinnedB, _designB);
        }
        catch { ClearComparison(); _message = Loc.T("Image unavailable. Check the file or framing."); }
    }

    private void CompareDesigns(float s)
    {
        if (!ImGui.CollapsingHeader(Loc.T("Side by side"), ImGuiTreeNodeFlags.DefaultOpen)) return;
        Wrapped(Theme.Faint, Loc.T("Capture A before editing and B after. These local snapshots clear when you close the editor."));
        if (Sculptor.Views is { } views)
        {
            bool follow = _following != null;
            if (ImGui.Checkbox(Loc.T("Compare requested assistant views"), ref follow))
            {
                ClearComparison();
                if (follow) _following = views.Pair = new();
            }
            Tip(Loc.T("Keeps the first and latest matching views in memory. Changing the angle or feature starts a new pair."));
        }
        if (_following == null)
        {
            bool body = _designBody;
            if (ImGui.Checkbox(Loc.T("Body") + "##compare", ref body))
            {
                ClearComparison();
                _designBody = body;
            }
        }
        else if (_pinnedA != null) ImGui.TextColored(Theme.Accent, _pinnedA.View);
        var width = Math.Max(1f, (ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) * .5f);
        void Draw(ReferencePhoto photo, string title)
        {
            ImGui.BeginGroup();
            if (_following == null && Theme.Button(title, new(width, ImGui.GetFrameHeight()), enabled:
                !Sculptor.PreviewPending && !Sculptor.ShowOriginal && Sculptor.Compare == null &&
                Sculptor.Views?.Turning != true && photo.Load is not { IsCompleted: false }))
            {
                if (FrameCharacter(_designBody) is { } frame)
                {
                    _comparisonLife ??= new();
                    photo.Clear();
                    photo.Load = ReadCurrent(frame, _comparisonLife.Token);
                }
                else _message = Loc.T("Frame your character in the game and retry.");
            }
            if (_designA.Load != null || _designB.Load != null)
            {
                var min = ImGui.GetCursorScreenPos();
                var size = new Vector2(width, Math.Min(width * 1.24f, 355 * s));
                var draw = ImGui.GetWindowDrawList();
                draw.AddRectFilled(min, min + size, Theme.U32(Theme.Card), 5 * s);
                ImGui.Dummy(size);
                if (photo.Load is { IsCompletedSuccessfully: true } loaded)
                {
                    var image = loaded.Result;
                    var fit = Math.Min(width / image.Width, size.Y / image.Height);
                    var scaled = new Vector2(image.Width, image.Height) * fit;
                    var start = min + (size - scaled) * .5f;
                    draw.AddImage(image.Handle, start, start + scaled);
                }
                else if (photo.Load?.IsFaulted == true)
                {
                    _ = photo.Load.Exception;
                    draw.AddText(min + new Vector2(6 * s), Theme.U32(Theme.Warn), Loc.T("Capture failed"));
                }
            }
            ImGui.EndGroup();
        }
        Draw(_designA, Loc.T("Capture A"));
        ImGui.SameLine();
        Draw(_designB, Loc.T("Capture B"));
        if ((_designA.Load != null || _designB.Load != null) && ImGui.SmallButton(Loc.T("Clear pictures"))) ClearComparison();
    }

    private void BriefPanel(float s)
    {
        if (!ImGui.CollapsingHeader(Loc.T("Design preferences"), ImGuiTreeNodeFlags.DefaultOpen)) return;
        Wrapped(Theme.Muted, Loc.T("Only the active preferences are shared with an assistant that has edit access. Masks enforce protection."));
        var style = Config.AssistantStyle;
        var avoid = Config.AvoidStyle;
        var intensity = Config.PreferredIntensity;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##goal", Loc.T("Desired style"), ref style, 160))
            Config.AssistantStyle = Configuration.CleanStyle(style);
        if (ImGui.IsItemDeactivatedAfterEdit()) _plugin.SaveConfig();
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##avoid", Loc.T("What to avoid"), ref avoid, 160))
            Config.AvoidStyle = Configuration.CleanStyle(avoid);
        if (ImGui.IsItemDeactivatedAfterEdit()) _plugin.SaveConfig();
        ImGui.SetNextItemWidth(130 * s);
        if (ImGui.SliderInt(Loc.T("Preferred intensity"), ref intensity, 5, 100, "%d %%", ImGuiSliderFlags.AlwaysClamp))
            Config.PreferredIntensity = intensity;
        if (ImGui.IsItemDeactivatedAfterEdit()) _plugin.SaveConfig();
        if (Sculptor.ChatEdits)
        {
            var feedback = Sculptor.RefinementNote;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputTextWithHint("##refinement", Loc.T("Feedback for the next edit · this session"), ref feedback, 160))
                Sculptor.RefinementNote = Configuration.CleanStyle(feedback);
        }
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##newBrief", Loc.T("Name these preferences"), ref _briefName, 40);
        var entry = DesignBrief.Create(_briefName, style, avoid, intensity);
        bool duplicate = Config.Briefs.Any(b => b.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase));
        ImGui.BeginDisabled(entry.Name.Length == 0 || duplicate || Config.Briefs.Count >= 24);
        if (ImGui.SmallButton(Loc.T("Save preferences")))
        {
            Config.Briefs.Add(entry);
            _briefName = "";
            _plugin.SaveConfig();
        }
        ImGui.EndDisabled();
        if (duplicate) Wrapped(Theme.Warn, Loc.T("Choose a different name."));
        if (Config.Briefs.Count == 0) return;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##styleLibrary", Loc.T("Saved preferences")))
        {
            for (int i = 0; i < Config.Briefs.Count; i++)
            {
                var item = Config.Briefs[i];
                ImGui.PushID(i);
                if (ImGui.SmallButton(Loc.T("Remove")))
                {
                    Config.Briefs.RemoveAt(i);
                    _plugin.SaveConfig();
                    ImGui.PopID();
                    break;
                }
                ImGui.SameLine();
                if (ImGui.Selectable(item.Name))
                {
                    Config.AssistantStyle = item.Style;
                    Config.AvoidStyle = item.Avoid;
                    Config.PreferredIntensity = item.Intensity;
                    _plugin.SaveConfig();
                }
                ImGui.PopID();
            }
            ImGui.EndCombo();
        }
    }
}
