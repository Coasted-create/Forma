using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;

namespace Forma;

public sealed partial class SculptWindow
{
    private const string ReferencePayload = "FormaReferenceImage";
    private FileDialogManager? _referenceBrowser;
    private bool _browsingReference, _referenceHelp;
    private Task<ReferenceImages.Loaded>? _referenceImport;
    private string _referenceInputError = "";
    internal Func<CancellationToken, Task<ReferenceInput>> ReadReferenceClipboard { get; set; }
        = ReferenceClipboard.ReadAsync;

    private void CloseReferenceInputs()
    {
        _referenceBrowser?.Reset();
        _referenceBrowser = null;
        _browsingReference = _referenceHelp = false;
        _referenceInputError = "";
        if (_referenceImport is { } pending)
        {
            _referenceImport = null;
            _ = pending.ContinueWith(static task =>
            {
                if (task.IsCompletedSuccessfully) task.Result.Texture.Dispose();
                else _ = task.Exception;
            }, TaskScheduler.Default);
        }
    }

    // Keep the previous image and marks until the replacement has been decoded.
    // Only switch textures at a frame boundary, before submitting the image command.
    private void BeginReferenceInput(string? path, CancellationToken token)
    {
        if (!_matching || token.IsCancellationRequested || _referenceImport != null) return;
        _referenceInputError = "";
        var clipboard = ReadReferenceClipboard;
        var textures = _plugin.Textures;
        _referenceImport = Task.Run(() => ReferenceImages.LoadAsync(textures, path, clipboard, token), token);
    }

    private void FinishReferenceInput()
    {
        if (_referenceImport is not { IsCompleted: true } pending) return;
        _referenceImport = null;
        if (pending.IsCanceled) return;
        if (pending.IsFaulted)
        {
            _referenceInputError = pending.Exception!.GetBaseException() switch
            {
                ReferenceImages.ClipboardEmpty => Loc.T("Copy an image or a single JPG or PNG file, then paste again."),
                ReferenceImages.ClipboardBusy => Loc.T("The clipboard is busy. Try pasting again."),
                ReferenceImages.InvalidPath => Loc.T("Choose a JPG or PNG on a local drive."),
                ReferenceImages.TooLarge => Loc.T("This image is too large. Try a smaller JPG or PNG up to 16 MB."),
                FileNotFoundException or DirectoryNotFoundException => Loc.T("File not found. Browse to the image again."),
                UnauthorizedAccessException or IOException => Loc.T("Cannot read the image. Check file access and try again."),
                _ => Loc.T("Could not decode this image. Try a different JPG or PNG.")
            };
            return;
        }
        var result = pending.Result;
        _example.Clear();
        _example.Load = Task.FromResult(result.Texture);
        _referencePath = result.Path;
        _omitGuides.Clear();
        _referenceIssue = _referenceInputError = "";
    }

    private void SelectReferenceFiles(IReadOnlyList<string> files, IReadOnlyList<string> folders, CancellationToken token)
    {
        if (token.IsCancellationRequested || !_matching) return;
        if (!ReferenceImages.OneImage(files, folders))
        {
            _referenceInputError = Loc.T("Choose one JPG or PNG at a time.");
            return;
        }
        BeginReferenceInput(files[0], token);
    }

    private void BrowseReference(CancellationToken token)
    {
        if (_browsingReference || _referenceImport != null) return;
        try
        {
            string? start = _referenceBrowser == null ? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) : null;
            _referenceBrowser ??= new FileDialogManager();
            _browsingReference = true;
            _referenceBrowser.OpenFileDialog(Loc.T("Choose a reference photo"), Loc.T("Images") + "{.jpg,.jpeg,.png}",
                (ok, files) =>
                {
                    if (token.IsCancellationRequested) return;
                    _browsingReference = false;
                    if (ok) SelectReferenceFiles(files, [], token);
                }, 1, string.IsNullOrEmpty(start) ? null : start, true);
        }
        catch (Exception) { ReferenceBrowserFailed(); }
    }

    private void DrawReferenceBrowser()
    {
        if (!_browsingReference) return;
        try { _referenceBrowser?.Draw(); }
        catch (Exception) { ReferenceBrowserFailed(); }
    }

    private void ReferenceBrowserFailed()
    {
        _browsingReference = false;
        _referenceBrowser?.Reset();
        _referenceBrowser = null;
        _referenceInputError = Loc.T("Could not open the file picker. Paste the image or its path instead.");
    }

    private void DrawReferenceInputs(float s, CancellationToken token)
    {
        ImGui.SameLine();
        if (ImGui.SmallButton(_referenceHelp ? Loc.T("Hide instructions") : Loc.T("How it works")))
            _referenceHelp = !_referenceHelp;
        if (_referenceHelp)
        {
            Wrapped(Theme.Text, Loc.T("1. Add your reference on the left. Capture the matching angle in-game on the right."));
            Wrapped(Theme.Text, _sideMatch
                ? _bodyMatch ? Loc.T("2. Mark the full height, then the back and front of the chest, ribs and hips.")
                    : Loc.T("2. Mark the bridge and chin. Measure from the guide inside the head to the nose, lips and chin.")
                : _bodyMatch
                ? Loc.T("2. On each image, click the top of the head and the sole of a foot. Then click both outer shoulders.")
                : Loc.T("2. On each image, click both pupil centres. Then click the two outer edges of the nose."));
            Wrapped(Theme.Text, Loc.T("3. Choose the suggested changes, adjust Strength and try them on a new layer. You can undo the result."));
        }
        Wrapped(Theme.Muted, Loc.T("Use matching angles. Marks from Front and Side combine in one layer. Images stay local."));
        bool busy = _referenceImport != null || _browsingReference;
        float gap = ImGui.GetStyle().ItemSpacing.X;
        float width = ImGui.GetContentRegionAvail().X;
        float frame = ImGui.GetFrameHeight();
        ImGui.BeginDisabled(busy);
        var load = Loc.T("Load photo");
        var loadWidth = ImGui.CalcTextSize(load).X + ImGui.GetStyle().FramePadding.X * 2;
        ImGui.SetNextItemWidth(Math.Max(60 * s, width - gap - loadWidth));
        bool enter = ImGui.InputTextWithHint("##localFile", Loc.T("Optional file path · JPG or PNG up to 16 MB"),
            ref _referencePath, 32768, ImGuiInputTextFlags.EnterReturnsTrue);
        bool pathActive = ImGui.IsItemActive(), edited = ImGui.IsItemEdited();
        ImGui.SameLine();
        if ((ImGui.Button(load) || enter) && !busy)
        {
            if (string.IsNullOrWhiteSpace(_referencePath)) BrowseReference(token);
            else BeginReferenceInput(_referencePath, token);
        }

        var browse = Loc.T("Browse files");
        var paste = Loc.T("Paste image");
        float half = (width - gap) / 2;
        var minimum = Math.Max(ImGui.CalcTextSize(browse).X, ImGui.CalcTextSize(paste).X) + 18 * s;
        bool compact = (half - gap) / 2 < minimum || half < ImGui.CalcTextSize(Loc.T("Capture current view")).X + 18 * s;
        float button = compact ? half : (half - gap) / 2;
        if (Theme.Button(browse, new(button, frame), Theme.Kind.Primary, enabled: !busy, id: "##refBrowse"))
            BrowseReference(token);
        ImGui.SameLine();
        var io = ImGui.GetIO();
        bool shortcut = !busy && !_viewport.TextInput && ImGui.IsWindowFocused() &&
            !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup) && (!io.WantTextInput || pathActive && !edited) &&
            io.KeyCtrl && !io.KeyAlt && !io.KeyShift && !io.KeySuper && ImGui.IsKeyPressed(ImGuiKey.V, false);
        if (Theme.Button(paste, new(button, frame), enabled: !busy, id: "##refPaste") || shortcut)
            BeginReferenceInput(null, token);
        Tip(Loc.T("Ctrl+V pastes a copied image, screenshot, file or file path."));
        ImGui.EndDisabled();
        if (!busy && _plugin.DragDrop is { ServiceAvailable: true } drop)
            drop.CreateImGuiSource(ReferencePayload, static m => ReferenceImages.OneImage(m.Files, m.Directories),
                static _ => { ImGui.TextUnformatted(Loc.T("Drop on the reference photo")); return true; });
        if (!compact) ImGui.SameLine();
    }

    private void ReferenceDropTarget(Vector2 p, Vector2 size, float s, bool clicked)
    {
        var drop = _plugin.DragDrop;
        bool available = drop is { ServiceAvailable: true };
        bool ready = !_browsingReference && _referenceImport == null;
        var token = _photoLifetime!.Token;
        if (ready && available && drop!.CreateImGuiTarget(ReferencePayload, out var files, out var folders))
            SelectReferenceFiles(files, folders, token);
        if (_example.Load != null) return;
        if (ready && clicked) BrowseReference(token);
        bool hover = ready && ImGui.IsItemHovered();
        if (hover) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRect(p + new Vector2(2 * s), p + size - new Vector2(2 * s),
            Theme.U32(hover ? Theme.Accent : Theme.Line), 6 * s);
        ReferenceHint(p, size, s, true);
    }

    private void ReferenceHint(Vector2 p, Vector2 size, float s, bool source)
    {
        var centre = p + size * .5f;
        var draw = ImGui.GetWindowDrawList();
        var icon = source ? FontAwesomeIcon.Images : FontAwesomeIcon.Camera;
        Icons.Draw(draw, centre - Icons.Size(icon) / 2 - new Vector2(0, 27 * s), Theme.U32(Theme.Accent), icon);
        var title = source ? _plugin.DragDrop is { ServiceAvailable: true }
            ? Loc.T("Drop an image here") : Loc.T("Click to browse") : Loc.T("Capture current view");
        var hint = source ? Loc.T("JPG or PNG · Ctrl+V") : _sideMatch ? Loc.T("Turn to the side") : _bodyMatch ? Loc.T("Show head to toe") : Loc.T("Look straight ahead");
        void Centre(string text, float y, Vector4 colour)
        {
            var measured = ImGui.CalcTextSize(text);
            if (measured.X <= size.X - 6 * s)
                draw.AddText(centre - measured / 2 + new Vector2(0, y * s), Theme.U32(colour), text);
        }
        Centre(title, 0, Theme.Text);
        Centre(hint, 20, Theme.Muted);
    }

    internal static string ProfilePrompt(bool body, int index) => (body, index) switch
    {
        (true, 0 or 1) => ReferencePrompt(true,index),
        (true, 2) => Loc.T("Click the back at chest height"),
        (true, 3) => Loc.T("Click the front of the chest"),
        (true, 4) => Loc.T("Click the back at lower rib height"),
        (true, 5) => Loc.T("Click the front of the lower ribs"),
        (true, 6) => Loc.T("Click the back of the hips"),
        (true, 7) => Loc.T("Click the front of the hips"),
        (false, 0) => Loc.T("Click the bridge at eye level"),
        (false, 1) => Loc.T("Click the underside of the chin"),
        (false, 2) => Loc.T("Click the inner guide at nose height"),
        (false, 3) => Loc.T("Click the tip of the nose"),
        (false, 4) => Loc.T("Click the inner guide at lip height"),
        (false, 5) => Loc.T("Click the front of the lips"),
        (false, 6) => Loc.T("Click the inner guide at chin height"),
        (false, 7) => Loc.T("Click the front of the chin"),
        _ => Loc.T("Complete")
    };

    internal static string ReferencePrompt(bool body, int index) => (body, index) switch
    {
        (false, 0) => Loc.T("Click the centre of the left pupil"),
        (false, 1) => Loc.T("Click the centre of the right pupil"),
        (false, 2) => Loc.T("Click the left outer edge of the nose"),
        (false, 3) => Loc.T("Click the right outer edge of the nose"),
        (false, 4) => Loc.T("Click the left mouth corner"),
        (false, 5) => Loc.T("Click the right mouth corner"),
        (false, 6) => Loc.T("Click the inner corner of one eye"),
        (false, 7) => Loc.T("Click its outer corner"),
        (false, 8) => Loc.T("Click the upper lid above that pupil"),
        (false, 9) => Loc.T("Click the lower lid below that pupil"),
        (false, 10) => Loc.T("Click the top of the upper lip"),
        (false, 11) => Loc.T("Click the bottom of the lower lip"),
        (true, 0) => Loc.T("Click the top of the head"),
        (true, 1) => Loc.T("Click the sole of one foot"),
        (true, 2) => Loc.T("Click the outside of the left shoulder"),
        (true, 3) => Loc.T("Click the outside of the right shoulder"),
        (true, 4) => Loc.T("Click the left edge of the narrowest waist"),
        (true, 5) => Loc.T("Click the right edge at that height"),
        (true, 6) => Loc.T("Click the left edge of the widest hips"),
        (true, 7) => Loc.T("Click the right edge at that height"),
        (true, 8) => Loc.T("Click the outside of one thigh"),
        (true, 9) => Loc.T("Click the inside of that thigh"),
        (true, 10) => Loc.T("Click the hip joint on that side"),
        (true, 11) => Loc.T("Click the ankle on that side"),
        _ => Loc.T("Complete")
    };
}
