using System.Diagnostics;
using System.Text;
using Forma;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class AssistantMcpFlowTests
{
    internal static void Run(Action<string, bool> check, string scratch, string[] args)
    {
        int source = Array.IndexOf(args, "--source");
        if (!args.Contains("--pipe") || source < 0) return;

        // Isolate both scripts. The child process must never talk to the production listener.
        string tools = Path.Combine(args[source + 1], "tools");
        string work = Directory.CreateDirectory(Path.Combine(scratch, "MCP Ä Test", "tools")).FullName;
        string pipe = "Forma.Tests.Mcp." + Guid.NewGuid().ToString("N");
        const string endpoint = "Forma.Codex.v1";
        string client = File.ReadAllText(Path.Combine(tools, "FormaChat.ps1"));
        string server = File.ReadAllText(Path.Combine(tools, "FormaMcp.ps1"));
        if (!client.Contains($"'{endpoint}'") || !server.Contains("FormaChat.ps1"))
            throw new InvalidDataException("Unexpected Forma MCP client wiring.");
        File.WriteAllText(Path.Combine(work, "FormaChat.ps1"), client.Replace(endpoint, pipe));
        string entry = Path.Combine(work, "FormaMcp.ps1");
        File.WriteAllText(entry, server.Replace(endpoint, pipe));

        var host = new TestEnvironment(Path.Combine(scratch, "mcp-editor"));
        using var e = new Sculptor(new Configuration(), host);
        if (!e.Start()) throw new InvalidOperationException(e.Note);
        long now = Environment.TickCount64;
        void Tick() => e.Update(now += 80);
        Tick();
        string original = e.Document.Snapshot(), profile = host.Ipc.Json;
        e.EnableChat(pipe);
        if (!e.ChatEnabled) throw new InvalidOperationException("MCP test listener unavailable.");

        var start = new ProcessStartInfo("pwsh")
        {
            ArgumentList = { "-NoLogo", "-NoProfile", "-NonInteractive", "-File", entry },
            WorkingDirectory = scratch, CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardInput = true, StandardInputEncoding = new UTF8Encoding(false),
            RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
            RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8
        };
        using var child = Process.Start(start) ?? throw new InvalidOperationException("PowerShell unavailable.");
        var stderr = child.StandardError.ReadToEndAsync();
        int id = 0;
        JObject Request(string method, object parameters)
        {
            child.StandardInput.WriteLine(JsonConvert.SerializeObject(new { jsonrpc = "2.0", id = ++id, method, @params = parameters }));
            using var timeout = new CancellationTokenSource(15000);
            var read = child.StandardOutput.ReadLineAsync(timeout.Token).AsTask();
            while (!read.IsCompleted) { e.PumpChat(); Thread.Sleep(1); }
            string line = read.GetAwaiter().GetResult() ?? throw new EndOfStreamException($"MCP exited during {method}.");
            var reply = JObject.Parse(line);
            if ((int?)reply["id"] != id || (string?)reply["jsonrpc"] != "2.0" || reply["result"] is not JObject result)
                throw new InvalidDataException($"Invalid MCP reply for {method} ({id}): {reply["error"]}");
            return result;
        }
        JObject Tool(string name, object? arguments = null)
            => Request("tools/call", new { name, arguments = arguments ?? new { } });
        JObject Data(string name, object? arguments = null)
        {
            var result = Tool(name, arguments);
            var item = result["content"]?[0];
            if ((bool?)result["isError"] == true || (string?)item?["type"] != "text")
                throw new InvalidDataException($"MCP tool {name} failed: {item?["text"]}");
            return JObject.Parse((string)item!["text"]!);
        }
        try
        {
            const string version = "2025-11-25";
            var init = Request("initialize", new { protocolVersion = version, capabilities = new { },
                clientInfo = new { name = "FormaTest", version = "1" } });
            child.StandardInput.WriteLine("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
            var status = Data("forma_status");
            var controls = Data("forma_controls");
            check("MCP: persistent stdio session exposes the isolated rig without changing it",
                (string?)init["protocolVersion"] == version && init["capabilities"]?["tools"] != null &&
                (bool?)status["ready"] == true && JToken.DeepEquals(status["session"], controls["session"]) &&
                controls["sliders"]!.Values<string>().Contains("nose") && e.Document.Snapshot() == original);

            var edit = new { session = status["session"], revision = status["revision"], title = "Näschen", sliders = new { nose = -.1 } };
            var preview = Data("forma_preview", edit);
            Tick();
            var after = Data("forma_status");
            check("MCP: one preview becomes a single reversible temporary layer",
                (bool?)preview["pending"] == true && (bool?)after["pending"] == false && (bool?)after["temporary"] == true &&
                (bool?)after["canUndoChat"] == true && JToken.DeepEquals(preview["revision"], after["revision"]) &&
                e.Layer.Name.EndsWith("Näschen", StringComparison.Ordinal) && e.SliderValue("nose") == -.1f &&
                e.History.Count == 1 && host.Ipc.Sent.Count == 1 && host.Ipc.Json == profile);
            var stale = Tool("forma_preview", edit);
            Tick();
            check("MCP: stale replay is an error with no second write",
                (bool?)stale["isError"] == true && host.Ipc.Sent.Count == 1 && e.History.Count == 1);
            var undo = Data("forma_undo", new { session = after["session"], revision = after["revision"] });
            Tick();
            check("MCP: undo restores the draft and releases only simulated temporary state",
                (bool?)undo["ok"] == true && e.Document.Snapshot() == original && host.Ipc.Temporary == null && host.Ipc.Json == profile);

            // Exercise a payload larger than a normal pipe buffer without requesting a real frame.
            byte[] jpeg = new byte[180000];
            jpeg[0] = jpeg[2] = jpeg[^2] = 255;
            jpeg[1] = 216;
            jpeg[^1] = 217;
            int captures = 0;
            var crop = new CharacterCrop(11, new(.4f), new(.6f)) { ViewportSize = new(1920, 1080) };
            e.ConfigureChat(false, new CharacterViews(false, _ => crop, (_, _) =>
            {
                captures++;
                return Task.FromResult(jpeg);
            }), pipe);
            var readOnly = Data("forma_status");
            var denied = Tool("forma_preview", new { session = readOnly["session"], revision = readOnly["revision"], edit.title, edit.sliders });
            Tick();
            check("MCP: view-only permissions reject edits and controls in the same process",
                (bool?)readOnly["editAccess"] == false && (bool?)denied["isError"] == true &&
                (bool?)Tool("forma_controls")["isError"] == true && host.Ipc.Sent.Count == 1 && e.Document.Snapshot() == original);
            var frame = Tool("forma_view", new { session = readOnly["session"], revision = readOnly["revision"], scope = "face" });
            var image = frame["content"]?[0];
            check("MCP: view-only session returns a single native image block",
                frame["content"] is JArray { Count: 1 } && (string?)image?["type"] == "image" &&
                (string?)image?["mimeType"] == "image/jpeg" && (string?)image?["data"] == Convert.ToBase64String(jpeg) &&
                captures == 1 && host.Ipc.Sent.Count == 1 && e.Document.Snapshot() == original);
            e.ConfigureChat(true, null, pipe);
            var design = Data("forma_controls");
            var session = design["session"];
            var variants = Data("forma_preview", new
            {
                session, revision = design["revision"], title = "Compare",
                variants = new[] { new { title = "First", sliders = new { nose = .16 } },
                    new { title = "Second", sliders = new { nose = -.13 } } }
            });
            Tick();
            var catalog = Data("forma_controls");
            var layerId = catalog["assistantLayers"]?[1]?["layerId"];
            check("MCP: named variants active one at a time", (bool?)variants["pending"] == true &&
                catalog["assistantLayers"] is JArray { Count: 2 } && (bool?)catalog["assistantLayers"]?[1]?["visible"] == false &&
                (float?)catalog["activeSliders"]?["nose"] == .16f && layerId != null);
            var choice = Data("forma_preview", new { session, revision = catalog["revision"], title = "Choose", layerId, choose = true });
            Tick();
            check("MCP: choose alternative by ID", e.Layer.Id.ToString("N") == (string?)layerId && e.Layer.Sliders["nose"] == -.13f);
            Data("forma_preview", new { session, revision = choice["revision"], title = "Refine", layerId, sliders = new { nose = -.2 }, strength = .5 });
            Tick();
            var latest = Data("forma_controls");
            check("MCP: patch value and weight without new layer", (int?)latest["layers"] == 3 &&
                (float?)latest["activeSliders"]?["nose"] == -.1f && host.Ipc.Json == profile);
            e.ConfigureChat(false, new CharacterViews(false, _ => crop, (_, _) => Task.FromResult(jpeg)), pipe);
            e.ConfigureChat(true, null, pipe);
            var resumed = Data("forma_controls");
            var unapproved = Tool("forma_preview", new { session = resumed["session"], revision = resumed["revision"],
                title = "Change", layerId, strength = .8 });
            check("MCP: edit access off with sharing still on revokes all earlier layer grants",
                (bool?)unapproved["isError"] == true && resumed["assistantLayers"]!.All(l => (bool?)l["managed"] == false) &&
                e.Layer.Strength == .5f && host.Ipc.Json == profile);
            child.StandardInput.Close();
            check("MCP: clean shutdown on stdin EOF", child.WaitForExit(5000) && child.ExitCode == 0);
        }
        finally
        {
            if (!child.HasExited) { child.Kill(entireProcessTree: true); child.WaitForExit(5000); }
            if (stderr.IsCompletedSuccessfully && stderr.Result.Length > 0)
                Console.Error.WriteLine(stderr.Result[..Math.Min(1024, stderr.Result.Length)]);
        }
    }
}
