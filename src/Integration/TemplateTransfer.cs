using System.Collections;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

internal enum TemplateResult { Created, Duplicate, InvalidName, Empty, Unavailable, Unconfirmed }

/// <summary>
/// Customize+ 2.2.1.3 has no template creation IPC. Only the local, confirmed Presets action may
/// use its version-pinned import path. No profile writes, template replacements or cached services.
/// </summary>
internal static class TemplateTransfer
{
    internal static string Suggest(string name) =>
        ShapeCodec.CleanName(name.Replace('/', '-').Replace('\\', '-'));

    internal static TemplateResult Create(Sculptor editor, SculptShape shape, string name)
    {
        try
        {
            if (!editor.Active || !editor.StorageReady || !editor.Available || editor.Paused ||
                editor.Actor is not { IsLocal: true } actor || editor.Local != actor ||
                !editor.Library.Shapes.Contains(shape)) return TemplateResult.Unavailable;

            var profiles = ProfileObserver.ResolveManager();
            var state = ProfileObserver.Observe(profiles, actor);
            if (!state.Enabled || state.EditorActive || state.Temporary != editor.Preview.Owned)
                return TemplateResult.Unavailable;
            var manager = profiles.GetType().GetField("_templateManager", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(profiles)!;
            var assembly = profiles.GetType().Assembly;
            if (manager.GetType() != assembly.GetType("CustomizePlus.Templates.TemplateManager"))
                return TemplateResult.Unavailable;
            return Import(manager, assembly.GetType("CustomizePlus.Templates.Data.Template", true)!, name, shape.Output);
        }
        catch (Exception) { return TemplateResult.Unavailable; }
    }

    // Deserialize with the plugin's own template loader. Its Newtonsoft assembly may be isolated.
    internal static object Load(Type type, string name, string output)
    {
        var data = ShapeCodec.TemplateData(name, ShapeCodec.ParseObject(output));
        var load = type.GetMethod("Load", BindingFlags.Public | BindingFlags.Static)!;
        var jsonType = load.GetParameters().Single().ParameterType;
        if (jsonType.FullName != typeof(JObject).FullName || load.ReturnType != type)
            throw new InvalidDataException("Unexpected Customize+ loader.");
        var payload = jsonType == typeof(JObject) ? data :
            jsonType.GetMethod("Parse", [typeof(string)])!.Invoke(null, [data.ToString(Formatting.None)]);
        return load.Invoke(null, [payload])!;
    }

    internal static TemplateResult Import(object manager, Type type, string name, string output)
    {
        bool attempted = false;
        try
        {
            if (string.IsNullOrWhiteSpace(name) || name != Suggest(name) || name is "." or "..")
                return TemplateResult.InvalidName;
            var service = manager.GetType();
            var templates = service.GetProperty("Templates")!;
            var title = type.GetProperty("Name")!;
            var uniqueId = type.GetProperty("UniqueId")!;
            var bones = type.GetProperty("Bones")!;
            var clone = service.GetMethod("Clone", [type, typeof(string), typeof(bool)])!;
            if (clone.ReturnType != type || title.PropertyType != typeof(string) || uniqueId.PropertyType != typeof(Guid))
                return TemplateResult.Unavailable;
            object[] Items() => ((IEnumerable)templates.GetValue(manager)!).Cast<object>().ToArray();
            Guid Id(object t) => (Guid)uniqueId.GetValue(t)!;
            string Name(object t) => (string)title.GetValue(t)!;
            var before = Items();
            if (before.Any(t => string.Equals(Name(t).Trim(), name, StringComparison.OrdinalIgnoreCase)))
                return TemplateResult.Duplicate;

            var template = Load(type, name, output);
            // The clone constructor omits neutral bones. Preflight it without registering anything.
            var preview = type.GetConstructor([type])!.Invoke([template]);
            var expected = ((IDictionary)bones.GetValue(preview)!).Count;
            if (expected == 0) return TemplateResult.Empty;
            var keys = before.Select(Id).ToHashSet();
            attempted = true;
            var result = clone.Invoke(manager, [template, name, false])!;
            var after = Items();
            return Id(result) != Guid.Empty && !keys.Contains(Id(result)) && Name(result) == name &&
                after.Length == before.Length + 1 && after.Any(t => ReferenceEquals(t, result)) &&
                ((IDictionary)bones.GetValue(result)!).Count == expected
                ? TemplateResult.Created : TemplateResult.Unconfirmed;
        }
        catch (Exception)
        {
            // Clone can register a template before a later save or notification fails. Never retry.
            return attempted ? TemplateResult.Unconfirmed : TemplateResult.Unavailable;
        }
    }
}
