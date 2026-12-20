using System.Collections;
using System.Reflection;
using System.Runtime.Loader;

namespace Forma;

/// <summary>
/// Read-only compatibility shim for the *exact* local Customize+ build. Its public IPC 6.4
/// cannot see a temporary profile. Use the same actor conversion and match as AddTemporaryProfile
/// (ProfileManager.cs, ff73361) before each write. No memory edits, subscriptions or retained service
/// references across reloads. Live preview changes use public IPC. Unknown layouts fail closed.
/// </summary>
internal static class ProfileObserver
{
    internal static readonly Guid Supported = new("03526fd5-f2de-4ab4-a110-2e53140511d3");
    internal static readonly Guid Commons = new("402f3040-f3a5-47d6-b4dd-6242e94d3194");
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Unavailable = "This Customize+ build cannot be inspected safely. Preview is disabled.";

    public static ProfileStatus Inspect(LocalActor local)
        => Observe(ResolveManager(), local);

    internal static object ResolveManager()
    {
        // ALC.Assemblies filters a full process assembly snapshot each time. Take
        // just one snapshot per check. Do not retain collectible plugin references.
        var all = AppDomain.CurrentDomain.GetAssemblies();
        var pairs = all.Where(a => a.FullName?.StartsWith("CustomizePlus,", StringComparison.Ordinal) == true).ToArray();
        if (pairs.Length != 1 || pairs[0].ManifestModule.ModuleVersionId != Supported)
            throw new PreviewException(Unavailable);
        var assembly = pairs[0];
        var context = AssemblyLoadContext.GetLoadContext(assembly);
        if (context == null || !AssemblyLoadContext.All.Contains(context)) throw new PreviewException(Unavailable);
        var ec = all.Single(x => x.FullName?.StartsWith("ECommonsLite,", StringComparison.Ordinal) == true &&
            AssemblyLoadContext.GetLoadContext(x) == context && x.ManifestModule.ModuleVersionId == Commons);
        var instance = ec.GetType("ECommonsLite.ECommonsLiteMain", true)!.GetField("Instance")!.GetValue(null);
        if (instance?.GetType() != assembly.GetType("CustomizePlus.CustomizePlus")) throw new PreviewException(Unavailable);
        var container = Field(instance!, "_services");
        var factory = container.GetType().GetMethods(Fields).Single(x => x.Name == "GetService" && x.IsGenericMethodDefinition && x.GetParameters().Length == 0);
        var manager = factory.MakeGenericMethod(assembly.GetType("CustomizePlus.Profiles.ProfileManager", true)!).Invoke(container, null)!;
        return manager;
    }

    internal static ProfileStatus Observe(object manager, LocalActor local)
    {
        if (!local.IsLocal) throw new PreviewException(Unavailable);
        var enabled = (bool)Property(Field(manager, "_configuration"), "PluginEnabled");
        var editor = (bool)Property(Field(manager, "_templateEditorManager"), "IsEditorActive");
        if (!enabled || editor) return new(null, null, editor, enabled);
        var objects = Field(manager, "_gameObjectService");
        var actor = Call(objects, "GetActorByObjectIndex", local.Index);
        if ((nint)Field(actor, "Address") != local.Address || !(bool)Property(actor, "Valid"))
            throw new PreviewException("The local character has changed or is unavailable.");
        var identifier = Call(actor, "GetIdentifier", Field(manager, "_actorManager"));
        if (!(bool)Property(identifier, "IsValid")) throw new PreviewException(Unavailable);
        var permanent = Call(identifier, "CreatePermanent");
        Guid? temporary = null;
        // Match disabled and hidden temporaries too. Customize+ removes them regardless of visibility.
        foreach (var profile in (IEnumerable)Field(manager, "Profiles"))
        {
            if (!(bool)Property(profile, "IsTemporary")) continue;
            var characters = (IList)Property(profile, "Characters");
            if (characters.Count != 1 || !(bool)Call(characters[0]!, "Matches", permanent)) continue;
            if (temporary.HasValue) throw new PreviewException(Unavailable);
            temporary = (Guid)Property(profile, "UniqueId");
            if (temporary == Guid.Empty) throw new PreviewException(Unavailable);
        }
        Guid? baseline = null;
        foreach (var profile in (IEnumerable)Call(manager, "GetEnabledProfilesByActor", identifier))
        {
            if ((bool)Property(profile, "IsTemporary")) continue;
            if (Property(profile, "ProfileType").ToString() != "Normal" || (int)Property(profile, "Priority") == int.MaxValue)
                throw new PreviewException(Unavailable);
            baseline = (Guid)Property(profile, "UniqueId");
            break;
        }
        return new(baseline, temporary, false, true);
    }

    private static object Field(object obj, string name)
        => obj.GetType().GetField(name, Fields)?.GetValue(obj) ?? throw new PreviewException(Unavailable);
    private static object Property(object obj, string name)
        => obj.GetType().GetProperty(name, Fields)?.GetValue(obj) ?? throw new PreviewException(Unavailable);
    private static object Call(object obj, string name, params object[] args)
        => obj.GetType().GetMethod(name, Fields)?.Invoke(obj, args) ?? throw new PreviewException(Unavailable);
}
