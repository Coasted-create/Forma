using System.Text;
using System.Text.Json.Nodes;
using Forma;

internal static class ClaudeDesktopSetupTests
{
    internal static void Run(Action<string, bool> check, string scratch)
    {
        string root = Path.Combine(scratch, "Local desktop Ä");
        string path = Path.Combine(root, "Claude", "claude_desktop_config.json");
        string parent = Path.Combine(root, "Assistant");
        string Shell(string version)
        {
            string file = Path.Combine(root, "PowerShell " + version, "pwsh.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "");
            return file;
        }
        var shell = Shell("7.5");
        var project = AssistantWorkspace.Prepare(AssistantApp.ClaudeDesktop, shell, parent);
        DesktopInstall Install() => ClaudeDesktopSetup.Install(path, project, shell);
        string[] Backups() => Directory.GetFiles(Path.GetDirectoryName(path)!, "*.bak");
        JsonNode Config() => JsonNode.Parse(File.ReadAllText(path))!;
        JsonNode Expected() => JsonNode.Parse(AssistantWorkspace.DesktopConfig(project, shell))!;
        check("desktop: explicit install can create a new local config with only Forma",
            !File.Exists(path) && Install() == DesktopInstall.Installed &&
            JsonNode.DeepEquals(Config(), Expected()) && Backups().Length == 0);
        const string other = """{"preferences":{"theme":"weiß","n":9007199254740993},"mcpServers":{"custom":{"args":["foo"],"command":"my-app"}}}""";
        File.WriteAllText(path, other, new UTF8Encoding(true));
        var original = File.ReadAllBytes(path);
        var merged = Install();
        var result = Config();
        var entry = result["mcpServers"]!["forma"];
        result["mcpServers"]!.AsObject().Remove("forma");
        check("desktop: merge keeps unrelated options and servers, retaining a byte-exact backup",
            merged == DesktopInstall.Installed && JsonNode.DeepEquals(entry, Expected()["mcpServers"]!["forma"]) &&
            JsonNode.DeepEquals(result, JsonNode.Parse(other)) && Backups().Length == 1 &&
            File.ReadAllBytes(Backups()[0]).SequenceEqual(original));
        var before = File.ReadAllBytes(path);
        check("desktop: matching entry is a no-op", Install() == DesktopInstall.Current &&
            File.ReadAllBytes(path).SequenceEqual(before) && Backups().Length == 1);
        shell = Shell("7.6");
        project = AssistantWorkspace.Prepare(AssistantApp.ClaudeDesktop, shell, parent);
        check("desktop: verified prior project updates without overwriting an earlier backup",
            Install() == DesktopInstall.Updated && JsonNode.DeepEquals(Config()["mcpServers"]!["forma"], Expected()["mcpServers"]!["forma"]) &&
            Backups().Length == 2 && Backups().Any(p => File.ReadAllBytes(p).SequenceEqual(before)) &&
            Backups().Any(p => File.ReadAllBytes(p).SequenceEqual(original)));
        bool Preserved(string json, DesktopInstall outcome)
        {
            File.WriteAllText(path, json);
            return Install() == outcome && File.ReadAllText(path) == json && Backups().Length == 2;
        }
        var custom = Config();
        custom["mcpServers"]!["forma"]!["env"] = new JsonObject { ["setting"] = "mine" };
        check("desktop: never replaces custom or unknown Forma servers",
            Preserved(custom.ToJsonString(), DesktopInstall.Conflict) &&
            Preserved("""{"mcpServers":{"forma":{"command":"mine"}}}""", DesktopInstall.Conflict));
        string[] invalid =
        [
            "", "{", "[]", "true", "null", """{"mcpServers":null}""", """{"mcpServers":[]}""",
            """{"McpServers":{}}""", """{"mcpServers":{"Forma":{}}}""",
            """{"mcpServers":{},"mcpServers":{}}""", """{"mcpServers":{"forma":{},"forma":{}}}""",
            """{"preferences":{"nested":1,"nested":2}}""", """{"unexpected":1,}"""
        ];
        check("desktop: reject duplicate, ambiguous, malformed and non-object settings",
            invalid.All(json => Preserved(json, DesktopInstall.Invalid)));
        string script = Path.Combine(project, "tools", "FormaMcp.ps1");
        File.AppendAllText(script, "# changed");
        check("desktop: no launch configuration for changed project scripts",
            Preserved(other, DesktopInstall.Invalid) && !Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*.tmp").Any());
    }
}
