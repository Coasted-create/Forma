using System.Collections.ObjectModel;
using System.Reflection;
using Dalamud.Game.Command;
using Dalamud.Plugin.Services;
using Forma;

// Public contract in an offline test assembly. No Cammy plugin is loaded.
namespace Cammy
{
    public static class FreeCam
    {
        internal static bool On, Fail;
        public static bool Enabled => Fail ? throw new InvalidOperationException() : On;
    }
}

internal static class CammyBridgeTests
{
    internal sealed class Commands : ICommandManager
    {
        internal readonly Dictionary<string, IReadOnlyCommandInfo> Entries = [];
        internal readonly List<string> Calls = [];
        internal bool Reject, Fail;

        ReadOnlyDictionary<string, IReadOnlyCommandInfo> ICommandManager.Commands => new(Entries);
        public bool ProcessCommand(string command)
        {
            Calls.Add(command);
            if (Fail) throw new InvalidOperationException();
            if (Reject) return false;
            Cammy.FreeCam.On = !Cammy.FreeCam.On;
            return true;
        }

        public void DispatchCommand(string command, string argument, IReadOnlyCommandInfo info) => throw new NotSupportedException();
        public bool AddHandler(string command, CommandInfo info) => throw new NotSupportedException();
        public bool RemoveHandler(string command) => throw new NotSupportedException();
    }

    internal static void Run(Action<string, bool> check)
    {
        Cammy.FreeCam.On = Cammy.FreeCam.Fail = false;
        var commands = new Commands();
        var registered = new CommandInfo((_, _) => throw new InvalidOperationException("Handler called directly."));
        commands.Entries.Add("/cammy", registered);
        var bridge = new CammyBridge(commands);
        bridge.Refresh(true);
        check("Cammy: a similarly named test type alone cannot enable the integration",
            bridge.Loaded && !bridge.Known && !bridge.CanToggle && !bridge.Toggle());

        Assembly? source = typeof(Cammy.FreeCam).Assembly;
        bridge = new CammyBridge(commands, () => source);
        bridge.Refresh(false);
        check("Cammy: absence leaves the camera free", !bridge.Loaded && !bridge.Active && !bridge.Toggle());
        bridge.Refresh(true);
        check("Cammy: inactive and registered", bridge.Loaded && bridge.Known && !bridge.Active && bridge.CanToggle);
        Cammy.FreeCam.On = true;
        check("Cammy: a change outside Forma is observed between refreshes", bridge.Active && commands.Calls.Count == 0);
        check("Cammy: one explicit toggle sends exactly the public command",
            bridge.Toggle() && !bridge.Active && commands.Calls.SequenceEqual(["/cammy freecam"]));

        commands.Entries.Clear();
        check("Cammy: removing the command suppresses dispatch immediately", bridge.Known && !bridge.CanToggle && !bridge.Toggle());
        commands.Entries["/cammy"] = new CommandInfo(Console.WriteLine);
        check("Cammy: an unrelated command owner is rejected", !bridge.Toggle() && commands.Calls.Count == 1);
        commands.Entries["/cammy"] = registered;
        Cammy.FreeCam.Fail = true;
        check("Cammy: unreadable state blocks a toggle", !bridge.Known && !bridge.Toggle());
        Cammy.FreeCam.Fail = false;
        check("Cammy: a failed binding stays closed until refresh", !bridge.Known && commands.Calls.Count == 1);
        bridge.Refresh(true);
        commands.Reject = true;
        check("Cammy: rejected command leaves state unchanged", !bridge.Toggle() && !bridge.Active);
        commands.Fail = true;
        check("Cammy: throwing command is not retried", !bridge.Toggle() && commands.Calls.Count == 3);

        source = typeof(CammyBridge).Assembly;
        bridge.Refresh(true);
        check("Cammy: missing property drops the old getter", bridge.Loaded && !bridge.Known && !bridge.Toggle());
        source = null;
        bridge.Refresh(true);
        check("Cammy: missing assembly is unknown while reported loaded", bridge.Loaded && !bridge.Known && !bridge.Toggle());
        source = typeof(Cammy.FreeCam).Assembly;
        Cammy.FreeCam.On = true;
        bridge.Refresh(true);
        check("Cammy: reload discovers active freecam", bridge.Known && bridge.Active);
        bridge.Refresh(false);
        check("Cammy: unload releases state without switching off freecam",
            !bridge.Loaded && !bridge.Active && !bridge.CanToggle && Cammy.FreeCam.On && commands.Calls.Count == 3);
        Cammy.FreeCam.On = false;
    }
}
