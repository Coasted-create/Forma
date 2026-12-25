using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Forma;
using Forma.Model;
using GameCamera = FFXIVClientStructs.FFXIV.Client.Game.Camera;

/// <summary>Camera memory lives on this test's stack. The studio renders a synthetic skin patch.</summary>
internal static class CameraTests
{
    internal static unsafe void Run(Action<string, bool> check, string root)
    {
        var host = new PluginSmokeTests.Host(Path.Combine(root, "camera"));
        var centred = new CharacterCrop(1, new(.46f,.42f), new(.54f,.58f)){ViewportSize = new(1920,1080)};
        check("camera: optical zoom uses available face area", FocusCamera.CropZoom(centred,true) > 4);
        check("camera: off-centre zoom preserves margins", FocusCamera.CropZoom(centred with { Uv0 = new(.46f,.04f) }, true) <= 1.001f);
        var state = default(GameCamera);
        state.DirH = .32f;
        state.DirV = -.04f;
        state.Distance = 3;
        state.MinFoV = .45f;
        state.MaxFoV = 1.2f;
        state.FoV = .85f;
        state.TiltOffset = .02f;
        nint owner = (nint)(&state);
        nint current = owner;
        using var cam = new FocusCamera((IPluginLog)host.Get(typeof(IPluginLog)), _ => current);
        check("camera: empty bookmark does not acquire a camera", !cam.RecallView() && !cam.On);
        cam.Begin();
        float zoom = cam.FitZoom(100, 200, 2.4f);
        cam.Zoom = zoom;
        cam.Update(null, null);
        check("camera: projected eye spacing doubles for requested framing",
            MathF.Abs(MathF.Tan(.85f / 2) / MathF.Tan(state.FoV / 2) - 2) < .001f);
        check("camera: fitting twice at the same target keeps magnification",
            MathF.Abs(cam.FitZoom(200, 200, 2.4f) - zoom) < .001f);
        check("camera: invalid, distant and oversized measurements are bounded",
            cam.FitZoom(float.NaN, 100, 2.4f) == 2.4f && cam.FitZoom(10, 0, 3f) == 3 &&
            cam.FitZoom(1, 2000, 2.4f) == 8 && cam.FitZoom(2000, 1, 2.4f) == 1);
        cam.Zoom = 1.6f;
        cam.Update(null, null);
        bool mild = state.MinFoV == .45f && MathF.Abs(state.FoV - .75f) < .00001f;
        cam.Zoom = 1;
        cam.Update(null, null);
        check("camera: 1x restores exact original FoV after mild zoom", mild && state.FoV == .85f);
        cam.Zoom = 6;
        cam.Update(null, null);
        state.DirH = .6f;
        state.DirV = -.2f;
        state.Distance = 4;
        state.TiltOffset = .25f;
        cam.RememberView();
        cam.Zoom = 1;
        cam.TurnTo(1, 0);
        cam.Centre();
        cam.Update(Vector3.UnitX, .7f);
        state.Distance = 6;
        state.TiltOffset = -.1f;
        var other = default(GameCamera);
        current = (nint)(&other);
        check("camera: bookmark cannot write a replacement camera", !cam.RecallView() && other.Distance == 0 && other.FoV == 0);
        current = owner;
        check("camera: recall cancels steering and restores the saved view",
            cam.RecallView() && cam.HasSavedView && !cam.Turning && !cam.Centring && cam.Zoom == 6 &&
            state.DirH == .6f && state.DirV == -.2f && state.Distance == 4 && state.TiltOffset == .25f &&
            MathF.Abs(state.MinFoV - .2f) < .00001f && state.FoV == state.MinFoV);
        cam.TurnTo(float.PositiveInfinity, 0);
        cam.Centre();
        cam.Update(new Vector3(float.NaN), float.NaN);
        check("camera: invalid projection cannot corrupt steering", !cam.Turning && state.DirH == .6f && state.TiltOffset == .25f);
        cam.End();
        check("camera: reset clears bookmark and restores the pre-editor camera", !cam.HasSavedView &&
            !cam.RecallView() && state.DirH == .32f && state.DirV == -.04f && state.TiltOffset == .02f &&
            state.Distance == 3 && state.MinFoV == .45f && state.MaxFoV == 1.2f && state.FoV == .85f);

        var directions = new[] { "front", "frontleft", "left", "backleft", "back", "backright", "right", "frontright" };
        var normal = state.DirH;
        bool external = false;
        using var inspection = new FocusCamera((IPluginLog)host.Get(typeof(IPluginLog)), _ => current)
            { ExternalCamera = () => external };
        foreach (var sign in new[] { -1, 1 })
        {
            bool good = true;
            foreach (var name in directions)
            {
                good &= ViewAngles.TryGet(name, out float target);
                Vector3? Direction()
                {
                    float measured = ((GameCamera*)owner)->DirH * sign;
                    return new Vector3(-MathF.Sin(measured), 0, -MathF.Cos(measured));
                }
                using (var turn = inspection.Inspect(target, Direction, () => true)!)
                {
                    for (int i = 0; i < 95 && !turn.Ready; i++) good &= turn.Tick();
                    good &= turn.Ready && Math.Abs(MathF.IEEERemainder(sign * state.DirH - target, MathF.Tau)) < .035f;
                }
                good &= state.DirH == normal && state.DirV == -.04f && state.Distance == 3 &&
                        state.FoV == .85f && state.TiltOffset == .02f && !inspection.On;
            }
            check($"camera: eight body views converge and restore without changing the lens ({sign})", good);
        }
        // Start exactly opposite the requested view. Across the ±π seam an
        // incorrect step can appear to reduce the absolute error in either direction.
        state.DirH = 0;
        foreach (int sign in new[] { -1, 1 })
        foreach (int delay in new[] { 0, 1, 2 })
        {
            var history = new Queue<float>(Enumerable.Repeat(0f, delay));
            float measured = 0;
            Vector3? Direction() => new Vector3(-MathF.Sin(measured), 0, -MathF.Cos(measured));
            using (var turn = inspection.Inspect(MathF.PI, Direction, () => true)!)
            {
                bool running = true;
                int steady = 0;
                for (int i = 0; i < 160 && running && steady < delay + 3; i++)
                {
                    // Shift once per rendered frame, even if the controller samples twice.
                    history.Enqueue(sign * state.DirH);
                    measured = history.Dequeue();
                    running = turn.Tick();
                    if (turn.Ready) steady++;
                    else steady = 0;
                }
                check($"camera: steady half turn across wrap (sign {sign}, delay {delay})",
                    running && steady >= delay + 3 && MathF.Abs(MathF.Abs(measured) - MathF.PI) < .055f &&
                    MathF.Abs(MathF.Abs(state.DirH) - MathF.PI) < .055f);
            }
            check($"camera: half turn restores starting yaw (sign {sign}, delay {delay})", state.DirH == 0);
        }
        using (var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true)!)
        {
            bool still = true;
            for (int i = 0; i < 12 && !turn.Ready; i++) still &= turn.Tick() && state.DirH == 0;
            check("camera: matching yaw needs no movement", still && turn.Ready);
        }
        using (var turn = inspection.Inspect(MathF.PI / 2, () => -Vector3.UnitZ, () => true)!)
        {
            bool running = true;
            for (int i = 0; i < 160 && running && !turn.Ready; i++) running = turn.Tick();
            check("camera: stationary projection cannot confirm a quarter turn", !turn.Ready);
        }
        check("camera: stationary projection restores starting yaw", state.DirH == 0);
        state.DirH = normal;
        bool allowed = true;
        using (var turn = inspection.Inspect(1, () => -Vector3.UnitZ, () => allowed)!)
        {
            turn.Tick();
            allowed = false;
            check("camera: permission loss stops the turn", !turn.Tick());
        }
        check("camera: interrupted turn returns to starting angle", state.DirH == normal);
        foreach (float step in new[] { -.15f, .15f })
        {
            Vector3? Axis()
            {
                var yaw = ((GameCamera*)owner)->DirH;
                return new(-MathF.Sin(yaw), 0, -MathF.Cos(yaw));
            }
            using (var turn = inspection.Inspect(normal + step, Axis, () => true)!)
            {
                bool ok = turn.Tick();
                float goal = state.DirH;
                state.DirH = normal + step / 2;
                ok &= turn.Tick() && state.DirH == normal + step / 2 && !turn.Ready;
                state.DirH = goal;
                check($"camera: wait for signed yaw step {step}", ok && turn.Tick() && turn.Tick() && turn.Tick() && turn.Ready);
            }
            check($"camera: restore after delayed yaw {step}", state.DirH == normal);
        }
        using (var turn = inspection.Inspect(normal + .09f, () => -Vector3.UnitZ, () => true)!)
        {
            turn.Tick();
            state.DirH = normal;
            bool running = true;
            for (int i = 0; i < 16 && running; ++i) running = turn.Tick();
            check("camera: rejected yaw stops without fighting a lock", !running && turn.Failure.Contains("stalled") && state.DirH == normal);
        }
        using (var turn = inspection.Inspect(1, () => -Vector3.UnitZ, () => true)!)
        {
            turn.Tick();
            state.DirH = -.5f;
            check("camera: manual input takes precedence", !turn.Tick());
        }
        check("camera: restore never overrides a manual change", state.DirH == -.5f);
        using (var turn = inspection.Inspect(1, () => -Vector3.UnitZ, () => true)!)
        {
            turn.Tick();
            current = (nint)(&other);
            check("camera: owner change stops a request", !turn.Tick());
        }
        check("camera: restore never targets a replacement camera", other.DirH == 0);
        current = owner;
        external = true;
        inspection.Begin();
        check("camera: external freecam blocks focus and chat movement", !inspection.On &&
            inspection.Inspect(1, () => -Vector3.UnitZ, () => true) == null);
        external = false;
        state.DirH = normal;
        state.MaxDistance = 10;
        foreach (float initialSpan in new[] { .12f, .52f, 1.6f, 3f })
        {
            FocusCamera.BodyFrame? Measure()
            {
                var c = (GameCamera*)owner;
                float span = initialSpan * MathF.Tan(.85f / 2) / MathF.Tan(c->FoV / 2) * (3 / c->Distance);
                float mid = .65f - (c->TiltOffset - .02f) / c->FoV;
                return new(mid - span / 2, mid + span / 2, 1080);
            }
            using (var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true, Measure)!)
            {
                for (int i = 0; i < 80 && !turn.Ready; i++)
                    if (!turn.Tick()) break;
                var frame = Measure()!.Value;
                check($"camera: fits span {initialSpan} before capture", turn.Ready && frame.Top > .08f &&
                    frame.Bottom < .93f && state.Distance <= state.MaxDistance && state.FoV <= state.MaxFoV);
            }
            check($"camera: restores lens tilt and distance after span {initialSpan}", state.FoV == .85f &&
                state.MinFoV == .45f && state.TiltOffset == .02f && state.Distance == 3 && state.DirH == normal);
        }
        foreach (bool valid in new[] { true, false })
        {
            using (var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true,
                () => new(.265f, .755f, 1080), framed: () => valid)!)
            {
                for (int i = 0; i < 90 && !turn.Ready; i++)
                    if (!turn.Tick()) break;
                check($"camera: outside ideal span, accept only a verified body crop (valid {valid})",
                    turn.Ready == valid);
            }
            check($"camera: nonideal crop restores camera (valid {valid})", state.FoV == .85f &&
                state.MinFoV == .45f && state.TiltOffset == .02f && state.Distance == 3 && state.DirH == normal);
        }
        using (var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true, () => new(.45f, .55f, 1080))!)
        {
            turn.Tick();
            state.FoV = .8f;
        }
        check("camera: cancel respects manual zoom and restores original lens limits",
            state.FoV == .8f && state.MinFoV == .45f);
        check("camera: no fit when projected joints are unavailable",
            inspection.Inspect(0, () => -Vector3.UnitZ, () => true, () => null) == null);

        state.FoV = .85f;
        {
            float rendered = 1;
            FocusCamera.BodyFrame? FaceSize() => new(.5f - .02f * rendered, .5f + .02f * rendered, 1080, 1920);
            using var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true, FaceSize,
                () => true, new(null,null), () => centred)!;
            bool running = turn.Tick();
            for (int i = 0; i < 8; i++) running &= turn.Tick() && !turn.Ready;
            rendered = MathF.Tan(.85f / 2) / MathF.Tan(state.FoV / 2);
            check("portrait: delayed zoom waits for actual projection then holds three frames",
                running && rendered > 4 && turn.Tick() && turn.Tick() && !turn.Ready && turn.Tick() && turn.Ready);
        }
        check("portrait: optical zoom restores initial lens and limits", state.FoV == .85f && state.MinFoV == .45f);
        foreach (float response in new[] { -.85f, .85f, 0f })
        {
            float startTilt = state.TiltOffset;
            float ScaleHD() => MathF.Tan(.85f / 2) / MathF.Tan(((GameCamera*)owner)->FoV / 2);
            CharacterCrop? BoundsHD()
            {
                var middle = new Vector2(.5f, .5f + ScaleHD() * (-.14f + response * (((GameCamera*)owner)->TiltOffset - startTilt)));
                var half = new Vector2(71f / 2560, 82f / 1440) * ScaleHD();
                return centred with { Uv0 = middle - half, Uv1 = middle + half, ViewportSize = new(2560,1440) };
            }
            using (var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true,
                () => new(.5f - .02f * ScaleHD(), .5f + .02f * ScaleHD(), 1440, 2560),
                () => true, new(null,null), BoundsHD)!)
            {
                for (int i = 0; i < 50 && !turn.Ready && turn.Tick(); i++) { }
                var box = BoundsHD()!.Value;
                check($"portrait: use available optical detail with tilt response {response}", turn.Ready &&
                    box.Uv0.Y > .02f && box.Uv1.Y < .98f && 164 * ScaleHD() > (response == 0 ? 340 : 1100));
            }
            check($"portrait: restore high resolution view {response}", state.FoV == .85f && state.TiltOffset == startTilt);
        }
        foreach (bool hasLandmarks in new[] { true, false })
        {
            float Scale() => MathF.Tan(.85f / 2) / MathF.Tan(((GameCamera*)owner)->FoV / 2);
            FocusCamera.BodyFrame? Distant() => new(.5f - .009f * Scale(), .5f + .009f * Scale(), 1080, 1920);
            bool Verified() => hasLandmarks && Scale() > 2;
            using (var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true, Distant,
                Verified, new(null,null), () => Verified() ? centred : null)!)
            {
                bool running = turn.Tick();
                bool magnified = Scale() > 2 && !turn.Ready;
                for (int i = 0; i < 80 && running && !turn.Ready; i++) running = turn.Tick();
                check($"portrait: distant eye ruler steers without bypassing validation ({hasLandmarks})",
                    magnified && turn.Ready == hasLandmarks && running == hasLandmarks);
            }
            check($"portrait: distance fallback restores lens ({hasLandmarks})",
                state.FoV == .85f && state.MinFoV == .45f);
        }
        foreach (var sign in new[] { -1, 1 })
        foreach (var initial in new[] { .012f, .065f, .32f })
        {
            FocusCamera.BodyFrame? MeasurePortrait()
            {
                var c = (GameCamera*)owner;
                float span = initial * MathF.Tan(.85f / 2) / MathF.Tan(c->FoV / 2) * (3 / c->Distance);
                float mid = .445f + (.13f + sign * (c->TiltOffset - .02f)) / c->FoV;
                return new(mid - span / 2, mid + span / 2, 1080, 1920);
            }
            bool Verified()
            {
                var f = MeasurePortrait()!.Value;
                float span = f.Bottom - f.Top;
                return span > .06f && f.Top > .09f && f.Bottom < .84f;
            }
            var guide = new FocusCamera.PortraitGuide("eyes", null);
            bool Steady(FocusCamera.PortraitGuide g)
            {
                using var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true, MeasurePortrait, Verified, g)!;
                for (int i = 0; i < 145 && !turn.Ready; i++)
                    if (!turn.Tick()) return false;
                return turn.Ready && Verified() && g.Settled is { } lens &&
                    lens.Distance >= 1.8f && lens.FieldOfView >= .05f;
            }
            check($"portrait: frame a close-up and restore settings (span {initial}, tilt {sign})",
                Steady(guide) && state.DirH == normal && state.DirV == -.04f && state.Distance == 3 &&
                state.MinFoV == .45f && state.FoV == .85f && state.TiltOffset == .02f);
            var replay = new FocusCamera.PortraitGuide("eyes", guide.Settled);
            check($"portrait: a second capture repeats framing (span {initial}, tilt {sign})",
                Steady(replay) && replay.Matched && state.FoV == .85f && state.MinFoV == .45f &&
                state.TiltOffset == .02f && state.Distance == 3);
        }
        foreach (var sign in new[] { -1, 1 })
        foreach (var delay in new[] { 1, 2, 3 })
        {
            var history = new Queue<(float Tilt, float Fov)>(Enumerable.Repeat((state.TiltOffset, state.FoV), delay));
            float tilt = state.TiltOffset, fov = state.FoV;
            FocusCamera.BodyFrame? MeasurePortrait()
            {
                var span = .037f * MathF.Tan(.85f / 2) / MathF.Tan(fov / 2);
                var mid = .445f + (.22f + sign * (tilt - .02f)) / fov;
                return new(mid - span / 2, mid + span / 2, 1080, 1920);
            }
            bool Verified()
            {
                var f = MeasurePortrait()!.Value;
                return f.Bottom - f.Top > .08f && f.Top > .085f && f.Bottom < .84f;
            }
            using (var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true,
                MeasurePortrait, Verified, new(null, null))!)
            {
                for (int i = 0; i < 180 && !turn.Ready; i++)
                {
                    history.Enqueue((state.TiltOffset, state.FoV));
                    (tilt, fov) = history.Dequeue();
                    if (!turn.Tick()) break;
                }
                check($"portrait: delayed projection converges (sign {sign}, delay {delay})", turn.Ready && Verified());
            }
            check($"portrait: delayed projection restores camera (sign {sign}, delay {delay})",
                state.FoV == .85f && state.MinFoV == .45f && state.TiltOffset == .02f && state.Distance == 3);
        }
        foreach (var limit in new[] { -.6f, .6f })
        {
            state.TiltOffset = limit;
            FocusCamera.BodyFrame? MeasureAtLimit()
            {
                var c = (GameCamera*)owner;
                var y = .445f + (c->TiltOffset - limit * .6f) / c->FoV;
                return new(y - .11f, y + .11f, 1080, 1920);
            }
            using (var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true,
                MeasureAtLimit, () => true, new(null, null))!)
            {
                for (int i = 0; i < 80 && !turn.Ready; i++)
                    if (!turn.Tick()) break;
                check($"portrait: inward correction at tilt limit {limit}", turn.Ready && Math.Abs(state.TiltOffset) < .4f);
            }
            check($"portrait: returns to initial tilt limit {limit}", state.TiltOffset == limit);
        }
        state.TiltOffset = .02f;
        foreach (var name in directions.Where(ViewAngles.Face))
        foreach (var sign in new[] { -1, 1 })
        {
            ViewAngles.TryGet(name, out float target);
            Vector3? Axis()
            {
                var yaw = sign * ((GameCamera*)owner)->DirH;
                return new(-MathF.Sin(yaw), 0, -MathF.Cos(yaw));
            }
            using (var turn = inspection.Inspect(target, Axis, () => true,
                () => new(.23f,.27f,1080,1920), () => true, new(null,null))!)
            {
                bool ok = true;
                int held = 0;
                for (int i = 0; i < 80 && held < 6; i++)
                {
                    float diff = MathF.IEEERemainder(state.DirH - normal, MathF.Tau);
                    state.DirH -= Math.Clamp(diff, -MathF.PI / 40, MathF.PI / 40);
                    if (turn.Ready && Math.Abs(sign * state.DirH - target) < .035f) held++;
                    if (!turn.Tick()) { ok = false; break; }
                }
                check($"portrait: {name} holds against measured return step ({sign})", ok && held == 6 &&
                    state.FoV == .85f && state.TiltOffset == .02f);
            }
            check($"portrait: {name} restores recentering yaw ({sign})", state.DirH == normal);
        }
        state.ControlMode = FFXIVClientStructs.FFXIV.Client.Game.CameraControlMode.LockonThirdPerson;
        using (var turn = inspection.Inspect(1, () => -Vector3.UnitZ, () => true)!)
            check("camera: no writes against target lock", !turn.Tick() && state.DirH == normal);
        state.ControlMode = default;
        foreach (bool valid in new[] { true, false })
        {
            using var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true,
                () => new(.23f,.27f,1080,1920), () => valid, new(null,null))!;
            bool running = turn.Tick();
            state.TiltOffset = .02f;
            for (int i = 0; i < 15 && running && !turn.Ready; i++) running = turn.Tick();
            check($"portrait: reset tilt requires valid crop ({valid})", running == valid && turn.Ready == valid &&
                state.TiltOffset == .02f && state.FoV == .85f);
        }
        foreach (var name in directions.Where(ViewAngles.Face))
        {
            ViewAngles.TryGet(name, out float target);
            int rays = 0, frames = 0;
            Vector3? Axis()
            {
                if (++rays == 2) return null;
                var yaw = ((GameCamera*)owner)->DirH;
                return new(-MathF.Sin(yaw), 0, -MathF.Cos(yaw));
            }
            FocusCamera.BodyFrame? MeasureNative() => ++frames == 3 ? null : new(.27f, .43f, 1080, 1920);
            using (var turn = inspection.Inspect(target, Axis, () => true, MeasureNative, () => true, new(null, null))!)
            {
                for (int i = 0; i < 80 && !turn.Ready; i++) if (!turn.Tick()) break;
                check($"portrait: {name} recovers missing projections and preserves native lens",
                    turn.Ready && frames >= 6 && state.FoV == .85f && state.TiltOffset == .02f &&
                    MathF.Abs(MathF.IEEERemainder(state.DirH - target, MathF.Tau)) < .035f);
            }
            check($"portrait: {name} restores yaw", state.DirH == normal);
        }
        using (var turn = inspection.Inspect(0, () => null, () => true,
            () => new(.27f, .43f, 1080, 1920), () => true, new(null, null))!)
        {
            check("portrait: persistent projection loss fails closed", Enumerable.Range(0,4).All(_ => turn.Tick()) &&
                !turn.Tick() && !turn.Ready && turn.Failure.Contains("direction"));
        }
        var repeatGuide = new FocusCamera.PortraitGuide("lips", new(-.04f, 2.2f, .06f, .15f, 1920, 1080, 3));
        using (var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true,
            () => new(.34f, .55f, 1080, 1920), () => true, repeatGuide)!)
        {
            for (int i = 0; i < 12 && !turn.Ready; i++)
                if (!turn.Tick()) break;
            check("portrait: repeat includes an adjusted distance at the same starting view",
                turn.Ready && repeatGuide.Matched && state.Distance == 2.2f && state.FoV == .06f);
        }
        check("portrait: replay restores zoom, lens limits, tilt and distance", state.Distance == 3 &&
            state.FoV == .85f && state.MinFoV == .45f && state.TiltOffset == .02f);
        state.MinDistance = 2.5f;
        using (var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true,
            () => new(.34f, .55f, 1080, 1920), () => true, new("lips", repeatGuide.Settled))!)
        {
            check("portrait: repeat never reuses a distance forbidden by new limits",
                turn.Tick() && state.Distance == 3 && state.TiltOffset == .02f);
        }
        state.MinDistance = 0;
        using (var turn = inspection.Inspect(0, () => -Vector3.UnitZ, () => true,
            () => new(.40f, .49f, 1080, 1920), () => true, new(null, null))!)
        {
            turn.Tick();
            state.FoV = .8f;
            check("portrait: user zoom cancels an active close-up", !turn.Tick() && turn.Failure.Contains("field of view"));
        }
        check("portrait: user zoom survives camera return", state.FoV == .8f && state.MinFoV == .45f);

        var skin = new BenchMesh
        {
            Now = [new(-1, -1, 0), new(1, -1, 0), new(1, 1, 0), new(-1, 1, 0)],
            Normals = [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ],
            Triangles = [0, 1, 2, 0, 2, 3],
            BoneNames = ["j_f_hana_l", "j_f_hana_r", "j_kao"],
            Known = [true, true, true],
            Slots = 2,
            BoneIndices = [0, 2, 1, 2, 1, 2, 0, 2],
            Weights = [.3f, .7f, .3f, .7f, .3f, .7f, .3f, .7f]
        };
        var view = new BenchView();
        var parts = new List<(string Bone, float Weight)>();
        void Draw(StudioLighting lighting)
        {
            view.Lighting = lighting;
            view.Project([skin], Vector3.Zero, Quaternion.Identity, new(100, 100), 50, null, null,
                static _ => false, Vector3.UnitX, Vector3.UnitY);
        }
        Draw(StudioLighting.Soft);
        var soft = view.Colour[0];
        var positions = view.Screen.ToArray();
        Draw(StudioLighting.Side);
        check("studio: light angle changes shading without moving the surface",
            soft != view.Colour[0] && view.Screen.SequenceEqual(positions) && view.TriCount == 2);
        var plain = view.Colour.ToArray();
        void Highlight(float opacity)
        {
            view.HighlightOpacity = opacity;
            view.Project([skin], Vector3.Zero, Quaternion.Identity, new(100, 100), 50, "j_f_hana_l", "j_f_hana_r",
                static _ => true, Vector3.UnitX, Vector3.UnitY);
        }
        Highlight(0);
        bool hidden = plain.SequenceEqual(view.Colour);
        Highlight(.6f);
        check("studio: highlight opacity affects tint without changing the model",
            hidden && !plain.SequenceEqual(view.Colour) && view.Screen.SequenceEqual(positions));
        check("studio: preset lights are normalized with neutral backdrops and smooth fill",
            new[] { StudioLighting.Soft, StudioLighting.Side, StudioLighting.High }.All(rig =>
                MathF.Abs(rig.Key.LengthSquared() - 1f) < .00001f && rig.Background.X == rig.Background.Y &&
                rig.Background.Y == rig.Background.Z && rig.Shade(-1f) >= rig.Fill / 100f &&
                rig.Shade(-.01f) < rig.Shade(0) && rig.Shade(0) < rig.Shade(.01f) &&
                MathF.Abs(rig.Shade(1) - 1) < .00001f));
        view.PickParts(new(75, 100), parts);
        check("studio: grab interpolates both sides and excludes the stronger head support",
            parts.Count == 2 && parts[0].Bone == "j_f_hana_l" && MathF.Abs(parts[0].Weight - .225f) < .00001f &&
            parts[1].Bone == "j_f_hana_r" && MathF.Abs(parts[1].Weight - .075f) < .00001f);
        bool smooth = true;
        for (int x = 71; x < 130; ++x)
        {
            view.PickParts(new(x, 100), parts);
            float left = parts.FirstOrDefault(p => p.Bone == "j_f_hana_l").Weight;
            smooth &= parts.Count == 2 && MathF.Abs(left - .3f * (150 - x) / 100) < .00001f;
        }
        check("studio: weights are continuous across triangle boundaries", smooth);
        view.PickParts(new(145, 100), parts);
        check("studio: small contributions filtered only after interpolation", parts.Count == 1 && parts[0].Bone == "j_f_hana_r");
        view.PickParts(new(20, 20), parts);
        check("studio: off-model hover clears old targets", parts.Count == 0);
        FeatureHighlights(check);
    }

    private static void FeatureHighlights(Action<string, bool> check)
    {
        string[][] groups =
        [
            ["j_f_hana", "j_f_hana_l", "j_f_hana_r", "j_f_uhana", "j_f_memoto"],
            ["j_f_ulip_01_l", "j_f_ulip_02_r", "j_f_umlip_01_r", "j_f_uslip_l"],
            ["j_f_dlip_01_l", "j_f_dlip_02_r", "j_f_dmlip_01_r", "j_f_dslip_l"],
            ["j_f_mabup_01_l", "j_f_mabup_02out_l", "j_f_mabup_03in_l"],
            ["j_f_mabdn_01_l", "j_f_mabdn_02out_l", "j_f_mabdn_03in_l"],
            ["j_f_mabup_01_r", "j_f_mabup_02out_r", "j_f_mabup_03in_r"],
            ["j_f_mabdn_01_r", "j_f_mabdn_02out_r", "j_f_mabdn_03in_r"],
            ["j_f_mmayu_l", "j_f_miken_01_l"], ["j_f_mmayu_r", "j_f_miken_01_r"],
            ["j_f_hoho_l", "j_f_shoho_l"], ["j_f_hoho_r", "j_f_shoho_r"],
            ["j_kao"], ["j_kubi"], ["extra_l"], ["extra_r"]
        ];
        // Put the other members of each feature on a separate mesh that does
        // not contain the hovered bone. Each vertex is bound to one member.
        static BenchMesh Samples(string[] names) => new()
        {
            Now = new Vector3[names.Length],
            Normals = Enumerable.Repeat(Vector3.UnitZ, names.Length).ToArray(),
            BoneNames = names,
            Known = Enumerable.Repeat(true, names.Length).ToArray(),
            Slots = 1,
            BoneIndices = Enumerable.Range(0, names.Length).Select(i => (byte)i).ToArray(),
            Weights = Enumerable.Repeat(1f, names.Length).ToArray()
        };
        var first = Samples(groups.Select(g => g[0]).ToArray());
        var rest = Samples(groups.SelectMany(g => g.Skip(1)).ToArray());
        var names = first.BoneNames.Concat(rest.BoneNames).ToArray();
        var view = new BenchView();
        view.ProjectGeometry([first, rest], Vector3.Zero, Quaternion.Identity, Vector2.Zero, 1);
        uint[] Tint(string? hover, string? selected)
        {
            view.Shade(hover, selected, static _ => false, Vector3.UnitX, Vector3.UnitY);
            return view.Colour.ToArray();
        }
        var plain = Tint(null, null);
        foreach (var group in groups)
        {
            var hover = Tint(group[0], null);
            var held = Tint(null, group[^1]);
            check("studio: hover and selection cover only the feature of " + group[0],
                names.Select((name, i) => group.Contains(name)
                    ? hover[i] != plain[i] && held[i] != plain[i] && hover[i] != held[i]
                    : hover[i] == plain[i] && held[i] == plain[i]).All(x => x)
                && hover.SequenceEqual(Tint(group[^1], group[0])));
        }
        var split = Samples(["j_f_hana", "j_f_hana_r", "j_kao"]);
        split.Slots = 3;
        split.BoneIndices = [0,1,2, 0,1,2, 0,1,2];
        split.Weights = [.4f,0,.6f, .2f,.2f,.6f, 0,.4f,.6f];
        view.ProjectGeometry([split], Vector3.Zero, Quaternion.Identity, Vector2.Zero, 1);
        var before = split.Weights.ToArray();
        var tinted = Tint("j_f_uhana", null);
        check("studio: a split feature has even intensity with unchanged edit weights",
            tinted[0] == tinted[1] && tinted[1] == tinted[2] && tinted[0] != Tint(null, null)[0] &&
            before.SequenceEqual(split.Weights));
    }

    internal static unsafe void CheckStudioUi(Action<string, bool> check, Plugin plugin, SculptWindow window,
        nint[] atlas, int tw, int th, string? shots)
    {
        const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
        var bench = new Workbench(plugin);
        var studio = typeof(SculptWindow);
        var draw = studio.GetMethod("DrawWorkbench", priv)!;
        var view = (BenchView)studio.GetField("_benchView", priv)!.GetValue(window)!;
        var language = Loc.Language;
        var io = ImGui.GetIO();
        var initial = plugin.Sculptor.Document.Snapshot();
        // A rounded surface with a small central ridge exercises the light and
        // highlight gradients without requiring a live actor or game resources.
        const int n = 48;
        var mesh = new DecodedMesh
        {
            Positions = new float[(n + 1) * (n + 1) * 3],
            Normals = new float[(n + 1) * (n + 1) * 3],
            BoneNames = ["j_f_hana", "j_kao", "j_f_hana_l", "j_f_hana_r", "j_f_uhana"],
            BoneIndices = new byte[(n + 1) * (n + 1) * 2],
            Weights = new float[(n + 1) * (n + 1) * 2],
            Indices = new ushort[n * n * 6]
        };
        int j = 0;
        for (int y = 0; y <= n; y++)
        for (int x = 0; x <= n; x++)
        {
            int i = y * (n + 1) + x;
            float u = (x / (float)n - .5f) * 3.1f, v = (y / (float)n - .5f) * 3.1f;
            float w = MathF.Exp(-20 * u * u - 8 * v * v);
            mesh.Positions[3*i] = .092f * MathF.Sin(u) * MathF.Cos(v);
            mesh.Positions[3*i+1] = .126f * MathF.Sin(v);
            mesh.Positions[3*i+2] = .095f * MathF.Cos(u) * MathF.Cos(v) + .032f * w;
            mesh.Normals[3*i+2] = 1;
            mesh.BoneIndices[2*i] = (byte)(x < n/2 - 1 ? 2 : x > n/2 + 1 ? 3 : y > n/2 + 1 ? 4 : 0);
            mesh.BoneIndices[2*i+1] = 1;
            mesh.Weights[2*i] = w;
            mesh.Weights[2*i+1] = 1 - w;
            if (x == n || y == n) continue;
            foreach (int vertex in new[] { i, i+1, i+n+2, i, i+n+2, i+n+1 }) mesh.Indices[j++] = (ushort)vertex;
        }
        bench.Meshes.Add(Bench.Convert(mesh, "face")!);
        typeof(Workbench).GetField("_rest", priv)!.SetValue(bench, plugin.Sculptor.Rest.ToDictionary());
        typeof(Workbench).GetProperty("Ready")!.SetValue(bench, true);
        studio.GetField("_bench", priv)!.SetValue(window, bench);
        studio.GetField("_benchOpen", priv)!.SetValue(window, true);
        void Render(string? file = null)
        {
            ImGui.NewFrame();
            window.PreDraw();
            ImGui.SetNextWindowPos(new(8, 8));
            draw.Invoke(window, [plugin.Sculptor.Live, Theme.S]);
            window.PostDraw();
            ImGui.Render();
            if (shots != null && file != null)
                UiRenderer.Save(ImGui.GetDrawData().Handle, atlas, tw, th, Path.Combine(shots, file + ".png"));
        }
        void Click(float x, float y)
        {
            io.AddMousePosEvent(x, y);
            Render();
            io.AddMouseButtonEvent(0, true);
            Render();
            io.AddMouseButtonEvent(0, false);
            Render();
        }
        try
        {
            Loc.SetLanguage("en");
            io.DisplaySize = new(562, 638);
            io.AddMousePosEvent(5, 5);
            Render();
            Render("Studio-en");
            var originalColours = view.Colour.ToArray();
            int centre = (n+1)*(n+1)/2;
            io.AddMousePosEvent(view.Screen[centre].X, view.Screen[centre].Y);
            Render();
            check("studio UI: first hover frame lights bridge and both sides of the nose",
                new[] { centre, centre - 2, centre + 2, centre + 2 * (n + 1) }.All(v => originalColours[v] != view.Colour[v]));
            Render("Studio-hover");
            check("studio UI: smooth patch renders and centre selects the nose",
                view.TriCount == n * n * 2 && (string?)studio.GetField("_benchPick", priv)!.GetValue(window) == "j_f_hana");
            var fitted = view.Screen.ToArray();
            io.AddMouseWheelEvent(0, 1);
            Render();
            Render();
            bool zoomed = !view.Screen.SequenceEqual(fitted);
            Click(180, 63);
            check("studio UI: wheel zoom and Fit restore the original framing", zoomed && view.Screen.SequenceEqual(fitted));
            Click(224, 63);
            Render();
            Click(350, 90);
            bool side = view.Lighting == StudioLighting.Side;
            Click(344, 245);
            check("studio UI: light preset and background slider respond without moving the head",
                side && view.Lighting.Backdrop > 50 && view.Screen.SequenceEqual(fitted));
            Render("Studio-light");
            Click(5, 5);
            io.AddMousePosEvent(5, 5);
            Loc.SetLanguage("de");
            io.DisplaySize = new(370, 390);
            ImGui.SetWindowSize("###formabench", new Vector2(340, 360));
            Render();
            Render("Studio-de-compact");
            check("studio UI: compact view refits the patch without changing the sculpt",
                view.Screen.All(p => p.X > 8 && p.X < 348 && p.Y > 8 && p.Y < 368) && plugin.Sculptor.Document.Snapshot() == initial);
        }
        finally
        {
            Loc.SetLanguage(language);
            studio.GetMethod("CloseWorkbench", priv)!.Invoke(window, null);
            studio.GetField("_bench", priv)!.SetValue(window, null);
        }
    }
}
