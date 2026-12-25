using Forma;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class AssistantWorkspaceTests
{
    internal static void Run(Action<string, bool> check, string scratch, string[] args)
    {
        var parent = Path.Combine(scratch, "Forma's Ässistant", "Private projects");
        var tools = AssistantTools.Find();
        check("assistant: discovery creates no project", !Directory.Exists(parent));
        // Use an inert file to exercise paths even on machines without a CLI.
        var shell = Path.Combine(scratch, "PowerShell 7", "pwsh.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(shell)!);
        File.WriteAllText(shell, "");
        string Make(AssistantApp app) => AssistantWorkspace.Prepare(app, shell, parent);
        var codex = Make(AssistantApp.Codex);
        var claude = Make(AssistantApp.ClaudeCode);
        var desktop = Make(AssistantApp.ClaudeDesktop);
        var example = File.ReadAllText(Path.Combine(desktop, "claude-desktop.example.json"));
        var server = JObject.Parse(example)["mcpServers"]!["forma"]!;
        var json = JObject.Parse(File.ReadAllText(Path.Combine(claude, ".mcp.json")))["mcpServers"]!["forma"]!;
        var toml = File.ReadAllLines(Path.Combine(codex, ".codex", "config.toml"));
        string[] Launch(string folder) => ["-NoLogo", "-NoProfile", "-NonInteractive", "-File", Path.Combine(folder, "tools", "FormaMcp.ps1")];
        check("assistant: Claude Desktop has a matching clipboard example, no installed global configuration",
            example == AssistantWorkspace.DesktopConfig(desktop, shell) && (string?)server["command"] == shell &&
            server["args"]!.Values<string>().SequenceEqual(Launch(desktop)) &&
            !File.Exists(Path.Combine(desktop, "claude_desktop_config.json")));
        check("assistant: per-project Claude Code stdio configuration, no global settings",
            (string?)json["command"] == shell && (string?)json["type"] == "stdio" &&
            json["args"]!.Values<string>().SequenceEqual(Launch(claude)) &&
            !File.Exists(Path.Combine(claude, "AGENTS.md")) && !Directory.Exists(Path.Combine(claude, ".codex")));
        check("assistant: per-project Codex settings preserve spaces, quotes and Unicode",
            toml.SequenceEqual(["[mcp_servers.forma]", "command = " + JsonConvert.ToString(shell),
                "args = " + JsonConvert.SerializeObject(Launch(codex))]) &&
            !File.Exists(Path.Combine(codex, ".mcp.json")) && !File.Exists(Path.Combine(codex, "CLAUDE.md")));
        int source = Array.IndexOf(args, "--source");
        foreach (var (path, name) in new[] { (codex, "AGENTS.md"), (claude, "CLAUDE.md"), (desktop, "README.md") })
        {
            var instructions = File.ReadAllText(Path.Combine(path, name));
            check($"assistant: {name} explains version checks and non-applying tail requests",
                instructions.Contains("schemaCompatible") && instructions.Contains("validateOnly=true") &&
                instructions.Contains("\"preset\":\"shiba\"") && instructions.Contains("baseLocked"));
            check($"assistant: {name} has all tools and only four project files", new[] {
                "forma_status", "forma_controls", "forma_preview", "forma_view", "forma_undo" }.All(instructions.Contains) &&
                Directory.GetFiles(path, "*", SearchOption.AllDirectories).Length == 4);
            if (source >= 0)
                check($"assistant: {name} scripts exactly match packaged bytes", new[] { "FormaChat.ps1", "FormaMcp.ps1" }.All(file =>
                    File.ReadAllBytes(Path.Combine(path, "tools", file)).SequenceEqual(File.ReadAllBytes(Path.Combine(args[source + 1], "tools", file)))));
        }
        check("assistant: unchanged workspaces reused", Make(AssistantApp.Codex) == codex && Make(AssistantApp.ClaudeCode) == claude);
        var known = new AssistantTools(shell, Path.Combine(scratch, "codex.cmd"), Path.Combine(scratch, "claude.exe"), true);
        const string message = "Which permissions? & # ü";
        var starts = new List<System.Diagnostics.ProcessStartInfo>();
        var open = AssistantLaunch.Start(AssistantApp.Codex, AssistantAction.Open, known, message, parent, starts.Add);
        check("assistant: new Codex project and encoded unsent draft, no shell arguments",
            open.Outcome == AssistantOutcome.Chat && starts.Count == 1 && starts[0].Arguments.Length == 0 &&
            starts[0].FileName == "codex://new?path=" + Uri.EscapeDataString(codex) + "&prompt=" + Uri.EscapeDataString(message));
        starts.Clear();
        open = AssistantLaunch.Start(AssistantApp.ClaudeCode, AssistantAction.Open, known, message, parent, starts.Add);
        check("assistant: interactive Claude Code with only the project as working directory",
            open.Outcome == AssistantOutcome.Terminal && starts.Single().WorkingDirectory == claude &&
            starts[0].FileName == known.ClaudeCli && starts[0].Arguments.Length == 0 && starts[0].ArgumentList.Count == 0);
        starts.Clear();
        open = AssistantLaunch.Start(AssistantApp.Codex, AssistantAction.Open, known, message, parent, start =>
        {
            if (start.FileName.StartsWith("codex://", StringComparison.Ordinal)) throw new System.ComponentModel.Win32Exception();
            starts.Add(start);
        });
        check("assistant: a failed URL handler falls back to the terminal in this workspace",
            open.Outcome == AssistantOutcome.Terminal && starts.Single().WorkingDirectory == codex && starts[0].FileName == known.CodexCli);
        starts.Clear();
        open = AssistantLaunch.Start(AssistantApp.ClaudeCode, AssistantAction.Open, known with { ClaudeCli = null }, message, parent, starts.Add);
        var manual = AssistantLaunch.Start(AssistantApp.ClaudeDesktop, AssistantAction.Manual, known, message, parent, starts.Add);
        check("assistant: missing CLI and manual setup never launch a process", starts.Count == 0 &&
            open.Outcome == AssistantOutcome.Unavailable && manual.Project == desktop && manual.Installation == null);
        var persisted = JsonConvert.DeserializeObject<Configuration>(JsonConvert.SerializeObject(
            new Configuration { PreferredAssistant = AssistantApp.ClaudeCode }))!;
        check("assistant: preferred app roundtrips without session rights", persisted.PreferredAssistant == AssistantApp.ClaudeCode &&
            !JObject.FromObject(persisted).ContainsKey("ChatEdits"));
        string custom = Path.Combine(claude, ".mcp.json");
        File.WriteAllText(custom, "personal");
        var alternate = Make(AssistantApp.ClaudeCode);
        check("assistant: preserve user changes and reuse separate repaired project", alternate != claude &&
            File.ReadAllText(custom) == "personal" && Make(AssistantApp.ClaudeCode) == alternate &&
            !Directory.EnumerateDirectories(parent, ".setup-*").Any());
        try { AssistantWorkspace.Prepare(AssistantApp.Codex, "pwsh.exe", parent); check("assistant: reject relative program", false); }
        catch (InvalidDataException) { check("assistant: reject relative program", true); }
        if (args.Contains("--pipe"))
            check("assistant: locate PowerShell 7 for the integration test", tools.Shell != null);
    }
}
