using Newtonsoft.Json.Linq;

namespace Forma;

/// <summary>One opt-in, one-shot capture. Only the editor thread may start or retrieve a view.</summary>
internal sealed class CharacterViews(bool allowBody, Func<bool, CharacterCrop?> frame,
    Func<CharacterCrop, CancellationToken, Task<byte[]>> capture, Func<long>? clock = null,
    Func<float, IViewTurn?>? turn = null, Func<string>? camera = null,
    Func<string, CharacterCrop?>? detail = null,
    Func<float, FocusCamera.PortraitGuide, IViewTurn?>? portrait = null,
    Func<IDisposable?>? hideHud = null)
{
    private sealed record Pending(string Ticket, string Scope, string Revision, long Deadline,
        CancellationTokenSource Cancellation, string? Angle, IViewTurn? Turn, string? Feature,
        FocusCamera.PortraitGuide? Guide)
    {
        internal CharacterCrop Crop;
        internal Task<byte[]>? Picture;
        internal IDisposable? Hud;
        internal bool Retried;
    }

    private const int Lifetime = 5000;
    // At most five angles and eight regions. Keep only lens/pose settings
    // for the active permission session. No image or client address survives.
    private readonly Dictionary<(string Angle, string? Feature), FocusCamera.PortraitLens> _lenses = new();
    private Pending? _pending;
    private (string Ticket, string Revision, string Reason)? _failed;
    private long _nextStart;
    private long Now => clock?.Invoke() ?? Environment.TickCount64;
    internal DesignerPair? Pair { get; set; }
    internal bool AllowBody => allowBody;
    internal bool AllowAngles => allowBody && turn != null;
    internal bool AllowFaceAngles => portrait != null;
    internal bool AllowFeatures => detail != null;
    internal string CameraState => camera?.Invoke() ?? "current";
    internal bool Turning => _pending?.Turn != null;
    internal long LastRequest { get; private set; } = -1;

    internal void CancelTicket(string? token)
    {
        if (token != null && _pending?.Ticket == token) Discard();
    }

    internal void Discard()
    {
        if (_pending is not { } work) return;
        _pending = null;
        try { work.Cancellation.Cancel(); }
        finally
        {
            work.Cancellation.Dispose();
            try { work.Turn?.Dispose(); }
            finally { work.Hud?.Dispose(); }
        }
    }

    internal void Expire()
    {
        if (_pending != null && Now >= _pending.Deadline) Discard();
    }

    // Called on the drawing thread only. No drawing or camera work on the pipe listener.
    internal void UpdateTurn(bool interrupted)
    {
        if (_pending?.Turn is not { } movement) return;
        if (interrupted || Now >= _pending.Deadline) { Discard(); return; }
        try
        {
            if (!movement.Tick())
            {
                _failed = (_pending.Ticket, _pending.Revision, movement.Failure);
                Discard();
            }
        }
        catch { Discard(); }
    }

    private CharacterCrop? Frame(string scope, string? feature) =>
        feature != null ? detail!(feature) : frame(scope == "body");

    internal string? Begin(string scope, string revision, JObject reply, string? angle = null, string? feature = null)
    {
        Expire();
        if (scope != "face" && !(scope == "body" && allowBody)) return "This view is not enabled.";
        long now = Now;
        if (_pending != null || now < _nextStart) return "A view was just requested. Try again shortly.";
        float target = 0;
        if (feature != null && (scope != "face" || !AllowFeatures || !ViewAngles.Feature(feature)))
            return "Choose eyes, lefteye, righteye, brows, nose, lips or chin in face view.";
        if (angle != null && (!ViewAngles.TryGet(angle, out target) ||
            (scope == "body" ? !AllowAngles : !AllowFaceAngles || !ViewAngles.Face(angle))))
            return "Enable automatic camera angles and choose a supported angle for this view.";
        if (angle is "left" or "frontleft" && feature == "righteye" ||
            angle is "right" or "frontright" && feature == "lefteye")
            return "Use the front or the same side to inspect an individual eye.";
        // A requested turn can fit an initially clipped character. The final
        // crop still has to pass the same checks before any readback starts.
        var crop = angle == null ? Frame(scope, feature) : null;
        if (angle == null && crop == null)
            return scope == "face" ? "Keep the face visible and leave some space around it." :
                "Frame the character from head to feet with space around the body.";

        int lifetime = angle == null ? Lifetime : 9000;
        var cancellation = new CancellationTokenSource(lifetime);
        try
        {
            IViewTurn? movement = null;
            FocusCamera.PortraitGuide? guide = null;
            if (angle != null)
            {
                if (scope == "face")
                {
                    guide = new(feature, _lenses.TryGetValue((angle, feature), out var prior) ? prior : null);
                    movement = portrait!(target, guide);
                }
                else movement = turn!(target);
                if (movement == null)
                {
                    cancellation.Dispose();
                    return "Camera unavailable. End Cammy freecam, check Forma camera access and keep the character in view.";
                }
            }
            var work = _pending = new(Guid.NewGuid().ToString("N"), scope, revision, now + lifetime, cancellation,
                angle, movement, feature, guide);
            _failed = null;
            _nextStart = now + 2000;
            LastRequest = now;
            work.Hud = hideHud?.Invoke();
            if (angle == null && work.Hud == null) StartPicture(work, crop!.Value);
            else if (angle == null) work.Crop = crop!.Value;
            else reply["angle"] = angle;
            if (feature != null) reply["feature"] = feature;
            reply["ticket"] = work.Ticket;
            reply["scope"] = scope;
            reply["pending"] = true;
            return null;
        }
        catch (Exception)
        {
            if (_pending != null) Discard();
            else cancellation.Dispose();
            return "The game view could not be captured.";
        }
    }

    private void StartPicture(Pending work, CharacterCrop crop)
    {
        work.Crop = crop;
        work.Picture = capture(crop, work.Cancellation.Token);
        _ = work.Picture.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    internal string? Read(string ticket, string revision, JObject reply)
    {
        Expire();
        if (_failed is { } failed && failed.Ticket == ticket && failed.Revision == revision)
        {
            _failed = null;
            return failed.Reason;
        }
        if (_pending is not { } work || work.Ticket != ticket || work.Revision != revision)
            return "This view is unavailable or expired.";
        reply["scope"] = work.Scope;
        if (work.Angle != null) reply["angle"] = work.Angle;
        if (work.Feature != null) reply["feature"] = work.Feature;
        if (work.Turn is { } movement)
        {
            if (!movement.Ready)
            {
                if (work.Picture != null) { Discard(); return "Camera moved during capture."; }
                reply["pending"] = true;
                return null;
            }
            if (work.Picture == null)
            {
                try
                {
                    if (Frame(work.Scope, work.Feature) is not { } crop) { Discard(); return "Leave more space around the character."; }
                    StartPicture(work, crop);
                }
                catch { Discard(); return "The game view could not be captured."; }
            }
        }
        if (work.Turn == null && work.Picture == null)
        {
            // Wait for a HUD-free render before reading a stationary view.
            if (Frame(work.Scope, work.Feature) is not { } next || !Matches(work.Crop, next))
            { Discard(); return "The framing changed. Hold the camera still and try again."; }
            try { StartPicture(work, next); }
            catch { Discard(); return "The game view could not be captured."; }
        }
        if (work.Picture is not { IsCompleted: true })
        {
            reply["pending"] = true;
            return null;
        }
        bool recapturing = false;
        try
        {
            if (!work.Picture.IsCompletedSuccessfully || work.Cancellation.IsCancellationRequested)
                return "The game view could not be captured.";
            // A camera or resolution change between request and read could put
            // unrelated game content in the original rectangle.
            if (Frame(work.Scope, work.Feature) is not { } current)
                return "The framing changed. Hold the camera still and try again.";
            if (!Matches(work.Crop, current))
            {
                if (work.Guide == null || work.Retried || current.ViewportId != work.Crop.ViewportId ||
                    current.ViewportSize != work.Crop.ViewportSize)
                    return "The framing changed. Hold the camera still and try again.";
                // Discard the stale pixels. Use only a newly validated face
                // on the same live turn, then recheck it before delivery.
                work.Retried = true;
                StartPicture(work, current);
                reply["pending"] = true;
                recapturing = true;
                return null;
            }
            byte[] jpeg = work.Picture.Result;
            if (jpeg.Length is < 5 or > 180000 || jpeg[0] != 255 || jpeg[1] != 216 || jpeg[2] != 255 ||
                jpeg[^2] != 255 || jpeg[^1] != 217) return "The game view was invalid.";
            Pair?.Add(string.Join(" · ", new[] { work.Scope, work.Angle ?? "current", work.Feature }.Where(s => s != null)), jpeg);
            reply["mime"] = "image/jpeg";
            reply["jpeg"] = Convert.ToBase64String(jpeg);
            if (work.Guide?.Settled is { } lens && work.Angle != null)
            {
                _lenses[(work.Angle, work.Feature)] = lens;
                reply["matchedLens"] = work.Guide.Matched;
            }
            reply["pending"] = false;
            return null;
        }
        finally { if (!recapturing) Discard(); }
    }

    private static bool Matches(CharacterCrop a, CharacterCrop b)
    {
        if (a.ViewportId != b.ViewportId || a.ViewportSize != b.ViewportSize) return false;
        var size = a.Uv1 - a.Uv0;
        return ((a.Uv0 - b.Uv0) / size).LengthSquared() < .0225f &&
            ((a.Uv1 - b.Uv1) / size).LengthSquared() < .0225f;
    }
}
