using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Dalamud.Plugin.Services;

namespace Forma;

/// <summary>Observe Cammy's public FreeCam state. Only an explicit toggle dispatches a command.</summary>
internal sealed class CammyBridge(ICommandManager commands, Func<Assembly?> locate)
{
    internal CammyBridge(ICommandManager commands) : this(commands, FindCammy) { }

    // Keep a getter callable across collections while its owner is alive, without
    // making an unloaded plugin (or its collectible load context) a GC root.
    private readonly ConditionalWeakTable<Assembly, Func<bool>> _getters = new();
    private WeakReference<Func<bool>>? _current;
    internal bool Loaded { get; private set; }
    internal bool Known => Read() != null;
    internal bool Active => Read() == true;
    internal bool BlocksCamera => Loaded && Read() != false;

    private static Assembly? FindCammy()
    {
        var contexts = AssemblyLoadContext.All;
        return AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(a =>
            !a.IsDynamic && a.FullName?.StartsWith("Cammy,", StringComparison.Ordinal) == true &&
            AssemblyLoadContext.GetLoadContext(a) is { } context && contexts.Contains(context));
    }

    internal void Refresh(bool loaded)
    {
        Loaded = loaded;
        _current = null;
        if (!loaded) return;
        try
        {
            if (locate() is not { } assembly) return;
            var getter = _getters.GetValue(assembly, static owner =>
            {
                var type = owner.GetType("Cammy.FreeCam", false, false);
                if (type is not { IsPublic: true } || type.Assembly != owner ||
                    type.GetProperty("Enabled", BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                        ?.GetMethod is not { IsPublic: true, IsStatic: true } method ||
                    method.ReturnType != typeof(bool) || method.GetParameters().Length != 0)
                    throw new MissingMemberException("Cammy.FreeCam.Enabled");
                return method.CreateDelegate<Func<bool>>();
            });
            _current = new(getter);
        }
        catch (Exception) { _current = null; } // Missing, ambiguous or changing build.
    }

    private bool? Read()
    {
        if (_current == null || !_current.TryGetTarget(out var getter)) return null;
        try { return getter(); }
        catch (Exception) { _current = null; return null; }
    }

    internal bool CanToggle
    {
        get
        {
            try
            {
                // Recheck the command owner in case another plugin took the name on reload.
                return Known && _current != null && _current.TryGetTarget(out var getter) &&
                    commands.Commands.TryGetValue("/cammy", out var entry) && entry.Handler.HasSingleTarget &&
                    entry.Handler.Method.Module.Assembly == getter.Method.Module.Assembly;
            }
            catch (Exception) { return false; }
        }
    }

    internal bool Toggle()
    {
        if (!CanToggle) return false;
        try { return commands.ProcessCommand("/cammy freecam"); }
        catch (Exception) { return false; }
    }
}
