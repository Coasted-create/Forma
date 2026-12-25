using Dalamud.Bindings.ImGui;

namespace Forma;

public sealed partial class SculptWindow
{
    private bool _assistantOpen, _assistantScrollTop;
    private Task<AssistantTools>? _assistantScan;
    private Task<AssistantLaunch>? _assistantLaunch;
    internal Func<AssistantApp, AssistantAction, AssistantTools, string, AssistantLaunch> LaunchAssistant { get; set; }
        = static (app, action, tools, message) => AssistantLaunch.Start(app, action, tools, message, AssistantWorkspace.Root);
    private Task<bool>? _assistantTest;
    private string? _testedSession;

    private static string StarterMessage => Loc.T("Use forma_status to check the plugin and MCP versions, schema compatibility and active permissions. Wait for my request before taking a picture or changing my character.");

    private void OpenAssistantSetup()
    {
        Go(Panel.Settings);
        _assistantOpen = _assistantScrollTop = true;
        if (_assistantScan == null || _assistantScan.IsFaulted) ScanTools();
    }

    private void ScanTools()
    {
        _assistantScan = Task.Run(AssistantTools.Find);
        _assistantLaunch = null;
    }

    private bool AssistantSetup(float s)
    {
        float width = Math.Max(1, ImGui.GetContentRegionAvail().X);
        if (!_assistantOpen)
        {
            if (Theme.Button(Loc.T("AI Assistant setup"), new(width, 32 * s), Theme.Kind.Primary)) OpenAssistantSetup();
            Wrapped(Theme.Muted, Loc.T("Connect Codex, Claude Code or Claude Desktop."));
            Theme.Divider();
            return false;
        }
        if (_assistantScrollTop) { ImGui.SetScrollY(0); _assistantScrollTop = false; }

        bool busy = _assistantLaunch is { IsCompleted: false };
        float button = Math.Max(1, (width - 12 * s) / 3);
        bool stack = button < ImGui.CalcTextSize("Claude Desktop").X + 10 * s;
        foreach (var app in new[] { AssistantApp.Codex, AssistantApp.ClaudeCode, AssistantApp.ClaudeDesktop })
        {
            if (app != AssistantApp.Codex && !stack) ImGui.SameLine(0, 6 * s);
            var label = app switch { AssistantApp.Codex => "Codex", AssistantApp.ClaudeCode => "Claude Code", _ => "Claude Desktop" };
            if (Theme.Button(label, new(stack ? width : button, 30 * s),
                app == Config.PreferredAssistant ? Theme.Kind.Primary : Theme.Kind.Secondary, enabled: !busy) &&
                app != Config.PreferredAssistant)
            {
                Config.PreferredAssistant = app;
                _assistantLaunch = null;
                _plugin.SaveConfig();
            }
        }

        Icons.Section(Loc.T("Allow this session"));
        ChatSettings(s);
        ShowConnection();
        if (!Sculptor.Available || Sculptor.Paused)
            Wrapped(Theme.Warn, Loc.T("Check Customize+ and resume live editing."));
        else if (_assistantScan is not { IsCompleted: true })
            Wrapped(Theme.Muted, Loc.T("Checking local tools…"));
        else if (!_assistantScan.IsCompletedSuccessfully)
        {
            _ = _assistantScan.Exception;
            Wrapped(Theme.Warn, Loc.T("Could not check installed tools."));
        }
        else if (_assistantScan.Result.Shell == null)
            Wrapped(Theme.Warn, Loc.T("Install PowerShell 7 for Windows, then check again. You may need to restart the game."));
        else
            LaunchControls(_assistantScan.Result, width, s, busy);

        StyleAndProtection();
        if (!busy && ImGui.SmallButton(Loc.T("Check again"))) { ScanTools(); _assistantTest = null; }
        if (!busy) ImGui.SameLine();
        if (ImGui.SmallButton(Loc.T("Close setup"))) _assistantOpen = false;
        return true;
    }

    private void ShowConnection()
    {
        if (Sculptor.AssistantSession is not { } session)
        {
            _assistantTest = null;
            Wrapped(Theme.Muted, Loc.T("Access is off. Choose edits, views or both above."));
            return;
        }
        if (_testedSession != session || _assistantTest == null)
        {
            _testedSession = session;
            _assistantTest = AssistantProbe.Check(session);
        }
        if (ImGui.SmallButton(Loc.T("Disconnect")))
        {
            Sculptor.DisableChat();
            _assistantTest = null;
            return;
        }
        if (Sculptor.AssistantContact)
            Wrapped(Theme.Good, Loc.T("An app read this session’s status or controls."));
        else if (!_assistantTest.IsCompleted)
            Wrapped(Theme.Muted, Loc.T("Testing…"));
        else if (_assistantTest.IsCompletedSuccessfully && _assistantTest.Result)
            Wrapped(Theme.Good, Loc.T("Forma is ready. Waiting for an app to check in."));
        else
        {
            _ = _assistantTest.Exception;
            Wrapped(Theme.Warn, Loc.T("No reply. Keep the editor open, finish any edits and test again."));
        }
    }

    private void LaunchControls(AssistantTools tools, float width, float s, bool busy)
    {
        var app = Config.PreferredAssistant;
        bool desktop = app == AssistantApp.ClaudeDesktop;
        bool available = app switch
        {
            AssistantApp.Codex => tools.CodexDesktop || tools.CodexCli != null,
            AssistantApp.ClaudeCode => tools.ClaudeCli != null,
            _ => true
        };
        var label = app switch
        {
            AssistantApp.Codex => Loc.T("Open Codex"),
            AssistantApp.ClaudeCode => Loc.T("Open Claude Code"),
            _ => Loc.T("Install in Claude Desktop")
        };
        if (desktop)
            Wrapped(Theme.Muted, Loc.T("Adds Forma to Claude Desktop settings. Existing settings are backed up before changes."));
        else if (!available)
            Wrapped(Theme.Warn, Loc.T("App not detected. Use manual setup to open the project yourself."));
        else
            Wrapped(Theme.Muted, Loc.F("Open a new chat here after each update to use Forma MCP {0}. Review the project trust prompt. No message is sent.", AssistantWorkspace.Version));

        void Begin(AssistantAction action)
        {
            var starter = StarterMessage;
            var start = LaunchAssistant;
            _assistantLaunch = Task.Run(() => start(app, action, tools, starter));
        }

        if (Theme.Button(busy ? Loc.T("Preparing…") : available ? label : Loc.T("Prepare workspace"),
            new(width, 32 * s), Theme.Kind.Primary, enabled: !busy))
            Begin(!available ? AssistantAction.Manual : desktop ? AssistantAction.InstallDesktop : AssistantAction.Open);

        if (_assistantLaunch is { IsFaulted: true })
        {
            _ = _assistantLaunch.Exception;
            Wrapped(Theme.Warn, Loc.T("Could not prepare the project. Check local folder permissions and free space."));
        }
        else if (_assistantLaunch is { IsCompletedSuccessfully: true } result)
            LaunchResult(result.Result, tools, desktop);

        if (ImGui.SmallButton(Loc.T("Copy starter message"))) Copy(() => StarterMessage);
        if (!busy && available && _assistantLaunch is not { IsCompletedSuccessfully: true })
        {
            ImGui.SameLine();
            if (ImGui.SmallButton(Loc.T("Manual setup"))) Begin(AssistantAction.Manual);
        }
        Theme.Divider();
    }

    private void LaunchResult(AssistantLaunch result, AssistantTools tools, bool desktop)
    {
        var info = result.Outcome switch
        {
            AssistantOutcome.Chat => Loc.T("Send the prepared message in Codex to check access."),
            AssistantOutcome.Terminal => Loc.T("Use the starter message in the terminal or type your own request."),
            AssistantOutcome.Desktop => result.Installation switch
            {
                DesktopInstall.Current => Loc.T("Already installed. Open Claude Desktop and ask for forma_status."),
                DesktopInstall.Installed or DesktopInstall.Updated =>
                    Loc.T("Installed. Fully restart Claude Desktop, then send the starter message."),
                DesktopInstall.Conflict => Loc.T("A different Forma entry already exists. Your settings were left untouched."),
                DesktopInstall.Invalid => Loc.T("Claude settings could not be read safely. Check the file or use manual setup."),
                _ => Loc.T("Could not install. Check the Claude settings folder or use manual setup.")
            },
            AssistantOutcome.Prepared => desktop ? Loc.T("Copy the server configuration and merge only forma into mcpServers.")
                : Loc.T("Open this folder as a local project and review the trust prompt."),
            _ => Loc.T("Could not open the app. Open the project folder manually.")
        };
        bool failed = result.Outcome is AssistantOutcome.Failed or AssistantOutcome.Unavailable ||
            result.Installation is DesktopInstall.Failed or DesktopInstall.Invalid or DesktopInstall.Conflict;
        Wrapped(failed ? Theme.Warn : Theme.Text, info);
        bool manual = failed || result.Outcome == AssistantOutcome.Prepared;
        if (manual || ImGui.TreeNode(Loc.T("Manual setup")))
        {
            Wrapped(Theme.Faint, result.Project);
            if (ImGui.SmallButton(Loc.T("Copy folder path"))) Copy(() => result.Project);
            if (desktop)
            {
                Wrapped(Theme.Muted, Loc.T("In Claude Desktop, open Settings → Developer → Edit Config. Review claude-desktop.example.json in this folder."));
                if (ImGui.SmallButton(Loc.T("Copy server configuration")))
                    Copy(() => AssistantWorkspace.DesktopConfig(result.Project, tools.Shell!));
                Wrapped(Theme.Muted, Loc.T("Save claude_desktop_config.json and fully restart Claude Desktop."));
            }
            if (!manual) ImGui.TreePop();
        }
    }
}
