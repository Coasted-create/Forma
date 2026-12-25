using System.Reflection;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Forma;

/// <summary>Runs the actual Forma constructor and Dispose with in-process service doubles.</summary>
internal static class PluginSmokeTests
{
    internal sealed class Host(string scratch)
    {
        public readonly List<string> Readers = [];
        public readonly Dictionary<string, Delegate> Endpoints = [];
        public readonly HashSet<string> Subscriptions = [];
        public readonly List<string> Calls = [];
        public readonly Dictionary<string, CommandInfo> Commands = [];
        private readonly Dictionary<Type, object> _services = [];
        public object Get(Type type, string? name = null)
        {
            if (name == null && _services.TryGetValue(type, out var value)) return value;
            var instance = DispatchProxy.Create(type, typeof(Service));
            ((Service)instance).Environment = this;
            ((Service)instance).Channel = name;
            if (name == null) _services.Add(type, instance);
            return instance;
        }
        public string Folder => scratch;
    }
    public class Service : DispatchProxy
    {
        internal Host Environment = null!;
        internal string? Channel;
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method == null) throw new InvalidOperationException();
            var host = Environment;
            var name = method.Name;
            host.Calls.Add(name);
            if (name.StartsWith("add_")) { host.Subscriptions.Add(name[4..]); return null; }
            if (name.StartsWith("remove_")) { host.Subscriptions.Remove(name[7..]); return null; }
            switch (name)
            {
                case "GetIpcSubscriber": host.Readers.Add((string)args![0]!); return host.Get(method.ReturnType, (string)args[0]!);
                case "GetIpcProvider": return host.Get(method.ReturnType, (string)args![0]!);
                case "RegisterFunc": host.Endpoints.Add(Channel!, (Delegate)args![0]!); return null;
                case "UnregisterFunc": host.Endpoints.Remove(Channel!); return null;
                case "GetPluginConfig": return null;
                case "get_UiLanguage": return "de";
                case "get_IsInFrameworkUpdateThread": return true;
                case "GetPluginConfigDirectory": return host.Folder;
                case "AddHandler": host.Commands.Add((string)args![0]!, (CommandInfo)args[1]!); return true;
                case "RemoveHandler": return host.Commands.Remove((string)args![0]!);
                case "InvokeFunc": throw new InvalidOperationException("Unexpected IPC call " + Channel);
            }
            if (method.ReturnType == typeof(void)) return null;
            if (method.ReturnType.IsInterface) return host.Get(method.ReturnType);
            return method.ReturnType.IsValueType ? Activator.CreateInstance(method.ReturnType) : null;
        }
    }

    internal static void Run(Action<string, bool> check, string root)
    {
        var old = Loc.Language;
        try
        {
            var host = new Host(Path.Combine(root, "host"));
            var ctor = typeof(Plugin).GetConstructors().Single();
            using (var plugin = (Plugin)ctor.Invoke(ctor.GetParameters().Select(x => host.Get(x.ParameterType)).ToArray()))
            {
                check("host: Forma identity and exact development build", plugin is IDalamudPlugin &&
                    typeof(Plugin).Assembly.GetName().Name == "Forma" && typeof(Plugin).Assembly.GetName().Version == new Version(3, 7, 1, 1));
                check("host: one Forma command, separate settings and UI", host.Commands.Keys.SequenceEqual(["/forma"]) &&
                    Loc.Language == "de" && plugin.Config.Version == Configuration.CurrentVersion && plugin.Window.WindowName.StartsWith("Forma"));
                check("host: only requested public Customize+ IPC calls registered", host.Readers.Count == 7 &&
                    host.Readers.ToHashSet().SetEquals(new[]{"General.GetApiVersion","General.IsValid","Profile.GetActiveProfileIdOnCharacter",
                        "Profile.GetByUniqueId","Profile.SetTemporaryProfileOnCharacter","Profile.DeleteTemporaryProfileByUniqueId","Profile.GetTemplates"}
                        .Select(label => "CustomizePlus." + label)));
                check("host: plugin subscriptions initialized", host.Subscriptions.SetEquals(["Update", "Draw", "LanguageChanged", "OpenMainUi", "OpenConfigUi"]));
                check("host: no native hooks or game access in unsupported process", !plugin.GameCompatible && plugin.CurrentActor() == null &&
                    !plugin.Speed.Listening && !plugin.Sculptor.Start() && !host.Calls.Any(c => c.StartsWith("HookFrom")));
                check("host: optional wardrobe safe by default", host.Endpoints.Count == 6 && host.Endpoints.ContainsKey("Forma.Closet.v1") &&
                    host.Endpoints.All(x => x.Key.StartsWith("Forma.")) &&
                    (int)host.Endpoints["Forma.ApiVersion"].DynamicInvoke()! == 1 &&
                    (bool)host.Endpoints["Forma.WearShape"].DynamicInvoke("A")! == false &&
                    (bool)host.Endpoints["Forma.TakeShapeOff"].DynamicInvoke()! == false &&
                    ((List<string>)host.Endpoints["Forma.GetShapes"].DynamicInvoke()!).Count == 0);
                var command = host.Commands["/forma"];
                command.Handler("/forma", "");
                check("host: /forma opens", plugin.Window.IsOpen);
                command.Handler("/forma", "stop");
                check("host: /forma stop closes", !plugin.Window.IsOpen && !plugin.Sculptor.Active);
                command.Handler("/forma", "closet");
                check("host: pairing shortcut does not grant access or start a preview",
                    plugin.Window.IsOpen && !plugin.Sculptor.Active && !plugin.Config.AllowWardrobe);
                command.Handler("/forma", "reset");
                check("host: /forma reset without session", plugin.Window.IsOpen && !plugin.Sculptor.CleanupPending);
            }
            check("host: unload releases command, subscriptions and IPC", host.Subscriptions.Count == 0 && host.Endpoints.Count == 0 && host.Commands.Count == 0);
            check("host: lifecycle does not write profiles or invoke other plugins", !host.Calls.Contains("InvokeFunc") && !Directory.Exists(host.Folder));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.ToString());
            check("host: isolated constructor and unload", false);
        }
        finally { Loc.SetLanguage(old); }
    }
}
