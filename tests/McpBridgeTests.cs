using System.Diagnostics;
using System.Text;
using Forma;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Exercise the actual wizard scripts and plugin in a standalone process. A
// random pipe and an in-memory scaling provider isolate this test from FFXIV.
internal static class McpBridgeTests
{
    internal static void Run(Action<string,bool> check, string scratch)
    {
        var root = Path.Combine(scratch,"Local MCP");
        var shell = AssistantTools.Find().Shell ?? throw new InvalidOperationException("PowerShell 7 required.");
        var project = AssistantWorkspace.Prepare(AssistantApp.Codex,shell,Path.Combine(root,"Assistant"));
        var clientPath = Path.Combine(project,"tools","FormaChat.ps1");
        var original = File.ReadAllText(clientPath);
        const string endpoint = "'Forma.Codex.v1'";
        var pipe = "Forma.Tests." + Guid.NewGuid().ToString("N");
        if (!original.Contains(endpoint)) throw new InvalidDataException("Unknown pipe address.");
        var isolated = original.Replace(endpoint,"'" + pipe + "'");
        if (isolated.Contains("Forma.Codex.v1")) throw new InvalidDataException("Client is not isolated.");
        File.WriteAllText(clientPath,isolated);

        var host = new TestEnvironment(Path.Combine(root,"Profile"));
        using var e = new Sculptor(new Configuration(),host);
        if (!e.Start()) throw new InvalidOperationException(e.Note);
        TailTests.Attach(e);
        e.ObserveTailMesh(Enumerable.Range(0,5).ToDictionary(TailTests.Name,_ => .8f));
        e.EnableChat(pipe);
        var now = Environment.TickCount64;
        void Tick() { e.PumpChat(); e.Update(now += 40); }
        Tick();
        var info = new ProcessStartInfo(shell)
        {
            WorkingDirectory = project, CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        var toml = File.ReadAllLines(Path.Combine(project,".codex","config.toml"));
        foreach (var arg in JArray.Parse(toml.Single(x => x.StartsWith("args = "))[7..]))
            info.ArgumentList.Add((string)arg!);
        if (info.ArgumentList.Last() != Path.Combine(project,"tools","FormaMcp.ps1"))
            throw new InvalidDataException("Unexpected workspace server.");
        using var server = Process.Start(info) ?? throw new InvalidOperationException("Failed to start Forma MCP.");
        var errors = server.StandardError.ReadToEndAsync();
        int id = 0;
        JObject Rpc(string method, JObject parameters)
        {
            var json = new JObject { ["jsonrpc"]="2.0",["id"]=++id,["method"]=method,["params"]=parameters };
            server.StandardInput.WriteLine(json.ToString(Formatting.None));
            var response = server.StandardOutput.ReadLineAsync();
            long until = Environment.TickCount64 + 15000;
            while (!response.Wait(2))
            {
                if (Environment.TickCount64 > until) throw new TimeoutException("MCP response timed out.");
                Tick();
            }
            Tick();
            var line = JObject.Parse(response.Result ?? throw new InvalidDataException("No MCP reply."));
            if ((int?)line["id"] != id || line["result"] is not JObject result)
                throw new InvalidDataException("Invalid MCP result: " + line);
            return result;
        }
        JObject Call(string name,JObject? arguments=null,bool rejected=false)
        {
            var result = Rpc("tools/call",new() { ["name"]=name,["arguments"]=arguments ?? new JObject() });
            string text = (string)result["content"]![0]!["text"]!;
            if ((bool?)result["isError"] != rejected) throw new InvalidDataException(name + " unexpected result: " + text);
            return JObject.Parse(text);
        }
        try
        {
            var init = Rpc("initialize",new(){ ["protocolVersion"]="2025-11-25", ["capabilities"]=new JObject() });
            var schema = Rpc("tools/list",new())["tools"]!.Single(t=>(string?)t["name"]=="forma_preview")["inputSchema"]!["properties"]!;
            var state = Call("forma_status");
            var controls = Call("forma_controls");
            string version = typeof(ChatPreview).Assembly.GetName().Version!.ToString(3);
            check("MCP live protocol: wizard, DLL and advertised schema agree",
                (string?)init["serverInfo"]!["version"] == version && (string?)state["pluginVersion"] == version &&
                (string?)state["mcpServerVersion"] == version && (int?)state["schemaVersion"] == 2 &&
                (bool?)state["schemaCompatible"] == true && state["mcpHint"] == null &&
                (bool?)state["ready"] == true && (int?)controls["tail"]!["shapingJoints"] == 5 &&
                schema["tail"]!["properties"]!["preset"]!["enum"]!.Values<string>().Contains("shiba") &&
                (int?)schema["bones"]!["items"]!["properties"]!["turnDeg"]!["items"]!["maximum"] == 90);

            var start = e.Document.Snapshot();
            var profile = host.Ipc.Json;
            var writes = host.Ipc.Sent.Count;
            var history = e.History.Count;
            var grants = e.AssistantGrantRevision;
            JObject Guard(JObject from) => new() { ["session"]=from["session"], ["revision"]=from["revision"] };
            JObject Try(string body,bool validate=true,bool rejected=false)
            {
                var request = Guard(state);
                request["title"]="Shiba curl";
                request.Merge(JObject.Parse(body));
                if (validate) request["validateOnly"]=true;
                return Call("forma_preview",request,rejected);
            }
            const string shiba = """{"tail":{"preset":"shiba","baseLocked":true}}""";
            var plan = Try(shiba);
            check("MCP live protocol: preview validation computes the preset without applying",
                (bool?)plan["validated"]==true && (bool?)plan["applied"]==false &&
                (float?)plan["tailFit"]!["distributedCurlDeg"]==310 && (int?)plan["tail"]!["fluffPct"]==16);
            string Rotate(int turn) => $$"""{"bones":[{"name":"n_sippo_e","turnDeg":[0,0,{{turn}}],"moveMm":[0,0,0],"scalePct":[0,0,0]}]}""";
            foreach (var turn in new[]{-30,45,90,-90})
            {
                var test = Try(Rotate(turn));
                check("MCP live protocol: validate exact tail turn " + turn, (bool?)test["validated"]==true &&
                    (float?)test["plannedTailTurnDeltaDeg"]?["n_sippo_e"]?[2]==turn);
            }
            var nonTail = Try("""{"bones":[{"name":"j_f_eye_l","turnDeg":[0,0,-30]}]}""",rejected:true);
            check("MCP live protocol: non-tail rotation reports field and per-axis limit",
                ((string)nonTail["error"]!).Contains("bones[0].turnDeg[2]") && ((string)nonTail["error"]!).Contains("-15 and 15"));
            check("MCP live protocol: cannot remove attachment protection",
                ((string)Try("""{"tail":{"preset":"shiba","baseLocked":false}}""",rejected:true)["error"]!).Contains("tail.baseLocked"));
            var after = Call("forma_status");
            check("MCP live protocol: validation leaves layers, guards, permissions, history and IPC untouched",
                JToken.DeepEquals(Guard(state),Guard(after)) && (bool?)after["pending"]==false &&
                host.Ipc.Sent.Count==writes && host.Ipc.Temporary==null && e.Document.Snapshot()==start &&
                e.History.Count==history && e.AssistantGrantRevision==grants);
            foreach (var body in new[]{shiba,Rotate(-30),Rotate(45),Rotate(90)})
            {
                var result = Try(body,false);
                Tick();
                var sent = ShapeCodec.Baseline(host.Ipc.Sent[^1]);
                var snapshot = Call("forma_status");
                check("MCP live protocol: apply once to simulated actor " + body, (bool?)result["pending"]==true &&
                    (bool?)snapshot["canUndoChat"]==true && (bool?)snapshot["temporary"]==true &&
                    host.Ipc.Sent.Count==writes+1 && host.Ipc.Json==profile &&
                    (body==shiba ? (bool?)sent["n_sippo_a"]?["PropagateRotation"]==true && e.Layer.Tail?.CurlDeg==310 :
                        Math.Abs(TransformValue.Read(sent["n_sippo_e"]).Turn.Z-(float)JObject.Parse(body)["bones"]![0]!["turnDeg"]![2]!) < .001f));
                check("MCP live protocol: validate refuses stale revision", ((string)Try(shiba,rejected:true)["error"]!).Contains("changed"));
                if (body==shiba)
                {
                    var active = e.Document.Snapshot();
                    state=snapshot;
                    var patch = Try($$$"""{"layerId":"{{{e.Layer.Id:N}}}","tail":{"thicknessPct":115}}""");
                    check("MCP live protocol: checking a refinement preserves the right to undo the previous step",
                        (int?)patch["tail"]!["thicknessPct"]==115 && e.Document.Snapshot()==active &&
                        (bool?)Call("forma_status")["canUndoChat"]==true && host.Ipc.Sent.Count==writes+1);
                }
                Call("forma_undo",Guard(snapshot));
                Tick();
                state=Call("forma_status");
                check("MCP live protocol: undo restores the same simulated document",
                    e.Document.Snapshot()==start && host.Ipc.Json==profile && (bool?)state["ready"]==true);
                writes=host.Ipc.Sent.Count;
            }
            foreach (int limit in new[]{45,60})
            {
                e.Document.TailTurnLimit=limit;
                state=Call("forma_status");
                var rejected = Try(Rotate(limit+1),rejected:true);
                check("MCP live protocol: configured tail limit " + limit,
                    ((string)rejected["error"]!).Contains($"bones[0].turnDeg[2] (n_sippo_e) must be between {-limit} and {limit}") &&
                    (bool?)Try(Rotate(limit))["validated"]==true &&
                    (int?)Call("forma_controls")["tail"]!["turnLimitDeg"]==limit && host.Ipc.Sent.Count==writes);
            }
            e.Document.TailTurnLimit=90;
            e.Document.TailBaseLocked=false;
            state=Call("forma_status");
            const string rootMove = """{"tail":{"baseLocked":true},"bones":[{"name":"n_sippo_a","moveMm":[1,0,0]}]}""";
            check("MCP live protocol: local attachment guard works without changing editor lock",
                ((string)Try(rootMove,rejected:true)["error"]!).Contains("moveMm[0]") &&
                (bool?)Try(rootMove.Replace("true","false"))["validated"]==true && !e.Document.TailBaseLocked &&
                host.Ipc.Sent.Count==writes);
        }
        finally
        {
            server.StandardInput.Close();
            if (!server.WaitForExit(5000)) { server.Kill(); server.WaitForExit(); }
        }
        check("MCP live protocol: server exits cleanly",server.ExitCode==0 && string.IsNullOrEmpty(errors.Result));
    }
}
