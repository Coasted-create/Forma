using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;

namespace Forma;

public sealed partial class SculptWindow
{
    private sealed class ReferencePhoto
    {
        internal readonly List<Vector2> Points = [];
        internal Task<IDalamudTextureWrap>? Load;

        internal Task<Vector2[]>? Analysis;
        internal int Drag = -1;
        internal string Hint = "";

        internal void ClearMarks()
        {
            if (Analysis != null)
                _ = Analysis.ContinueWith(static task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
            Analysis = null;
            Points.Clear();
            Hint = "";
            Drag = -1;
        }

        internal void Clear()
        {
            ClearMarks();
            if (Load != null)
                _ = Load.ContinueWith(static task =>
                {
                    if (task.IsCompletedSuccessfully) task.Result.Dispose();
                    else _ = task.Exception;
                }, TaskScheduler.Default);
            Load = null;
        }
    }

    private ReferencePhoto _example = new(), _currentPhoto = new(), _otherExample = new(), _otherPhoto = new();
    private bool _sideMatch;
    private long _otherRevision;

    private void ChangeView(bool side)
    {
        if (_sideMatch == side || _referenceImport != null || _browsingReference) return;
        _sideMatch = side;
        (_example, _otherExample) = (_otherExample, _example);
        (_currentPhoto, _otherPhoto) = (_otherPhoto, _currentPhoto);
        (_photoRevision, _otherRevision) = (_otherRevision, _photoRevision);
        _referencePath = _referenceIssue = _referenceInputError = "";
    }
    private readonly HashSet<string> _omitGuides = new();
    private bool _matching, _bodyMatch;
    private string _referencePath = "", _referenceIssue = "";
    private long _photoRevision;
    private float _matchStrength = 45;
    private CancellationTokenSource? _photoLifetime;

    private void ClearReference()
    {
        _matching = false;
        _referencePath = _referenceIssue = "";
        _photoLifetime?.Cancel();
        CloseReferenceInputs();
        _photoLifetime?.Dispose();
        _photoLifetime = null;
        _example.Clear();
        _currentPhoto.Clear();
        _otherExample.Clear();
        _otherPhoto.Clear();
        _sideMatch = false;
        _omitGuides.Clear();
    }

    private void ReferencePanel(float s)
    {
        if (ImGui.Button(_matching ? Loc.T("Close reference") : Loc.T("Match a reference"), new Vector2(0, 27 * s)))
        {
            if (_matching) ClearReference();
            else { _matching = true; _photoLifetime = new(); }
        }
        Tip(Loc.T("Use a local photo and paired landmarks to suggest slider adjustments."));
    }

    private async Task<IDalamudTextureWrap> ReadCurrent(CharacterCrop frame, CancellationToken token)
    {
        var jpeg = await CharacterPicture.CaptureAsync(_plugin, frame, token).ConfigureAwait(false);
        return await _plugin.Textures.CreateFromImageAsync(jpeg, "Forma.LocalComparison", token).ConfigureAwait(false);
    }

    private void ReferenceWindow(float s)
    {
        if (!_matching || _photoLifetime == null) return;
        ImGui.SetNextWindowSize(new Vector2(800, 718) * s, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(435, 335) * s, new Vector2(4000));
        bool open = true;
        try
        {
            if (ImGui.Begin("Forma  /  " + Loc.T("Match a reference") + "###formaReference", ref open, ImGuiWindowFlags.NoCollapse))
            {
                DrawReference(s, _photoLifetime.Token);
                DrawReferenceBrowser();
            }
        }
        finally { ImGui.End(); }
        if (!open) ClearReference();
    }

    private void DrawReference(float s, CancellationToken token)
    {
        FinishReferenceInput();
        ImGui.BeginDisabled(_referenceImport != null || _browsingReference);
        var body = _bodyMatch;
        if (ImGui.RadioButton(Loc.T("Face"), !body)) body = false;
        ImGui.SameLine();
        if (ImGui.RadioButton(Loc.T("Body"), body)) body = true;
        if (body != _bodyMatch)
        {
            _bodyMatch = body;
            _example.ClearMarks();
            _currentPhoto.Clear();
            _otherExample.ClearMarks();
            _otherPhoto.Clear();
            _omitGuides.Clear();
        }
        ImGui.SameLine();
        if (ImGui.RadioButton(Loc.T("Front"), !_sideMatch)) ChangeView(false);
        ImGui.SameLine();
        if (ImGui.RadioButton(Loc.T("Side"), _sideMatch)) ChangeView(true);
        ImGui.EndDisabled();
        var guides = ReferenceFit.Guides(body, _sideMatch);
        DrawReferenceInputs(s, token);
        ImGui.BeginDisabled(Sculptor.PreviewPending || _currentPhoto.Load is { IsCompleted: false } ||
            Sculptor.ShowOriginal || Sculptor.Compare != null || Sculptor.Views?.Turning == true);
        if (ImGui.Button(Loc.T("Capture current view"), new(-1, ImGui.GetFrameHeight())))
        {
            _referenceIssue = "";
            if (FrameCharacter(body) is { } frame)
            {
                _currentPhoto.Clear();
                _photoRevision = Sculptor.Revision;
                _currentPhoto.Load = ReadCurrent(frame, token);
            }
            else _referenceIssue = Loc.T("Frame your character in the game and retry.");
        }
        ImGui.EndDisabled();
        if (_referenceImport != null) Wrapped(Theme.Muted, Loc.T("Loading…"));
        if (_referenceInputError != "") Wrapped(Theme.Warn, _referenceInputError);
        if (_referenceIssue != "") Wrapped(Theme.Warn, _referenceIssue);
        var available = ImGui.GetContentRegionAvail();
        var box = new Vector2(Math.Max(1, (available.X - ImGui.GetStyle().ItemSpacing.X) / 2),
            Math.Clamp(available.Y - 260 * s, 180 * s, 940 * s));
        DrawPhoto(_example, guides, box, s, "A");
        ImGui.SameLine();
        DrawPhoto(_currentPhoto, guides, box, s, "B");
        if (_currentPhoto.Load?.IsCompletedSuccessfully != true || _example.Load?.IsCompletedSuccessfully != true ||
            _referenceImport != null) return;
        if (_photoRevision != Sculptor.Revision)
        {
            Wrapped(Theme.Warn, Loc.T("The preview changed. Capture again before matching."));
            return;
        }
        var match = ReferenceFit.Similarity(guides, _example.Points, _currentPhoto.Points);
        var proposed = ReferenceFit.Suggest(guides, _example.Points, _currentPhoto.Points);
        if (_otherPhoto.Load?.IsCompletedSuccessfully == true && _otherExample.Load?.IsCompletedSuccessfully == true)
        {
            if (_otherRevision != Sculptor.Revision)
                Wrapped(Theme.Warn, Loc.T("The other view is out of date and will be skipped."));
            else
            {
                var other = ReferenceFit.Guides(body, !_sideMatch);
                var extra = ReferenceFit.Similarity(other, _otherExample.Points, _otherPhoto.Points);
                if (extra.Count > 0)
                {
                    proposed.AddRange(ReferenceFit.Suggest(other, _otherExample.Points, _otherPhoto.Points));
                    match = ((match.Score * match.Count + extra.Score * extra.Count) / (match.Count + extra.Count),
                        match.Count + extra.Count);
                    Wrapped(Theme.Accent, Loc.T("Includes the marks from the other view."));
                }
            }
        }
        if (match.Count > 0)
        {
            ImGui.ProgressBar(match.Score, new(-1, ImGui.GetFrameHeight()),
                Loc.F("Proportion match  {0:0}%  ·  {1} spans", match.Score * 100, match.Count));
            Tip(Loc.T("Mean of the shorter divided by the longer normalized span. This measures only your marks."));
        }
        if (proposed.Count == 0)
        {
            if (Math.Min(_example.Points.Count, _currentPhoto.Points.Count) < 4)
                Wrapped(Theme.Muted, Loc.T("Make four clicks on each image for your first comparison. The first pair sets the scale."));
            else Wrapped(Theme.Muted, Loc.T("No adjustment suggested yet. Check the marks or continue with the next feature."));
            return;
        }
        Wrapped(Theme.Muted, Loc.T("Uncheck a feature to protect it. Masked features stay locked."));
        var selected = new List<ReferenceChange>();
        foreach (var value in proposed)
        {
            var allowed = Sculptor.ReferenceAllowed(value.Key);
            var use = allowed && !_omitGuides.Contains(value.Key);
            ImGui.BeginDisabled(!allowed);
            if (ImGui.Checkbox(SliderLabel(value.Key) + $"  {value.Ratio:0.00}×  ·  Δ {value.Amount * _matchStrength / 100:+0.00;-0.00;0.00}##ref" + value.Key, ref use))
            {
                if (use) _omitGuides.Remove(value.Key); else _omitGuides.Add(value.Key);
            }
            if (allowed && use) selected.Add(value);
            ImGui.EndDisabled();
        }
        ImGui.SetNextItemWidth(180 * s);
        ImGui.SliderFloat(Loc.T("Strength") + "##guide", ref _matchStrength, 1, 100, "%.0f %%", ImGuiSliderFlags.AlwaysClamp);
        ImGui.BeginDisabled(selected.Count == 0 || !Sculptor.Editable || Sculptor.PreviewPending);
        if (ImGui.Button(Loc.T("Try on a new layer")))
        {
            if (Sculptor.FitReference(selected, _matchStrength / 100, _photoRevision)) _referenceIssue = Loc.T("Reference layer added. Adjust strength in Layers.");
            else _referenceIssue = Loc.T("Check layer space, limits and masks before retrying.");
        }
        ImGui.EndDisabled();
    }

    private void DrawPhoto(ReferencePhoto photo, WidthGuide[] guides, Vector2 box, float s, string id)
    {
        ImGui.PushID(id);
        ImGui.BeginGroup();
        var p = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(p, p + box, Theme.U32(Theme.Card), 6 * s);
        var points = photo.Points;
        var clicked = ImGui.InvisibleButton("##photo", box);
        var source = id == "A";
        if (source) ReferenceDropTarget(p, box, s, clicked);
        if (photo.Load is { IsCompletedSuccessfully: true } ready)
        {
            var image = ready.Result;
            var scale = Math.Min(box.X / image.Width, box.Y / image.Height);
            var size = new Vector2(image.Width, image.Height) * scale;
            var start = p + (box - size) / 2;
            draw.AddImage(image.Handle, start, start + size);
            var local = ImGui.GetIO().MousePos - start;
            if (ImGui.IsItemClicked(ImGuiMouseButton.Left) && _referenceImport == null && photo.Analysis == null &&
                local.X >= 0 && local.Y >= 0 && local.X <= size.X && local.Y <= size.Y)
            {
                photo.Drag = -1;
                float nearest = 9 * s;
                for (int i = 0; i < points.Count; i++)
                {
                    var distance = Vector2.Distance(points[i] * scale, local);
                    if (distance < nearest) { nearest = distance; photo.Drag = i; }
                }
                if (photo.Drag < 0 && points.Count < guides.Length * 2)
                {
                    photo.Drag = points.Count;
                    points.Add(local / scale);
                }
            }
            if (!ImGui.IsItemActive()) photo.Drag = -1;
            if (photo.Drag >= 0 && photo.Drag < points.Count && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 1))
                points[photo.Drag] = Vector2.Clamp(local, Vector2.Zero, size) / scale;
            if (_sideMatch && !_bodyMatch && points.Count >= 2)
            {
                float offset = Math.Abs(points[1].Y - points[0].Y) * .24f;
                foreach (float x in new[] { points[0].X + offset, points[0].X - offset })
                {
                    if (x < 0 || x >= image.Width) continue;
                    draw.AddLine(start + new Vector2(x,points[0].Y) * scale, start + new Vector2(x,points[1].Y) * scale,
                        Theme.U32(Theme.Muted), s);
                }
            }
            for (int i = 0; i < points.Count; ++i)
            {
                var at = start + points[i] * scale;
                if (i % 2 == 1) draw.AddLine(start + points[i - 1] * scale, at, Theme.U32(Theme.Accent), 2 * s);
                draw.AddCircleFilled(at, 4 * s, 0xFF131619);
                var near = Vector2.Distance(local, points[i] * scale) < 8 * s;
                draw.AddCircleFilled(at, (near ? 4 : 2.6f) * s, Theme.U32(near ? Theme.Warn : Theme.Accent));
                if (near && ImGui.IsItemHovered()) Tip(Loc.T(guides[i / 2].Label));
            }
        }
        else if (!source && photo.Load == null)
            ReferenceHint(p, box, s, false);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + box.X);
        var label = photo.Load == null ? (id == "A" ? Loc.T("Reference photo") : Loc.T("Current character"))
            : !photo.Load.IsCompleted ? Loc.T("Loading…") : !photo.Load.IsCompletedSuccessfully ? Loc.T("Image unavailable. Check the file or framing.")
            : points.Count < guides.Length * 2 ? $"{points.Count / 2 + 1}/{guides.Length}  ·  " + (_sideMatch ? ProfilePrompt(_bodyMatch, points.Count) : ReferencePrompt(_bodyMatch, points.Count)) : Loc.T("Complete");
        ImGui.TextColored(photo.Load?.IsCompletedSuccessfully == true && points.Count < guides.Length * 2 ? Theme.Accent : Theme.Text, label);
        DetectButtons(photo);
        ImGui.PopTextWrapPos();
        ImGui.BeginDisabled(points.Count == 0 || photo.Analysis != null);
        if (ImGui.SmallButton(Loc.T("Undo point")) && points.Count > 0) points.RemoveAt(points.Count - 1);
        ImGui.SameLine();
        if (ImGui.SmallButton(Loc.T("Clear marks"))) photo.ClearMarks();
        ImGui.EndDisabled();
        ImGui.EndGroup();
        ImGui.PopID();
    }
}
