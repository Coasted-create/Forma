// Modified for Forma, based on Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using GameCamera = FFXIVClientStructs.FFXIV.Client.Game.Camera;

namespace Forma;

/// <summary>
/// The focus camera: the game's own camera, helped along while you sculpt. It can zoom in further than the game lets
/// you (by narrowing the lens, so nothing is cut off or fades as it does when the camera itself comes close), turn to a
/// view of the face (front, three-quarter, side) and bring the part you work on to the middle of the screen. You keep
/// turning and zooming with the mouse as always; everything is put back when sculpting ends.
///
/// Nothing here knows which way the game counts its angles: every turn is steered by looking at what the screen shows
/// and correcting towards the goal, and a step that made things worse flips the direction.
/// </summary>
public sealed unsafe class FocusCamera : IDisposable
{
    private readonly IPluginLog _log;

    private bool _on;
    private nint _owner;
    private float _dirH, _dirV, _distance;
    private float _minFoV, _maxFoV, _foV, _tilt;
    private float _zoom = 1f;
    private bool _lensApplied;

    // A view belongs only to this camera during this editing session. Its values
    // are independent of the original snapshot used to restore the game.
    private readonly record struct View(float Horizontal, float Vertical, float Distance, float Tilt,
        float Minimum, float FieldOfView, float Zoom);
    private View? _savedView;
    internal bool HasSavedView => _savedView.HasValue;
    internal bool Turning => _turnTo.HasValue;
    internal bool Centring => _centre;

    private float? _turnTo;      // where the camera should stand around the head (radians), null: not turning
    private float _raiseTo;      // how high above level it should look from
    private DateTime _turnUntil;
    private bool _centre;        // bring the aim point to the middle of the screen (up and down)
    private DateTime _centreUntil;
    private DateTime _lostSince;

    private readonly Seek _seekH = new(), _seekV = new(), _seekTilt = new();

    private readonly Func<bool, nint>? _cameraSource;
    internal Func<bool>? ExternalCamera { get; init; }

    public FocusCamera(IPluginLog log) => _log = log;

    // A test or a later editor environment can provide a camera without a live game's manager.
    internal FocusCamera(IPluginLog log, Func<bool, nint> cameraSource) : this(log) => _cameraSource = cameraSource;

    /// <summary> True while the camera's limits are widened (between Begin and End). </summary>
    public bool On => _on;

    /// <summary> How much closer than the game's own closest view: 1 is as the game has it. </summary>
    public float Zoom
    {
        get => _zoom;
        set => _zoom = float.IsFinite(value) ? Math.Clamp(value, 1f, 8f) : 1f;
    }

    /// <summary> For the test line. </summary>
    public string State { get; private set; } = string.Empty;

    private GameCamera* Camera(bool requireActive = true)
    {
        if (ExternalCamera?.Invoke() == true) return null;
        if (_cameraSource != null) return (GameCamera*)_cameraSource(requireActive);
        var manager = CameraManager.Instance();
        if (manager == null)
            return null;
        if (!requireActive) return manager->Camera;
        var active = manager->GetActiveCamera();
        // only the normal camera (not a cutscene's, not the lobby's)
        return active != null && active == manager->Camera ? active : null;
    }

    /// <summary> Remembers how the camera is, so End can put it back. </summary>
    public void Begin()
    {
        if (_on)
            return;
        var cam = Camera();
        if (cam == null || !float.IsFinite(cam->DirH + cam->DirV + cam->Distance + cam->MinFoV + cam->MaxFoV + cam->FoV + cam->TiltOffset) ||
            cam->MaxFoV < .05f || cam->MinFoV > cam->MaxFoV || cam->FoV < cam->MinFoV || cam->FoV > cam->MaxFoV) return;
        _owner = (nint)cam;
        _dirH = cam->DirH;
        _dirV = cam->DirV;
        _distance = cam->Distance;
        _minFoV = cam->MinFoV;
        _maxFoV = cam->MaxFoV;
        _foV = cam->FoV;
        _tilt = cam->TiltOffset;
        _on = true;
    }

    /// <summary> Puts the camera back as it was (zoom, lens limits, tilt). The initial horizontal and vertical angles and distance are restored too. </summary>
    public void End()
    {
        if (!_on)
            return;
        _on = false;
        _zoom = 1f;
        _lensApplied = false;
        _savedView = null;
        CancelMotion();
        try
        {
            var cam = Camera(false);
            if (cam == null || (nint)cam != _owner) return;
            cam->DirH = _dirH;
            cam->DirV = _dirV;
            cam->Distance = _distance;
            cam->MinFoV = _minFoV;
            cam->MaxFoV = _maxFoV;
            cam->FoV = Math.Clamp(_foV, _minFoV, _maxFoV);
            cam->TiltOffset = _tilt;
        }
        catch (Exception ex)
        {
            _log.Warning($"Forma: could not put the camera back: {ex.Message}");
        }
    }

    internal void RememberView()
    {
        Begin();
        if (!_on) return;
        var cam = Camera();
        if (cam == null || (nint)cam != _owner ||
            !float.IsFinite(cam->DirH + cam->DirV + cam->Distance + cam->TiltOffset + cam->MinFoV + cam->FoV) ||
            cam->MinFoV > cam->FoV || cam->FoV > _maxFoV) return;
        _savedView = new(cam->DirH, cam->DirV, cam->Distance, cam->TiltOffset, cam->MinFoV, cam->FoV, _zoom);
    }

    internal bool RecallView()
    {
        if (!_on || _savedView is not { } view) return false;
        var cam = Camera();
        if (cam == null || (nint)cam != _owner) return false;
        CancelMotion();
        cam->DirH = view.Horizontal;
        cam->DirV = view.Vertical;
        cam->Distance = view.Distance;
        cam->TiltOffset = view.Tilt;
        cam->MinFoV = view.Minimum;
        cam->FoV = view.FieldOfView;
        _zoom = view.Zoom;
        _lensApplied = _zoom > 1.01f;
        return true;
    }

    internal void CancelMotion()
    {
        _turnTo = null;
        _centre = false;
    }

    internal readonly record struct BodyFrame(float Top, float Bottom, float ScreenHeight, float ScreenWidth = 0);

    // A repeatable portrait remembers optical geometry, never a camera pointer
    // or a screen rectangle. Reproject the current pose for every request.
    internal readonly record struct PortraitLens(float Vertical, float Distance, float FieldOfView, float Tilt,
        float Width, float Height, float StartDistance = 0);

    internal sealed class PortraitGuide(string? feature, PortraitLens? reference)
    {
        internal string? Feature => feature;
        internal PortraitLens? Reference => reference;
        internal PortraitLens? Settled { get; set; }
        internal bool Matched => Reference.HasValue && Settled == Reference;
    }

    // Independent of the editor's named bookmark. Revert only fields we changed
    // and only while they are still ours on the same live camera.
    internal IViewTurn? Inspect(float target, Func<Vector3?> direction, Func<bool> enabled,
        Func<BodyFrame?>? measure = null, Func<bool>? framed = null, PortraitGuide? portrait = null)
    {
        if (Turning || Centring || !enabled() || !float.IsFinite(target)) return null;
        if (portrait != null && (measure == null || framed == null)) return null;
        var cam = Camera();
        if (cam == null || (_on && _owner != (nint)cam) ||
            !float.IsFinite(cam->DirH + cam->DirV + cam->Distance + cam->MinFoV + cam->MaxFoV + cam->FoV + cam->TiltOffset) ||
            !(cam->Distance > .1f) || !(cam->FoV > 0 && cam->FoV <= cam->MaxFoV && cam->MaxFoV < MathF.PI) ||
            cam->MinFoV > cam->FoV || (measure != null && measure() == null)) return null;
        return new Inspection(this, (nint)cam, target, direction, enabled, measure, framed, portrait,
            new(cam->DirH, cam->DirV, cam->Distance, cam->TiltOffset, cam->MinFoV, cam->FoV, _zoom));
    }

    private sealed class Inspection(FocusCamera camera, nint owner, float target, Func<Vector3?> direction,
        Func<bool> enabled, Func<BodyFrame?>? measure, Func<bool>? framed, PortraitGuide? portrait,
        View original) : IViewTurn
    {
        private readonly Seek _tiltSeek = new();
        private readonly long _deadline = Environment.TickCount64 + 7500;
        private int _stable, _wait;
        private float _beforeStep, _requested;
        private int _responseFrames, _sign;
        private bool _fitting;
        private bool _triedReference, _matching, _reversedAtLimit;
        private float _portraitGoal;
        public string Failure { get; private set; } = "The camera or local character changed.";
        private bool _ended, _moved;
        private float _last = original.Horizontal;
        private float? _lens, _minimum, _tilt, _distance;
        public bool Ready => !_ended && _stable >= 3;

        private bool StillOurs(GameCamera* cam) => cam != null && (nint)cam == owner &&
            MathF.Abs(Wrap(cam->DirH - _last)) < .012f;

        public bool Tick()
        {
            if (_ended || !enabled()) return false;
            if (!Ready && Environment.TickCount64 >= _deadline)
            {
                Failure = _fitting && portrait != null ? "The face could not be framed. Check the camera and face landmarks."
                    : _fitting ? "The character could not be framed. Leave space around the feet and head."
                    : "The camera could not reach the requested angle.";
                return false;
            }
            var cam = camera.Camera();
            if (!StillOurs(cam) || !(cam->Distance > .1f) ||
                (_distance.HasValue && MathF.Abs(cam->Distance - _distance.Value) > .01f) ||
                (portrait != null && (!float.IsFinite(cam->FoV + cam->TiltOffset + cam->DirV) ||
                    MathF.Abs(cam->DirV - original.Vertical) > .01f ||
                    MathF.Abs(cam->FoV - (_lens ?? original.FieldOfView)) > .002f ||
                    MathF.Abs(cam->TiltOffset - (_tilt ?? original.Tilt)) > .002f ||
                    MathF.Abs(cam->Distance - (_distance ?? original.Distance)) > .01f)) ||
                direction() is not { } ray || !float.IsFinite(ray.LengthSquared()) ||
                ray.X * ray.X + ray.Z * ray.Z < .05f) return false;
            float measured = MathF.Atan2(-ray.X, -ray.Z);
            // Wait for a projected response to the last step. Comparing signed,
            // wrapped yaw deltas also works on the seam directly behind the actor.
            if (_requested != 0)
            {
                float actual = Wrap(measured - _beforeStep);
                if (MathF.Abs(actual) < MathF.Min(.015f, MathF.Abs(_requested) * .3f))
                {
                    if (++_responseFrames < 15) return true;
                    Failure = "No camera response. Check whether another tool holds the camera.";
                    return false;
                }
                if (_sign == 0) _sign = Math.Sign(actual * _requested);
                _requested = 0;
            }
            float error = Wrap(target - measured);
            if (MathF.Abs(error) <= (Ready ? .055f : .03f))
            {
                if (measure != null && !Ready)
                {
                    if (_wait > 0) { _wait--; return true; }
                    if (measure() is not { } frame || !(frame.ScreenHeight > 320) ||
                        !float.IsFinite(frame.Top + frame.Bottom + frame.ScreenHeight)) return false;
                    float span = frame.Bottom - frame.Top;
                    if (portrait != null) return FitPortrait(cam, frame, span, portrait);
                    if (span is < .015f or > 20f) return false;
                    // The crop validator is authoritative. A usable angle need
                    // not be re-centred or forced to an exact apparent height.
                    if (framed?.Invoke() == true)
                    {
                        _stable++;
                        return true;
                    }
                    _fitting = true;
                    if (framed != null) _stable = 0;
                    float goal = Math.Clamp(540 / frame.ScreenHeight, .62f, .69f);
                    if (framed != null && span > .48f && (span > goal + .065f || frame.Top < .09f || frame.Bottom > .93f)
                        && BackOut(cam, MathF.Max(1.16f, span / goal)))
                        return true;
                    if (span < goal - .075f || span > goal + .065f)
                    {
                        if (!Fit(cam, span / goal)) return false;
                        _wait = Math.Max(3, _wait);
                        _stable = 0;
                        return true;
                    }
                    float off = (frame.Top + frame.Bottom) * .5f - .51f;
                    if (MathF.Abs(off) > (framed == null ? .055f : .03f))
                    {
                        // Keep the gain low at telephoto zoom. A small change
                        // in tilt can span a large part of a narrow viewport.
                        float step = _tiltSeek.Step(off, Math.Clamp(cam->FoV * .32f, .018f, .3f), .04f);
                        var next = Math.Clamp(cam->TiltOffset + step, -.6f, .6f);
                        if (next == cam->TiltOffset) return false;
                        _tilt = cam->TiltOffset = next;
                        _stable = 0;
                        return true;
                    }
                    if (framed != null)
                    {
                        if (span > .44f && BackOut(cam, 1.15f)) return true;
                        Failure = "The projected body is clipped or landmarks are unavailable. Check the framing outline.";
                        return false;
                    }
                }
                _stable++;
                return true;
            }
            if (Ready) return false;
            _stable = 0;
            _moved = true;
            _fitting = false;
            _beforeStep = measured;
            _responseFrames = 0;
            _requested = _sign == 0 ? Math.Clamp(error, -.09f, .09f) : Math.Clamp(_sign * error * .92f, -.34f, .34f);
            cam->DirH = _last = Wrap(cam->DirH + _requested);
            return true;
        }

        private bool FitPortrait(GameCamera* cam, BodyFrame frame, float span, PortraitGuide guide)
        {
            _fitting = true;
            if (span is < .001f or > 5 || !float.IsFinite(frame.ScreenWidth) || frame.ScreenWidth <= 0 ||
                !float.IsFinite(cam->MaxFoV + cam->MinFoV) || cam->MaxFoV is < .05f or >= MathF.PI) return false;
            var current = new PortraitLens(cam->DirV, cam->Distance, cam->FoV, cam->TiltOffset,
                frame.ScreenWidth, frame.ScreenHeight, original.Distance);
            if (!_triedReference)
            {
                _triedReference = true;
                _portraitGoal = (guide.Feature == null ? .221f : .267f) *
                    Math.Clamp(frame.ScreenWidth / frame.ScreenHeight, .5f, 1f);
                // A long shot may have hit minimum FoV and needed a shorter
                // distance, too. Replay that distance only from the same
                // starting view, within the live camera's current limits.
                if (guide.Reference is { } last && last.Width == current.Width && last.Height == current.Height &&
                    last.Vertical == current.Vertical && (last.Distance == current.Distance ||
                    last.StartDistance == current.Distance && last.Distance >= MathF.Max(1.8f, cam->MinDistance) &&
                    last.Distance <= MathF.Min(10, cam->MaxDistance)) &&
                    last.FieldOfView >= .05f && last.FieldOfView <= cam->MaxFoV && MathF.Abs(last.Tilt) <= .6f)
                {
                    if (last.Distance != current.Distance) _distance = cam->Distance = last.Distance;
                    if (cam->MinFoV > last.FieldOfView) _minimum = cam->MinFoV = last.FieldOfView;
                    _lens = cam->FoV = last.FieldOfView;
                    _tilt = cam->TiltOffset = last.Tilt;
                    _matching = true;
                    _wait = 4;
                    return true;
                }
            }

            float off = (frame.Top + frame.Bottom) * .5f - .445f;
            bool valid = framed!.Invoke();
            if (valid && ((_matching && MathF.Abs(off) < .14f) ||
                (MathF.Abs(off) < .035f && MathF.Abs(span - _portraitGoal) < .018f)))
            {
                if (++_stable >= 3) guide.Settled = current;
                return true;
            }
            _matching = false;
            _stable = 0;
            // Centre before narrowing the lens. During a profile view both
            // eyes may coincide on screen, so span is the projected vertical
            // ruler at the eyes, measured from their actual 3D separation.
            if (MathF.Abs(off) >= .035f)
            {
                float step = _tiltSeek.Step(off, Math.Clamp(cam->FoV * .32f, .016f, .30f), .04f);
                float next = Math.Clamp(cam->TiltOffset + step, -.6f, .6f);
                // Starting at a tilt limit can prevent Seek's first probe.
                // Allow one inward probe, then fail closed if still blocked.
                if (next == cam->TiltOffset && !_reversedAtLimit)
                {
                    _reversedAtLimit = true;
                    _tiltSeek.Reverse();
                    next = Math.Clamp(cam->TiltOffset - step, -.6f, .6f);
                }
                if (next != cam->TiltOffset)
                {
                    _tilt = cam->TiltOffset = next;
                    return true;
                }
                // A failed probe at a limit should not strand the camera.
                if (MathF.Abs(off) > .15f) return false;
            }
            if (MathF.Abs(span - _portraitGoal) < .018f)
            {
                // A large head, a horizontal offset or a narrow viewport can
                // invalidate an otherwise centred portrait. Try a wider lens.
                if (valid || _portraitGoal <= .115f)
                {
                    Failure = "Could not verify the projected face or requested feature. Check the camera and rig.";
                    return false;
                }
                _portraitGoal *= .84f;
            }
            if (!Fit(cam, span / _portraitGoal))
            {
                if (!valid) { Failure = "Move closer and keep the whole face visible."; return false; }
                _portraitGoal = span;
            }
            _wait = Math.Max(3, _wait);
            return true;
        }

        private bool Fit(GameCamera* cam, float ratio)
        {
            if (!float.IsFinite(cam->FoV + cam->MaxFoV + cam->MinFoV) ||
                !(cam->MaxFoV >= .05f && cam->MaxFoV < MathF.PI && cam->FoV > 0)) return false;
            float desired = 2 * MathF.Atan(MathF.Tan(cam->FoV * .5f) * ratio);
            float lens = Math.Clamp(desired, MathF.Min(portrait != null ? .05f : .08f, cam->MaxFoV), cam->MaxFoV);
            if (MathF.Abs(lens - cam->FoV) > .001f)
            {
                if (cam->MinFoV > lens) _minimum = cam->MinFoV = lens;
                _lens = cam->FoV = lens;
                return true;
            }
            // Never go inside the game's minimum distance or the near fade zone.
            if (portrait != null && ratio < 1 && float.IsFinite(cam->MinDistance))
            {
                float next = MathF.Max(MathF.Max(cam->MinDistance, 1.8f), cam->Distance * MathF.Max(.5f, ratio));
                if (next >= cam->Distance) return false;
                _distance = cam->Distance = next;
                _wait = 5;
                return true;
            }
            // Widen the distance only when zooming out hit the normal lens limit.
            return BackOut(cam, ratio);
        }

        private bool BackOut(GameCamera* cam, float ratio)
        {
            if (ratio <= 1 || !float.IsFinite(cam->MaxDistance) || cam->MaxDistance <= cam->Distance) return false;
            float next = MathF.Min(MathF.Min(cam->MaxDistance, 10), cam->Distance * MathF.Min(ratio, 2));
            if (next <= cam->Distance) return false;
            _distance = cam->Distance = next;
            _wait = 5;
            return true;
        }

        public void Dispose()
        {
            if (_ended) return;
            _ended = true;
            var cam = camera.Camera();
            if (cam == null || (nint)cam != owner) return;
            if (_moved && StillOurs(cam)) cam->DirH = original.Horizontal;
            if (_tilt == cam->TiltOffset) cam->TiltOffset = original.Tilt;
            if (_distance == cam->Distance) cam->Distance = original.Distance;
            if (_minimum == cam->MinFoV) cam->MinFoV = original.Minimum;
            if (_lens == cam->FoV) cam->FoV = original.FieldOfView;
        }
    }

    // Match apparent size across different races, current lens settings and camera distances.
    // Perspective magnification scales with cot(FoV / 2). Keep the existing zoom limits.
    internal float FitZoom(float measuredSpan, float targetSpan, float fallback)
    {
        if (!_on || !(measuredSpan > 0 && targetSpan > 0) || !float.IsFinite(measuredSpan + targetSpan))
            return fallback;
        var cam = Camera();
        if (cam == null || (nint)cam != _owner || !(cam->FoV > 0 && cam->FoV < MathF.PI))
            return fallback;
        float desired = 2 * MathF.Atan(MathF.Tan(cam->FoV * .5f) * (measuredSpan / targetSpan));
        return Math.Clamp(_maxFoV / MathF.Max(.05f, desired), 1f, 8f);
    }

    /// <summary> Turn to stand at this angle around the head (as Atan2(x, z) of the way from the head to the camera). </summary>
    public void TurnTo(float around, float raise)
    {
        if (!_on || !float.IsFinite(around + raise)) return;
        _turnTo = Wrap(around);
        _raiseTo = raise;
        _turnUntil = DateTime.UtcNow.AddSeconds(3);
        _seekH.Restart();
        _seekV.Restart();
    }

    /// <summary> Bring the aim point to the middle of the screen (up and down) over the next moments. </summary>
    public void Centre()
    {
        if (!_on) return;
        _centre = true;
        _centreUntil = DateTime.UtcNow.AddSeconds(3);
        _lostSince = DateTime.MinValue;
        _seekTilt.Restart();
    }

    /// <summary> Back to the view height the game had (for the whole body). </summary>
    public void Uncentre()
    {
        _centre = false;
        var cam = Camera();
        if (_on && cam != null && (nint)cam == _owner)
            cam->TiltOffset = _tilt;
    }

    /// <summary>
    /// Every frame while sculpting. <paramref name="away"/>: the way you look, into the screen (null: unknown this frame).
    /// <paramref name="aimY"/>: where the aim point is on screen, 0 top to 1 bottom (null: not on screen).
    /// </summary>
    public void Update(Vector3? away, float? aimY)
    {
        if (!_on)
            return;
        var cam = Camera();
        if (cam == null || (nint)cam != _owner)
            return;

        // the lens: narrower is closer
        if (_zoom > 1.01f)
        {
            var want = Math.Clamp(_maxFoV / _zoom, 0.05f, _maxFoV);
            cam->MinFoV = MathF.Min(_minFoV, want);
            cam->FoV = want;
            _lensApplied = true;
        }
        else if (_lensApplied)
        {
            // A mild zoom changes FoV without changing the lens limits. Returning
            // to 1x must restore the original lens in that case as well.
            cam->MinFoV = _minFoV;
            cam->FoV = _foV;
            _lensApplied = false;
        }

        var now = DateTime.UtcNow;
        if (_turnTo is { } goal)
        {
            // (while the head is not on screen the turn waits; it gives up after a moment)
            if (now > _turnUntil)
                _turnTo = null;
            else if (away is { } into && float.IsFinite(into.LengthSquared()) && into.LengthSquared() > 1e-8f)
            {
                var toCamera = -Vector3.Normalize(into);
                var around = MathF.Atan2(toCamera.X, toCamera.Z);
                var raise = MathF.Asin(Math.Clamp(toCamera.Y, -1f, 1f));
                var errH = Wrap(goal - around);
                var errV = _raiseTo - raise;
                if (MathF.Abs(errH) < 0.02f && MathF.Abs(errV) < 0.04f)
                    _turnTo = null;
                else
                {
                    cam->DirH = Wrap(cam->DirH + _seekH.Step(errH, 0.2f, 0.09f));
                    var v = cam->DirV + _seekV.Step(errV, 0.2f, 0.05f);
                    if (cam->DirVMin < cam->DirVMax)
                        v = Math.Clamp(v, cam->DirVMin, cam->DirVMax);
                    cam->DirV = v;
                }

                State = $"turning: {errH:0.00} / {errV:0.00} rad to go";
            }

            if (_turnTo is null && _centre)
                _centreUntil = now.AddSeconds(3);
        }
        else if (_centre)
        {
            // only once the turn is done: both move the picture
            if (aimY is { } y && float.IsFinite(y))
            {
                var err = y - 0.5f;
                if (MathF.Abs(err) < 0.03f)
                    _centre = false;
                else if (now <= _centreUntil)
                    cam->TiltOffset = Math.Clamp(cam->TiltOffset + _seekTilt.Step(err, 0.25f, 0.02f), -0.6f, 0.6f);
                else if (MathF.Abs(err) > 0.38f && _zoom > 1.05f)
                {
                    // Tilting did not bring it in: come back out a little at a time until the part is on screen.
                    if ((now - _lostSince).TotalSeconds > 0.12)
                    {
                        _zoom = MathF.Max(1f, _zoom * 0.93f);
                        _lostSince = now;
                    }
                }
                else
                    _centre = false;

                State = $"centring: {err:0.00} of the screen to go, tilt {cam->TiltOffset:0.00}, zoom {_zoom:0.0}×";
            }
            else
            {
                // behind the camera: nothing to steer by
                if (now > _centreUntil.AddSeconds(2))
                    _centre = false;
                State = "centring: the part is not in front of the camera";
            }
        }
        else
        {
            State = _zoom > 1.01f ? $"zoom {_zoom:0.0}×" : "idle";
        }
    }

    private static float Wrap(float angle)
    {
        angle %= MathF.Tau;
        if (angle > MathF.PI)
            angle -= MathF.Tau;
        if (angle < -MathF.PI)
            angle += MathF.Tau;
        return angle;
    }

    /// <summary>
    /// Steers one number towards a goal without knowing which way it counts: steps for a few frames, then looks whether
    /// the distance to the goal shrank. If it grew, the direction is turned round (and the look after that is skipped,
    /// because what the screen shows runs a frame or two behind).
    /// </summary>
    private sealed class Seek
    {
        private float _sign = 1f;
        private float _from = float.NaN;
        private int _frames;
        private bool _flipped;

        public void Restart()
        {
            _from = float.NaN;
            _frames = 0;
            _flipped = false;
        }

        public void Reverse()
        {
            Restart();
            _sign = -_sign;
        }

        public float Step(float error, float gain, float max)
        {
            if (float.IsNaN(_from))
                _from = MathF.Abs(error);
            if (++_frames >= 6)
            {
                var size = MathF.Abs(error);
                if (!_flipped && size > _from + 0.004f)
                {
                    _sign = -_sign;
                    _flipped = true;
                }
                else
                    _flipped = false;

                _from = size;
                _frames = 0;
            }

            return _sign * Math.Clamp(error * gain, -max, max);
        }
    }

    public void Dispose()
        => End();
}
