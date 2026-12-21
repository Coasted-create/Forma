using Forma;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class CharacterViewTests
{
    private sealed class Turn : IViewTurn
    {
        internal int Frames, Stops;
        public bool Ready => Frames >= 3;
        public bool Tick() { Frames++; return true; }
        public void Dispose() => Stops++;
    }

    internal static void Run(Action<string, bool> check, string root)
    {
        var host = new TestEnvironment(Path.Combine(root, "character-view"));
        using var e = new Sculptor(new Configuration(), host);
        if (!e.Start()) throw new InvalidOperationException(e.Note);
        var now = Environment.TickCount64;
        e.Update(now);
        var original = e.Document.Snapshot();
        int starts = 0;
        bool body = false;
        var crop = new CharacterCrop(11, new(.3f), new(.7f)) { ViewportSize = new(1920, 1080) };
        CharacterCrop? framing = crop;
        var task = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken token = default;
        Task<byte[]> Capture(CharacterCrop _, CancellationToken cancel)
        {
            starts++;
            token = cancel;
            return task.Task;
        }
        CharacterViews Source(bool full) => new(full, wantBody => { body = wantBody; return framing; }, Capture, () => now);
        var source = Source(false);
        var chat = new ChatPreview(e);
        JObject Status() => JObject.Parse(chat.Process("""{"op":"status"}"""));
        static bool Ok(JObject response) => (bool?)response["ok"] == true;
        JObject Send(JObject state, string op = "view", string scope = "face", bool custom = false, string? angle = null,
            string? feature = null)
        {
            var input = new JObject { ["op"] = op, ["session"] = state["session"], ["revision"] = state["revision"] };
            if (op == "view") input["scope"] = scope;
            else if (op == "image") input["ticket"] = state["ticket"];
            if (custom) input["rectangle"] = new JArray(0, 0, 1, 1);
            if (angle != null) input["angle"] = angle;
            if (feature != null) input["feature"] = feature;
            return JObject.Parse(chat.Process(input.ToString(Formatting.None)));
        }
        var off = Status();
        check("view: no image access implied by edit permissions", (string?)off["views"] == "off" && !Ok(Send(off)));
        chat = new ChatPreview(e, false, source);
        var state = Status();
        check("view: separate read-only session rejects arbitrary coordinates, full screen and body",
            !(bool)state["editAccess"]! && !Ok(Send(state, custom: true)) && !Ok(Send(state, scope: "screen")) &&
            !Ok(Send(state, scope: "body")) && !Ok(Send(off)) && starts == 0);
        framing = null;
        check("view: no valid projected face means no capture", !Ok(Send(state)) && starts == 0);
        framing = crop;
        var receipt = Send(state);
        var wrong = (JObject)receipt.DeepClone();
        wrong["ticket"] = Guid.NewGuid().ToString();
        check("view: only the right ticket sees progress and a second capture cannot start",
            Ok(receipt) && (bool)receipt["pending"]! && !Ok(Send(wrong, "image")) && !Ok(Send(state)) &&
            (bool)Send(receipt, "image")["pending"]! && starts == 1 && !body);
        byte[] jpeg = [255, 216, 255, 224, 0, 1, 255, 217];
        task.SetResult(jpeg);
        var image = Send(receipt, "image");
        check("view: one-shot transfer leaves no replayable result",
            Ok(image) && (string?)image["jpeg"] == Convert.ToBase64String(jpeg) && !Ok(Send(receipt, "image")) &&
            !Ok(Send(state)) && starts == 1);
        now += 2100;
        receipt = Send(state);
        framing = crop with { Uv0 = new(.1f) };
        check("view: camera moved while awaiting image", Ok(receipt) && !Ok(Send(receipt, "image")));
        framing = crop;
        now += 2100;
        receipt = Send(state);
        framing = crop with { ViewportSize = new(1440, 900) };
        check("view: resize invalidates pending result", !Ok(Send(receipt, "image")));
        framing = crop;
        now += 2100;
        task = new(TaskCreationOptions.RunContinuationsAsynchronously);
        receipt = Send(state);
        now += 5100;
        source.Expire();
        check("view: expired work is cancelled", token.IsCancellationRequested && !Ok(Send(receipt, "image")));
        receipt = Send(state);
        e.RefreshRig();
        check("view: previous rig never produces a picture", !Ok(Send(receipt, "image")) && token.IsCancellationRequested);
        e.Update(now);
        var full = Source(true);
        chat = new ChatPreview(e, true, full);
        state = Status();
        receipt = Send(state, scope: "body");
        check("view: full character requires explicit opt-in", Ok(receipt) && body);
        full.Discard();
        task.SetResult(jpeg);
        check("view: revocation invalidates work even if encoder ignores cancellation",
            token.IsCancellationRequested && !Ok(Send(receipt, "image")));
        now += 2100;
        task = new(TaskCreationOptions.RunContinuationsAsynchronously);
        receipt = Send(state);
        task.SetException(new IOException("private details"));
        var failure = Send(receipt, "image");
        check("view: failed encodes never reveal internal details", !Ok(failure) && !failure.ToString().Contains("private details"));
        now += 2100;
        check("angle: ordinary body permissions cannot move the camera", !(bool)Status()["angles"]! &&
            !Ok(Send(state, scope: "body", angle: "back")));
        Turn? turn = null;
        float target = 0;
        var orbital = new CharacterViews(true, _ => framing, Capture, () => now,
            a => { target = a; return turn = new Turn(); });
        chat = new ChatPreview(e, false, orbital);
        state = Status();
        check("angle: a body-only turn callback cannot be used for face angles or arbitrary parameters",
            (bool)state["angles"]! && !Ok(Send(state, angle: "left")) &&
            !Ok(Send(state, scope: "body", angle: "270")) && !Ok(Send(state, scope: "body", angle: "left", custom: true)) &&
            turn == null);
        int previous = starts;
        task = new(TaskCreationOptions.RunContinuationsAsynchronously);
        receipt = Send(state, scope: "body", angle: "back");
        orbital.UpdateTurn(false);
        check("angle: no capture before camera settles", Ok(receipt) && orbital.Turning &&
            (string?)receipt["angle"] == "back" && Math.Abs(target - MathF.PI) < .001f &&
            (bool)Send(receipt, "image")["pending"]! && starts == previous);
        orbital.UpdateTurn(false);
        orbital.UpdateTurn(false);
        check("angle: capture begins once after turn", (bool)Send(receipt, "image")["pending"]! && starts == previous + 1 &&
            (bool)Send(receipt, "image")["pending"]! && starts == previous + 1);
        task.SetResult(jpeg);
        var done = Send(receipt, "image");
        check("angle: ticket bound to angle and camera returned exactly once", Ok(done) &&
            (string?)done["angle"] == "back" && (string?)done["jpeg"] == Convert.ToBase64String(jpeg) &&
            !orbital.Turning && turn!.Stops == 1 && !Ok(Send(receipt, "image")));
        now += 2100;
        receipt = Send(state, scope: "body", angle: "backleft");
        orbital.UpdateTurn(true);
        check("angle: user interruption cancels before capture", turn!.Stops == 1 &&
            !Ok(Send(receipt, "image")) && starts == previous + 1);
        now += 2100;
        receipt = Send(state, scope: "body", angle: "left");
        now += 9100;
        orbital.Expire();
        check("angle: lost client cannot strand a turn", turn!.Stops == 1 && !orbital.Turning && !Ok(Send(receipt, "image")));
        receipt = Send(state, scope: "body", angle: "right");
        for (int i = 0; i < 3; i++) orbital.UpdateTurn(false);
        framing = null;
        check("angle: clipped pose after motion never captured", !Ok(Send(receipt, "image")) && turn!.Stops == 1 &&
            starts == previous + 1);
        now += 2100;
        receipt = Send(state, scope: "body", angle: "front");
        check("angle: initially clipped pose may fit before readback", Ok(receipt) && orbital.Turning &&
            starts == previous + 1);
        framing = crop;
        for (int i = 0; i < 3; i++) orbital.UpdateTurn(false);
        check("angle: capture only after framing becomes valid", Ok(Send(receipt, "image")) &&
            !orbital.Turning && turn!.Stops == 1 && starts == previous + 2);
        now += 2100;
        string? part = null;
        FocusCamera.PortraitGuide? guide = null;
        var faceOnly = new CharacterViews(false, wantBody => wantBody ? null : framing, Capture, () => now,
            detail: key => { part = key; return framing; },
            portrait: (a, g) => { target = a; guide = g; return turn = new Turn(); });
        chat = new ChatPreview(e, false, faceOnly);
        state = Status();
        previous = starts;
        check("portrait: face angles and feature crops do not grant full character access or edits",
            (bool)state["faceAngles"]! && (bool)state["features"]! && !(bool)state["angles"]! &&
            !(bool)state["editAccess"]! && (string?)state["views"] == "face" &&
            !Ok(Send(state, scope: "body", angle: "front")) && !Ok(Send(state, scope: "body", feature: "eyes")) &&
            !Ok(Send(state, angle: "back")) && !Ok(Send(state, angle: "backright")) &&
            !Ok(Send(state, angle: "left", feature: "righteye")) && !Ok(Send(state, feature: "rectangle")) &&
            starts == previous && guide == null);
        foreach (var angle in new[] { "front", "frontleft", "left", "frontright", "right" })
        {
            receipt = Send(state, angle: angle);
            bool staged = Ok(receipt) && faceOnly.Turning && guide?.Reference == null &&
                ViewAngles.TryGet(angle, out var expected) && target == expected && starts == previous;
            for (int i = 0; i < 3; i++) faceOnly.UpdateTurn(false);
            guide!.Settled = new(.05f, 3f, .09f, .2f, 1920f, 1080f);
            done = Send(receipt, "image");
            check($"portrait: {angle} captures only a projected face and restores the camera", staged &&
                Ok(done) && (string?)done["scope"] == "face" && (string?)done["angle"] == angle &&
                (bool?)done["matchedLens"] == false && starts == previous + 1 && turn!.Stops == 1);
            previous = starts;
            now += 2100;
        }
        receipt = Send(state, angle: "front");
        for (int i = 0; i < 3; i++) faceOnly.UpdateTurn(false);
        guide!.Settled = guide.Reference;
        done = Send(receipt, "image");
        check("portrait: successful captures retain lens geometry for a later comparison",
            Ok(done) && (bool?)done["matchedLens"] == true);
        now += 2100;
        receipt = Send(state, angle: "front", feature: "nose");
        for (int i = 0; i < 3; i++) faceOnly.UpdateTurn(false);
        done = Send(receipt, "image");
        check("portrait: feature ticket binds target and never reuses a full-face lens",
            Ok(receipt) && (string?)receipt["feature"] == "nose" && guide!.Feature == "nose" &&
            guide.Reference == null && part == "nose" && Ok(done) && (string?)done["feature"] == "nose");
        now += 2100;
        receipt = Send(state, feature: "lips");
        check("portrait: current feature crop never moves the camera",
            Ok(receipt) && part == "lips" && !faceOnly.Turning && Ok(Send(receipt, "image")));
        now += 2100;
        receipt = Send(state, angle: "frontright", feature: "eyes");
        faceOnly.UpdateTurn(true);
        check("portrait: manual interruption revokes an angled feature image and restores once",
            !Ok(Send(receipt, "image")) && turn!.Stops == 1);
        check("view: all requests leave layers and Customize+ intact",
            original == e.Document.Snapshot() && !e.CanUndo && host.Ipc.Sent.Count == 0);
        var hud = new Turn();
        var hidden = new CharacterViews(true, _ => crop, (_, _) => Task.FromResult<byte[]>([255,216,255,255,217]),
            () => now, turn: _ => new Turn(), hideHud: () => hud);
        var ticket = new JObject();
        hidden.Begin("body", "v", ticket, "front");
        hidden.UpdateTurn(true);
        hidden.Discard();
        check("view: interrupted orbit restores HUD once", hud.Stops == 1);
        now += 2100;
        hidden.Begin("face", "v", ticket);
        now += 6000;
        hidden.Expire();
        check("view: expired stationary capture restores HUD", hud.Stops == 2);
        hidden.Begin("body", "v", ticket);
        check("view: successful capture releases HUD", hidden.Read((string)ticket["ticket"]!, "v", new()) == null &&
            hud.Stops == 3);
        int samples = 0;
        var firstImage = new TaskCompletionSource<byte[]>();
        var zoom = new CharacterViews(false, _ => framing,
            (_, _) => ++samples == 1 ? firstImage.Task : Task.FromResult<byte[]>([255,216,255,2,255,217]), () => now,
            portrait: (_, _) => new Turn());
        zoom.Begin("face", "v", ticket, "front");
        for (int i = 0; i < 3; i++) zoom.UpdateTurn(false);
        var zoomTicket = (string)ticket["ticket"]!;
        zoom.Read(zoomTicket, "v", new());
        firstImage.SetResult([255,216,255,1,255,217]);
        framing = crop with { Uv0 = new(.22f), Uv1 = new(.78f) };
        var second = new JObject();
        check("view: stale zoom pixels discarded before one verified replacement",
            zoom.Read(zoomTicket, "v", second) == null && (bool?)second["pending"] == true &&
            second["jpeg"] == null && samples == 2 && zoom.Read(zoomTicket, "v", second) == null &&
            Convert.FromBase64String((string)second["jpeg"]!)[3] == 2);
    }
}
