using System.IO.Pipes;
using System.Diagnostics;
using System.Text;
using System.Numerics;
using Forma;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class ChatPreviewTests
{
    internal static void Run(Action<string, bool> check, string root, string[] args)
    {
        const string lip = "j_f_ulip_01_l";
        var rig = new Dictionary<string, LiveBone>
        {
            ["j_kao"] = new("j_kao", default, default, Quaternion.Identity),
            [lip] = new(lip, default, new(0, .1f, 0), Quaternion.Identity)
        };
        var wanted = new JObject();
        new TransformValue(new(.001f,0,0), default, new(1.13f)).Write(wanted, lip);
        var probe = new FaceReadback(rig, new(), wanted);
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1);
        var origin = new Vector3(.3f,1.3f,.04f);
        rig["j_kao"] = rig["j_kao"] with { Model = origin, ModelRotation = rotation };
        rig[lip] = rig[lip] with { Model = origin + Vector3.Transform(new Vector3(0,.1f,0),rotation),
            ModelRotation = rotation };
        probe.Observe(rig);
        rig[lip] = rig[lip] with { Model = rig[lip].Model + Vector3.Transform(new Vector3(.001f,0,0),rotation),
            ModelScale = new(1.13f) };
        probe.Observe(rig);
        var reading = probe.Report(new Dictionary<string,float>{{lip,.48f}})["bones"]![0]!;
        check("chat: live readback compensates head motion and reports mesh influence, mm and scale",
            (float?)reading["observedMm"]![0] == 1 && (float?)reading["requestedMm"]![0] == 1 &&
            (float?)reading["observedScalePct"]![1] == 13 && (float?)reading["motionMm"] == 1 &&
            (float?)reading["peakFaceWeight"] == .48f);
        rig.Remove(lip);
        probe.Observe(rig);
        check("chat: missing live bone never reports stale measurements", probe.Report(null)["bones"]![0]!["observedMm"] == null);
        var host = new TestEnvironment(Path.Combine(root, "chat"));
        var config = new Configuration { AssistantStyle = "Soft" };
        using var e = new Sculptor(config, host);
        const string status = """{"op":"status"}""";
        const string edit = """{"title":"Nase","sliders":{"nose":-0.1},"bones":[{"name":"j_f_eye_l","moveMm":[0,0.2,0],"mirror":true}]}""";
        static bool Ok(JObject reply) => (bool?)reply["ok"] == true;
        static string Request(JObject state, string? proposal = edit)
        {
            var message = new JObject
            {
                ["op"] = proposal == null ? "undo" : "preview",
                ["session"] = state["session"], ["revision"] = state["revision"]
            };
            if (proposal != null) message["edit"] = new JRaw(proposal);
            return message.ToString(Formatting.None);
        }
        var pipeName = "Forma.Tests." + Guid.NewGuid().ToString("N");
        e.EnableChat(pipeName);
        check("chat: cannot open a listener outside a live editing session", !e.ChatEnabled);
        if (!e.Start()) throw new InvalidOperationException(e.Note);
        var chat = new ChatPreview(e);
        JObject Run(string request) => JObject.Parse(chat.Process(request));
        var now = Environment.TickCount64;
        void Tick() => e.Update(now += 80);
        Tick();
        var original = e.Document.Snapshot();
        var profile = host.Ipc.Json;
        var s = Run(status);
        var controls = Run("""{"op":"controls"}""");
        check("chat: session starts opted out, capability list contains no identity or profile",
            !e.ChatEnabled && Ok(s) && (bool)s["ready"]! && s.Value<string>("revision") == controls.Value<string>("revision") &&
            controls["sliders"]!.Values<string>().Contains("nose") && controls["bones"]!.Any(b => (string?)b["name"] == "j_f_eye_l") &&
            !controls.ToString().Contains(host.Ipc.Normal!.Value.ToString()) && !controls.ToString().Contains("Scaling"));
        check("chat: review and preference are separate from status", (string?)controls["style"] == "Soft" &&
            controls["review"] is JObject && s["review"] == null && s["style"] == null && controls["assistantLayers"] is JArray { Count: 0 });
        config.AssistantStyle = "Natural";
        check("chat: changed preferences invalidate old proposals", !Ok(Run(Request(s))));
        s = Run(status);
        string[] invalid =
        [
            "null", "{", "[]", """{"op":"stop"}""", """{"op":"status","command":"foo"}""",
            """{"op":"preview","edit":{}}""", """{"op":"status","op":"controls"}""",
            Request(s, """{"title":"test","sliders":{"nose":1,"nose":-1}}"""),
            Request(s, """{"title":"test","sliders":{"nose":1e888}}"""),
            Request(s, """{"title":"test","sliders":{"nose":0.2},"strength":1e888}"""),
            Request(s, """{"title":"test","variants":[{"title":"one","sliders":{"nose":0.2}},{"title":"two","variants":[]}]}"""),
            Request(s, """{"title":"test","sliders":{"nose":0.2},"save":true}"""),
            Request(s, """{"title":"test","bones":[{"name":"j_f_hana","moveMm":[0,0]}]}"""),
            Request(s, """{"title":"test","bones":[{"name":"n_root","moveMm":[1,0,0]}]}"""),
            Request(s, """{"title":"test","bones":[{"name":"j_f_hana","command":"file"}]}"""),
            Request(s, """{"title":"test","bones":[{"name":"j_f_hana","turnDeg":[1,0,0],"mirror":1}]}""")
        ];
        check("chat: rejects malformed, duplicate, nonfinite, root, extra and privileged fields",
            invalid.All(line => !Ok(Run(line))) && e.Document.Snapshot() == original && !e.CanUndo);
        check("chat: fresh connection rejects an earlier connection's message",
            !Ok(JObject.Parse(new ChatPreview(e).Process(Request(s)))));
        e.RefreshRig();
        Tick();
        check("chat: stale rig rejected", !Ok(Run(Request(s))));
        s = Run(status);
        e.BeginGesture("Drag");
        check("chat: never interrupts a gesture", !Ok(Run(Request(s))) && e.InGesture);
        var validate = Request(s).Replace("\"op\":\"preview\"","\"op\":\"validate\"");
        check("chat: cannot validate during a gesture", !Ok(Run(validate)) && e.InGesture);
        e.EndGesture();
        check("chat: older MCP clients receive plugin version and upgrade hint without a fabricated server version",
            (string?)s["pluginVersion"] == AssistantWorkspace.Version && (int?)s["pluginSchemaVersion"]==2 &&
            s["mcpServerVersion"]?.Type == JTokenType.Null && s["schemaVersion"]?.Type==JTokenType.Null &&
            ((string?)s["mcpHint"])?.Contains("AI Assistant setup")==true);
        host.Ipc.ReadThrows = true;
        var denied = Run(validate);
        host.Ipc.ReadThrows = false;
        check("chat: failed validation never pauses or writes", !Ok(denied) && !e.Paused &&
            host.Ipc.Sent.Count==0 && !e.CanUndo && e.Document.Snapshot()==original && (bool?)Run(status)["ready"]==true);
        var dry = Run(validate);
        check("chat: validation before preview keeps original guard and no undo step",
            Ok(dry) && (bool?)dry["applied"]==false && (bool?)dry["validated"]==true &&
            (string?)dry["revision"]==(string?)s["revision"] && host.Ipc.Sent.Count==0 && !e.CanUndo);
        var accepted = Run(Request(s));
        check("chat: one preview is queued with no immediate profile write",
            Ok(accepted) && (bool)accepted["pending"]! && host.Ipc.Sent.Count == 0 && e.History.Count == 1);
        Tick();
        check("chat: one temporary IPC update, no replay",
            host.Ipc.Sent.Count == 1 && host.Ipc.Temporary != null && host.Ipc.Json == profile && !Ok(Run(Request(s))) &&
            (bool)Run(status)["temporary"]! && !(bool)Run(status)["pending"]!);
        var report = Run("""{"op":"controls"}""");
        var layer = report["assistantLayers"]![0]!;
        check("chat: inspect assistant hand vectors, active sums and grant without profile data",
            (bool?)layer["managed"] == true && (string?)layer["title"] == "Nase" &&
            (string?)layer["layerId"] == e.Layer.Id.ToString("N") && (float?)layer["sliders"]?["nose"] == -.1f &&
            (float?)report["activeSliders"]?["nose"] == -.1f && layer["bones"] is JArray { Count: 2 } &&
            (float?)layer["bones"]![0]!["moveMm"]![1] == .2f && !report.ToString().Contains(host.Ipc.Normal!.Value.ToString()));
        check("chat: a single undo restores the original document",
            Ok(Run(Request(accepted, null))) && e.Document.Snapshot() == original);
        Tick();
        check("chat: undo releases only Forma's temporary profile", host.Ipc.Temporary == null && host.Ipc.Json == profile);
        var second = Run(Request(Run(status)));
        Tick();
        e.SelectLayer(e.Document.Layers[0].Id);
        check("chat: manual selection invalidates old revision and protected undo",
            Ok(second) && !Ok(Run(Request(second))) && !Ok(Run(Request(Run(status), null))));
        e.Checkpoint("Manual");
        e.SetSlider("nose", .02f);
        Tick();
        check("chat: remote undo never removes a manual edit", !Ok(Run(Request(Run(status), null))) && e.SliderValue("nose") == .02f);
        if (args.Contains("--pipe"))
        {
            e.EnableChat(pipeName);
            check("chat: explicitly enabled for one session", e.ChatEnabled);
            if (e.ChatEnabled)
            {
                JObject Exchange(string request)
                {
                    using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
                        PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                    client.Connect(2500);
                    using var guard = new CancellationTokenSource(5000);
                    client.Write(Encoding.UTF8.GetBytes(request + "\n"));
                    using var reader = new StreamReader(client, Encoding.UTF8);
                    var task = reader.ReadLineAsync(guard.Token).AsTask();
                    while (!task.IsCompleted) { e.PumpChat(); Thread.Sleep(1); }
                    return JObject.Parse(task.GetAwaiter().GetResult()!);
                }
                var previous = e.Document.Snapshot();
                var before = host.Ipc.Sent.Count;
                bool Probe(string expected)
                {
                    var probe = AssistantProbe.Check(expected, pipeName);
                    while (!probe.IsCompleted) { e.PumpChat(); Thread.Sleep(1); }
                    return probe.GetAwaiter().GetResult();
                }
                check("assistant: local connection test accepts only the current permission session and changes nothing",
                    Probe(e.AssistantSession!) && !Probe(Guid.NewGuid().ToString("N")) &&
                    e.Document.Snapshot() == previous && host.Ipc.Sent.Count == before && !e.AssistantContact);
                var current = Exchange(status);
                check("assistant: client read differs from local probe", e.AssistantContact);
                var queued = Exchange(Request(current));
                Tick();
                var after = Exchange(status);
                check("chat: real loopback dispatches one simulated IPC write",
                    Ok(queued) && Ok(after) && (bool)after["canUndoChat"]! && host.Ipc.Sent.Count == before + 1);
                var undone = Exchange(Request(after, null));
                Tick();
                check("chat: loopback undo leaves manual work intact", Ok(undone) && e.Document.Snapshot() == previous);
                e.DisableChat();
                e.EnableChat(pipeName);
                check("chat: reconnect revokes the previous session", e.ChatEnabled && !e.AssistantContact && !Ok(Exchange(Request(after))));
                int source = Array.IndexOf(args, "--source");
                if (source >= 0)
                {
                    // Use an isolated copy with a random test pipe. The client
                    // must never connect to a real game during validation.
                    var script = Path.Combine(root, "FormaChat-test.ps1");
                    var client = File.ReadAllText(Path.Combine(args[source + 1], "tools", "FormaChat.ps1"));
                    if (!client.Contains("'Forma.Codex.v1'")) throw new InvalidDataException("Unexpected chat endpoint.");
                    File.WriteAllText(script, client.Replace("'Forma.Codex.v1'", "'" + pipeName + "'"));
                    JObject Call(params string[] parameters)
                    {
                        var start = new ProcessStartInfo("pwsh")
                        {
                            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
                            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                        };
                        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-File", script }.Concat(parameters))
                            start.ArgumentList.Add(arg);
                        using var child = Process.Start(start) ?? throw new InvalidOperationException("PowerShell unavailable.");
                        var output = child.StandardOutput.ReadToEndAsync();
                        var errors = child.StandardError.ReadToEndAsync();
                        var deadline = Environment.TickCount64 + 15000;
                        while (!child.WaitForExit(2))
                        {
                            if (Environment.TickCount64 > deadline) throw new TimeoutException("Test client deadline.");
                            e.PumpChat();
                            e.Update(now += 8);
                        }
                        if (child.ExitCode != 0) throw new InvalidOperationException(errors.Result + output.Result);
                        return JObject.Parse(output.Result);
                    }
                    var catalog = Call("-Controls");
                    var preview = Call("-Session", (string)catalog["session"]!, "-Revision", (string)catalog["revision"]!,
                        "-EditJson", edit.Replace("Nase", "Näschen"));
                    Tick();
                    var confirmed = Call();
                    check("chat: PowerShell client requests an automatic simulated preview",
                        Ok(preview) && Ok(confirmed) && (bool)confirmed["canUndoChat"]! && !(bool)confirmed["pending"]! &&
                        (bool)confirmed["temporary"]! && e.Layer.Name == "Assistant · Näschen" && host.Ipc.Json == profile);
                    var restored = Call("-Undo", "-Session", (string)confirmed["session"]!, "-Revision", (string)confirmed["revision"]!);
                    Tick();
                    check("chat: PowerShell undo preserves previous layers", Ok(restored) && e.Document.Snapshot() == previous);
                    var box = new CharacterCrop(11, new(.4f), new(.6f)) { ViewportSize = new(1920, 1080) };
                    var fake = new byte[180000];
                    fake[0] = fake[2] = fake[^2] = 255;
                    fake[1] = 216;
                    fake[^1] = 217;
                    int captures = 0;
                    var views = new CharacterViews(false, _ => box, async (_, cancel) =>
                    {
                        captures++;
                        await Task.Delay(250, cancel).ConfigureAwait(false);
                        return fake;
                    });
                    var writes = host.Ipc.Sent.Count;
                    e.ConfigureChat(false, views, pipeName);
                    var readOnly = Call();
                    var view = Call("-View", "Face", "-Session", (string)readOnly["session"]!, "-Revision", (string)readOnly["revision"]!);
                    check("chat: PowerShell retrieves the maximum-size simulated face in memory through one ticket",
                        !(bool)readOnly["editAccess"]! && (string?)readOnly["views"] == "face" && Ok(view) &&
                        (string?)view["mime"] == "image/jpeg" && (string?)view["scope"] == "face" &&
                        Convert.FromBase64String((string)view["jpeg"]!).SequenceEqual(fake) && captures == 1 &&
                        host.Ipc.Sent.Count == writes && e.Document.Snapshot() == previous);
                    check("chat: image-only mode rejects edits, validation and past session tickets",
                        !Ok(Exchange(Request(readOnly))) && !Ok(Exchange(Request(confirmed))) && !Ok(Exchange("""{"op":"controls"}""")) &&
                        !Ok(Exchange(Request(readOnly).Replace("\"op\":\"preview\"","\"op\":\"validate\""))));
                }
            }
        }
        e.Stop(false);
        check("chat: stop disconnects and removes the temporary profile", !e.ChatEnabled && host.Ipc.Temporary == null &&
            host.Ipc.Json == profile && !Ok(Run(status)));
        check("chat: reopening does not auto-enable", e.Start() && !e.ChatEnabled);
    }
}
