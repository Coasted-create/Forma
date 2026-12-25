// Modified for Forma, based on Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using GameCamera = FFXIVClientStructs.FFXIV.Client.Game.Camera;
using CameraMode = FFXIVClientStructs.FFXIV.Client.Game.CameraControlMode;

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

    internal readonly record struct BodyFrame(float Top, float Bottom, float ScreenHeight, float ScreenWidth = 0,
        float EyeX = .5f);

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
        Func<BodyFrame?>? measure = null, Func<bool>? framed = null, PortraitGuide? portrait = null,
        Func<CharacterCrop?>? bounds = null)
    {
        if (Turning || Centring || !enabled() || !float.IsFinite(target)) return null;
        if (portrait != null && (measure == null || framed == null)) return null;
        var cam = Camera();
        if (cam == null || (_on && _owner != (nint)cam) ||
            !float.IsFinite(cam->DirH + cam->DirV + cam->Distance + cam->MinFoV + cam->MaxFoV + cam->FoV + cam->TiltOffset) ||
            !(cam->Distance > .1f) || !(cam->FoV > 0 && cam->FoV <= cam->MaxFoV && cam->MaxFoV < MathF.PI) ||
            cam->MinFoV > cam->FoV || (measure != null && measure() == null)) return null;
        return new Inspection(this, (nint)cam, target, direction, enabled, measure, framed, portrait, bounds,
            new(cam->DirH, cam->DirV, cam->Distance, cam->TiltOffset, cam->MinFoV, cam->FoV, _zoom));
    }

    private sealed class Inspection(FocusCamera camera, nint owner, float target, Func<Vector3?> direction,
        Func<bool> enabled, Func<BodyFrame?>? measure, Func<bool>? framed, PortraitGuide? portrait,
        Func<CharacterCrop?>? bounds, View original) : IViewTurn
    {
        private readonly Seek _tiltSeek = new();
        private readonly long _deadline = Environment.TickCount64 + 7500;
        private int _stable, _wait;
        private float _beforeStep, _requested;
        private float _progress;
        // A live third-person camera may return toward its resting yaw by
        // exactly 4.5 degrees per frame. Learn this only from our own probe.
        private const float ReturnStep = MathF.PI / 40;
        private bool _recentres, _fixedTilt;
        private float _expectedYaw;
        private int _responseFrames, _sign;
        private bool _fitting;
        private bool _triedReference, _matching, _reversedAtLimit;
        private float _portraitGoal;
        public string Failure { get; private set; } = "The character could not be framed.";
        private int _missingRay, _missingFrame, _invalidCropFrames;
        private bool Fail(string reason)
        {
            Failure = reason;
            return false;
        }
        private bool _ended, _moved;
        private float _last = original.Horizontal;
        private float? _lens, _minimum, _tilt, _distance;
        private bool _zoomTried;
        private (float Lens, float Minimum)? _beforeZoom;
        private CharacterCrop? _lastProjection;
        private float _startingSpan;
        private int _zoomFrames;
        private int _centrePass;
        private float _priorOffset, _priorTilt;
        public bool Ready => !_ended && _stable >= 3;

        private bool StillOurs(GameCamera* cam) => cam != null && (nint)cam == owner &&
            (MathF.Abs(Wrap(cam->DirH - _last)) < .012f ||
             (_recentres && MathF.Abs(Wrap(cam->DirH - _expectedYaw)) < .001f));

        private static bool Following(GameCamera* cam) => cam->IsEventCameraAutoControl ||
            cam->ControlMode is CameraMode.LockonFirstPerson or CameraMode.LockonThirdPerson or CameraMode.LockonUnk6;

        private void SetYaw(GameCamera* cam, float desired)
        {
            _expectedYaw = Wrap(desired);
            float delta = Wrap(_expectedYaw - original.Horizontal);
            float bias = _recentres && MathF.Abs(delta) > .001f ? MathF.CopySign(ReturnStep, delta) : 0;
            cam->DirH = _last = Wrap(_expectedYaw + bias);
        }

        public bool Tick()
        {
            if (_ended || !enabled()) return Fail("Camera access or the active local character changed.");
            if (!Ready && Environment.TickCount64 >= _deadline)
            {
                Failure = _fitting && portrait != null ? "The face could not be framed. Check the camera and face landmarks."
                    : _fitting ? "The character could not be framed. Leave space around the feet and head."
                    : "The camera could not reach the requested angle.";
                return false;
            }
            var cam = camera.Camera();
            if (cam == null || (nint)cam != owner) return Fail("The active game camera changed.");
            if (Following(cam)) return Fail("End target lock or automatic event camera control before requesting an angle.");
            if (_recentres && MathF.Abs(Wrap(cam->DirH - _expectedYaw)) > .001f)
                return Fail(FormattableString.Invariant($"Camera recentering changed by {Wrap(cam->DirH - _expectedYaw):F4} rad. Check camera controls."));
            if (!_recentres && _sign == 0 && _requested != 0 && _responseFrames == 0 &&
                MathF.Abs(Wrap(_last - cam->DirH) - MathF.CopySign(ReturnStep, _requested)) < .0002f)
            {
                _recentres = true;
                _expectedYaw = cam->DirH;
            }
            if (!StillOurs(cam))
            {
                // Some camera updates apply a step over several draws. Accept
                // only forward progress inside our outstanding signed arc.
                // Do not write again while the camera is catching up.
                float travel = Wrap(cam->DirH - (_last - _requested)) * Math.Sign(_requested);
                if (_requested == 0 || !float.IsFinite(travel) || travel < _progress - .001f ||
                    travel > MathF.Abs(_requested))
                    return Fail(FormattableString.Invariant($"Camera yaw changed outside Forma's turn. Expected step {_requested:F4}, deviation {Wrap(cam->DirH - _last):F4} rad."));
                _progress = Math.Max(_progress, travel);
                if (++_responseFrames >= 15)
                    return Fail(FormattableString.Invariant($"Camera yaw stalled. Applied {_progress:F4} of {MathF.Abs(_requested):F4} rad. Check camera lock or auto-follow."));
                return true;
            }
            if (!float.IsFinite(cam->Distance) || cam->Distance <= .1f ||
                ((_distance.HasValue || portrait != null) && MathF.Abs(cam->Distance - (_distance ?? original.Distance)) > .01f))
                return Fail("Camera distance changed during automatic framing.");
            if (_beforeZoom is { } before && cam->FoV == before.Lens && !Ready)
                UndoCropZoom(cam, before);
            if (portrait != null)
            {
                if (!float.IsFinite(cam->FoV + cam->TiltOffset + cam->DirV)) return Fail("Invalid camera lens or pitch.");
                if (MathF.Abs(cam->DirV - original.Vertical) > .01f) return Fail("Camera pitch changed during face framing.");
                if (MathF.Abs(cam->FoV - (_lens ?? original.FieldOfView)) > .002f)
                    return Fail("Camera field of view changed during face framing. Check camera zoom overrides.");
                if (MathF.Abs(cam->TiltOffset - (_tilt ?? original.Tilt)) > .002f)
                {
                    if (Ready || !_tilt.HasValue || MathF.Abs(cam->TiltOffset - original.Tilt) > .0001f)
                        return Fail("Camera tilt changed during face framing. Check camera tilt overrides.");
                    // The client reset our tilt probe. Use only a verified
                    // projected crop, without trying to set the tilt again.
                    _fixedTilt = true;
                    _tilt = null;
                    _matching = false;
                    _wait = 2;
                    _stable = 0;
                }
            }
            float yaw = cam->DirH;
            var projection = direction();
            if (_recentres) SetYaw(cam, yaw);
            if (projection is not { } ray || !float.IsFinite(ray.LengthSquared()) ||
                ray.X * ray.X + ray.Z * ray.Z < .05f)
            {
                if (Ready || portrait == null || ++_missingRay > 4) return Fail("Camera direction unavailable. Try a more level view.");
                _stable = 0;
                return true;
            }
            _missingRay = 0;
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
                        !float.IsFinite(frame.Top + frame.Bottom + frame.ScreenHeight))
                    {
                        if (portrait == null || ++_missingFrame > 4) return Fail("Lost the projected character landmarks during framing.");
                        _stable = 0;
                        return true;
                    }
                    _missingFrame = 0;
                    float span = frame.Bottom - frame.Top;
                    if (bounds != null)
                    {
                        var crop = bounds();
                        if (!_zoomTried && portrait != null && CentrePortrait(cam, crop)) return true;
                        if (!_zoomTried && (crop.HasValue || portrait != null))
                        {
                            _zoomTried = true;
                            float scale = crop.HasValue ? CropZoom(crop.Value, portrait != null) : EyeZoom(frame);
                            if (scale > 1.06f)
                            {
                                var prior = (FoV: cam->FoV, Minimum: cam->MinFoV);
                                float next = MathF.Max(.05f, 2 * MathF.Atan(MathF.Tan(cam->FoV * .5f) / scale));
                                if (next < cam->FoV - .001f)
                                {
                                    if (next < cam->MinFoV) _minimum = cam->MinFoV = next;
                                    _lens = cam->FoV = next;
                                    _beforeZoom = prior;
                                    _stable = 0;
                                    _triedReference = portrait != null;
                                    _startingSpan = span;
                                    return true;
                                }
                            }
                        }
                        else if (_zoomTried)
                        {
                            // Lens fields change immediately, the render projection may
                            // interpolate. Count the same three stable frames only once
                            // the actual projection settles. Camera collision can
                            // change apparent size independently of optical zoom.
                            ++_zoomFrames;
                            if (_beforeZoom is { } saved && !crop.HasValue && _zoomFrames > 24)
                            {
                                UndoCropZoom(cam, saved);
                                return true;
                            }
                            if ((_beforeZoom.HasValue && (!crop.HasValue || (_zoomFrames < 15 && span < _startingSpan * 1.04f))) ||
                                (!_beforeZoom.HasValue && !crop.HasValue && _zoomFrames < 15))
                            {
                                _stable = 0;
                                return true;
                            }
                            if (crop.HasValue && _lastProjection is { } priorCrop)
                            {
                                var size = priorCrop.Uv1 - priorCrop.Uv0;
                                if (((crop.Value.Uv0 - priorCrop.Uv0) / size).LengthSquared() > .000036f ||
                                    ((crop.Value.Uv1 - priorCrop.Uv1) / size).LengthSquared() > .000036f)
                                    _stable = 0;
                            }
                            _lastProjection = crop;
                        }
                    }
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
                    float goal = bounds != null ? .735f : Math.Clamp(540 / frame.ScreenHeight, .62f, .69f);
                    if (framed != null && span > .48f && (span > goal + .065f || frame.Top < .09f || frame.Bottom > .93f)
                        && Fit(cam, MathF.Max(1.06f, span / goal)))
                    {
                        _wait = Math.Max(3, _wait);
                        return true;
                    }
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
                        if (span > .44f && BackOut(cam, 1.06f)) return true;
                        Failure = "The projected body is clipped or landmarks are unavailable. Check the framing outline.";
                        return false;
                    }
                }
                _stable++;
                return true;
            }
            if (Ready) return Fail("The projected camera angle shifted during capture.");
            _stable = 0;
            _moved = true;
            _fitting = false;
            _beforeStep = measured;
            _responseFrames = 0;
            _progress = 0;
            _requested = _sign == 0 ? MathF.CopySign(.15f, error) : Math.Clamp(_sign * error * .92f, -.34f, .34f);
            SetYaw(cam, yaw + _requested);
            return true;
        }

        // Measure the actual vertical response before zooming. A face near
        // the edge otherwise gets only a small fraction of the available pixels.
        private bool CentrePortrait(GameCamera* cam, CharacterCrop? crop)
        {
            if (_fixedTilt || _centrePass > 4) return false;
            float offset = crop is { } box ? (box.Uv0.Y + box.Uv1.Y - 1) * .5f : float.NaN;
            if (_centrePass == 0 && (!float.IsFinite(offset) || MathF.Abs(offset) < .035f ||
                MathF.Abs(original.Tilt) > .6f)) return false;
            if (MathF.Abs(offset) < .018f) return false;
            float tilt = cam->TiltOffset;
            float next;
            if (_centrePass == 0)
            {
                float probe = MathF.CopySign(.025f, offset);
                next = MathF.Abs(tilt + probe) <= .6f ? tilt + probe : tilt - probe;
            }
            else
            {
                float slope = (offset - _priorOffset) / (tilt - _priorTilt);
                if (_centrePass == 4 || !float.IsFinite(slope) || MathF.Abs(slope) < .08f ||
                    (_centrePass > 1 && MathF.Abs(offset) >= MathF.Abs(_priorOffset)))
                {
                    // Projection unavailable or locked. Return to the known
                    // framing and let ordinary bounded optical zoom proceed.
                    _centrePass = 5;
                    _tilt = cam->TiltOffset = original.Tilt;
                    _wait = 3;
                    return true;
                }
                next = Math.Clamp(tilt - offset / slope, -.6f, .6f);
                if (MathF.Abs(next - tilt) < .001f) return false;
            }
            _priorOffset = offset;
            _priorTilt = tilt;
            _tilt = cam->TiltOffset = next;
            _centrePass++;
            _wait = 3;
            return true;
        }

        private void UndoCropZoom(GameCamera* cam, (float Lens, float Minimum) saved)
        {
            if (_minimum == cam->MinFoV) cam->MinFoV = saved.Minimum;
            if (_lens == cam->FoV) cam->FoV = saved.Lens;
            _lens = saved.Lens;
            _beforeZoom = null;
            _lastProjection = null;
            _zoomFrames = 0;
            _stable = 0;
            _wait = 2;
        }

        private bool FitPortrait(GameCamera* cam, BodyFrame frame, float span, PortraitGuide guide)
        {
            _fitting = true;
            if (span is < .001f or > 5 || !float.IsFinite(frame.ScreenWidth) || frame.ScreenWidth <= 0 ||
                !float.IsFinite(cam->MaxFoV + cam->MinFoV) || cam->MaxFoV is < .05f or >= MathF.PI)
                return Fail("Invalid projected face size or camera lens limits.");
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
            // A well-resolved, verified face can be cropped directly after yaw.
            // Avoid touching tilt and zoom just to centre it in the viewport.
            bool nativePortrait = _fixedTilt || _recentres || _zoomTried ||
                (guide.Feature == null && !_matching && _lens == null && _tilt == null &&
                _distance == null && MathF.Abs(off) < .14f && span * frame.ScreenHeight >= 140);
            if (valid && (nativePortrait || (_matching && MathF.Abs(off) < .14f) ||
                (MathF.Abs(off) < .035f && MathF.Abs(span - _portraitGoal) < .018f)))
            {
                if (++_stable >= 3) guide.Settled = current;
                return true;
            }
            _matching = false;
            _stable = 0;
            if (_fixedTilt || _recentres || _zoomTried)
            {
                // Allow the projection to settle after a turn. A small or
                // clipped face still needs the operator to improve framing.
                if (++_invalidCropFrames <= 5) return true;
                return Fail("Automatic zoom could not verify the face at this angle.");
            }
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
                if (MathF.Abs(off) > .15f) return Fail("Camera tilt limit reached. Aim closer to eye level.");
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

    // At full-body distances a face may be below the 32-pixel validation
    // threshold. Steer from the eye ruler only. It never authorizes a readback.
    internal static float EyeZoom(BodyFrame frame)
    {
        float span = frame.Bottom - frame.Top;
        if (!(span > 0 && frame.ScreenWidth > 0 && frame.ScreenHeight > 0)) return 1;
        float y = (frame.Top + frame.Bottom) * .5f;
        float horizontal = MathF.Abs(frame.EyeX - .5f) + 1.4f * span * frame.ScreenHeight / frame.ScreenWidth;
        float vertical = MathF.Max(.5f - y + 1.15f * span, y - .5f + 1.9f * span);
        float zoom = .46f / MathF.Max(vertical, horizontal);
        return float.IsFinite(zoom) ? Math.Clamp(zoom, 1, 8) : 1;
    }

    // Predict the effect of optical zoom around the viewport centre. Preserve
    // margins on all sides and stay below the validated crop area budget.
    internal static float CropZoom(CharacterCrop crop, bool face)
    {
        var size = crop.Uv1 - crop.Uv0;
        var edge = Vector2.Max(Vector2.Abs(crop.Uv0 - new Vector2(.5f)), Vector2.Abs(crop.Uv1 - new Vector2(.5f)));
        var maxSide = (size * crop.ViewportSize);
        float factor = MathF.Min(.46f / MathF.Max(edge.X, edge.Y), MathF.Sqrt(.35f / (size.X * size.Y)));
        factor = MathF.Min(factor, 1536f / MathF.Max(maxSide.X, maxSide.Y));
        return float.IsFinite(factor) ? Math.Clamp(factor, 1, face ? 12 : 2) : 1;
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
