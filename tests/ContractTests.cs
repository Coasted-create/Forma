using System.Reflection;
using System.Runtime.Loader;
using System.Numerics;
using Forma;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class ContractTests
{
    // The test uses Customize+'s real template loader and copy constructor. No Customize+
    // service is constructed and no template is registered in a real plugin instance.
    private sealed class TestTemplates<T> where T : class
    {
        public List<T> Templates { get; } = [];
        public bool FailAfterRegistration = false;
        public T Clone(T input, string name, bool handlePath)
        {
            if (handlePath) throw new InvalidOperationException();
            var value = (T)typeof(T).GetConstructor([typeof(T)])!.Invoke([input]);
            typeof(T).GetProperty("Name")!.SetValue(value, name);
            Templates.Add(value);
            if (FailAfterRegistration) throw new IOException();
            return value;
        }
    }

    internal static void Run(Action<string, bool> check, string[] args)
    {
        int i = Array.IndexOf(args, "--contract");
        if (i < 0) return;
        var folder = Path.GetFullPath(args[i + 1]);
        var context = new AssemblyLoadContext("Forma.ContractTests", true);
        context.Resolving += (_, name) =>
        {
            if (name.Name is "Newtonsoft.Json" or "Dalamud" or "FFXIVClientStructs")
                return AssemblyLoadContext.Default.LoadFromAssemblyName(name);
            var file = Path.Join(folder, name.Name + ".dll");
            return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        };
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        try
        {
            var cp = context.LoadFromAssemblyPath(Path.Combine(folder, "CustomizePlus.dll"));
            Assembly Dep(string name) => context.Assemblies.FirstOrDefault(x => x.GetName().Name == name) ?? context.LoadFromAssemblyPath(Path.Combine(folder, name + ".dll"));
            var ec = Dep("ECommonsLite");
            var manager = cp.GetType("CustomizePlus.Profiles.ProfileManager", true)!;
            var profile = cp.GetType("CustomizePlus.Profiles.Data.Profile", true)!;
            var cplus = cp.GetType("CustomizePlus.CustomizePlus", true)!;
            var instance = ec.GetType("ECommonsLite.ECommonsLiteMain", true)!.GetField("Instance");
            check("contract: exact Customize+ and ECommonsLite assemblies", cp.ManifestModule.ModuleVersionId == ProfileObserver.Supported && ec.ManifestModule.ModuleVersionId == ProfileObserver.Commons && instance != null);
            var service = cplus.GetField("_services", flags)!.FieldType;
            var resolve = service.GetMethods(flags).Single(m => m.Name == "GetService" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);
            check("contract: existing service and editor state", resolve.MakeGenericMethod(manager).ReturnType == manager &&
                manager.GetField("_configuration", flags)!.FieldType.GetProperty("PluginEnabled")?.PropertyType == typeof(bool) &&
                manager.GetField("_templateEditorManager", flags)!.FieldType.GetProperty("IsEditorActive")?.PropertyType == typeof(bool));
            var actorType = Nullable.GetUnderlyingType(manager.GetField("_gameObjectService", flags)!.FieldType.GetMethod("GetActorByObjectIndex", flags)!.ReturnType)!;
            var getId = actorType.GetMethod("GetIdentifier", flags)!;
            var id = getId.ReturnType;
            check("contract: identity, address and world-aware temporary matching",
                actorType.GetField("Address", flags)?.FieldType == typeof(nint) && actorType.GetProperty("Valid")?.PropertyType == typeof(bool) &&
                getId.GetParameters().Single().ParameterType == manager.GetField("_actorManager", flags)!.FieldType &&
                id.GetProperty("IsValid")?.PropertyType == typeof(bool) && id.GetMethod("CreatePermanent", flags)?.ReturnType == id &&
                id.GetMethod("Matches", flags)?.GetParameters().Single().ParameterType == id);
            check("contract: profile list and enabled ordering", manager.GetField("Profiles", flags)!.FieldType.GenericTypeArguments.Single() == profile &&
                manager.GetMethod("GetEnabledProfilesByActor", flags)!.GetParameters().Single().ParameterType == id &&
                profile.GetProperty("Priority")?.PropertyType == typeof(int) && profile.GetProperty("IsTemporary")?.PropertyType == typeof(bool) &&
                profile.GetProperty("UniqueId")?.PropertyType == typeof(Guid) && profile.GetProperty("Characters")?.PropertyType.GenericTypeArguments.Single() == id);
            var ipc = cp.GetType("CustomizePlus.Api.CustomizePlusIpc", true)!;
            var expected = new Dictionary<string, (Type type, Type[] args)>
            {
                ["GetApiVersion"] = (typeof((int, int)), []),
                ["IsValid"] = (typeof(bool), []),
                ["GetActiveProfileIdOnCharacter"] = (typeof((int, Guid?)), [typeof(ushort)]),
                ["GetProfileByUniqueId"] = (typeof((int, string)), [typeof(Guid)]),
                ["DeleteTemporaryProfileByUniqueId"] = (typeof(int), [typeof(Guid)]),
                ["SetTemporaryProfileOnCharacter"] = (typeof((int, Guid?)), [typeof(ushort), typeof(string)]),
                ["GetTemplates"] = (typeof((int, List<(Guid, string, List<(string, Vector3, Vector3, Vector3, bool, bool, bool, Vector3, bool)>, bool)>)), [typeof(Guid)])
            };
            foreach (var (name, (type, parameters)) in expected)
            {
                var m = ipc.GetMethod(name, flags);
                check("contract: " + name, m?.ReturnType == type && m.GetParameters().Select(p => p.ParameterType).SequenceEqual(parameters));
            }
            // Only pure conversion code runs here. Never construct CustomizePlus, any service or an actual IPC provider.
            var helper = cp.GetType("CustomizePlus.Core.Helpers.Base64Helper", true)!;
            var template = cp.GetType("CustomizePlus.Templates.Data.Template", true)!;
            var v = new TransformValue(new(.001f, -.002f, .003f), new(2, -4, 6), new(.8f, 1, 1.3f));
            var input = new JObject();
            v.Write(input, "j_kao");
            input["j_kao"]!["ChildScaleIndependent"] = true;
            input["j_kao"]!["ChildScaling"] = TransformValue.Json(new Vector3(1.2f));
            input["j_kao"]!["PropagateRotation"] = true;
            var single = new TransformValue(new(.002f, 0, 0), new(0, 7, 0), Vector3.One);
            single.Write(input, "j_kosi");
            TransformValue.Identity.Write(input, "j_kubi");
            var tail = new TransformValue(default, new(0,72,0), new(1,1,.62f));
            tail.Write(input, "n_sippo_a");
            var a = input["n_sippo_a"]!;
            a["PropagateRotation"] = a["PropagateScale"] = a["ChildScaleIndependent"] = true;
            a["ChildScaling"] = TransformValue.Json(new Vector3(.62f));
            bool TailMatches(JObject data) => data["n_sippo_a"] is JObject bone &&
                TransformValue.Read(bone) == tail && (bool?)bone["PropagateRotation"] == true &&
                (bool?)bone["PropagateScale"] == true && (bool?)bone["ChildScaleIndependent"] == true &&
                TransformValue.Vec(bone["ChildScaling"],1) == new Vector3(.62f);
            object?[] data = [ShapeCodec.Template("Form ä", input), null];
            var version = (byte)helper.GetMethod("ImportFromBase64")!.Invoke(null, data)!;
            check("actual Customize+ import decoder accepts Forma version 7", version == 7 && ((string)data[1]!).Contains("Form ä"));
            var obj = template.GetMethod("Load")!.Invoke(null, [JObject.Parse((string)data[1]!)]);
            var serialized = (string)helper.GetMethod("ExportTemplateToBase64")!.Invoke(null, [obj])!;
            var output = ShapeCodec.ParseObject(ShapeCodec.Read(serialized).Output);
            check("actual Customize+ Template.Load and re-export round-trip all transforms", TransformValue.Read(output["j_kao"]) == v &&
                (bool)output["j_kao"]!["ChildScaleIndependent"]! && (bool)output["j_kao"]!["PropagateRotation"]! &&
                (float)output["j_kao"]!["ChildScaling"]!["X"]! == 1.2f);
            check("actual Customize+ templates support single-axis changes", TransformValue.Read(output["j_kosi"]) == single);
            check("actual Customize+ templates retain extended tail bend and independent spacing", TailMatches(output));
            var templateManager = cp.GetType("CustomizePlus.Templates.TemplateManager", true)!;
            check("direct transfer: template manager and clone signatures match the installed build",
                manager.GetField("_templateManager", flags)?.FieldType == templateManager &&
                templateManager.GetProperty("Templates")?.PropertyType.GenericTypeArguments.Single() == template &&
                templateManager.GetMethod("Clone", [template, typeof(string), typeof(bool)])?.ReturnType == template);
            var testService = typeof(TestTemplates<>).MakeGenericType(template);
            var sink = Activator.CreateInstance(testService)!;
            var saved = input.ToString(Formatting.None);
            TemplateResult Send(string name, string? content = null) => TemplateTransfer.Import(sink, template, name, content ?? saved);
            var registered = (System.Collections.IList)testService.GetProperty("Templates")!.GetValue(sink)!;
            check("direct transfer: unique new saved template", Send("Form ä") == TemplateResult.Created && registered.Count == 1);
            var first = registered[0]!;
            var direct = ShapeCodec.ParseObject(ShapeCodec.Read((string)helper.GetMethod("ExportTemplateToBase64")!.Invoke(null, [first])!).Output);
            check("direct transfer: real template copy preserves saved transforms and child settings",
                TransformValue.Read(direct["j_kao"]) == v && TransformValue.Read(direct["j_kosi"]) == single &&
                (bool)direct["j_kao"]!["ChildScaleIndependent"]! && (bool)direct["j_kao"]!["PropagateRotation"]!);
            check("direct transfer: refuse duplicates, paths, malformed and empty presets before registering",
                Send("FORM Ä") == TemplateResult.Duplicate && Send("../shape") == TemplateResult.InvalidName &&
                Send("broken", "oops") == TemplateResult.Unavailable && Send("blank", "{}") == TemplateResult.Empty &&
                registered.Count == 1 && ReferenceEquals(first, registered[0]));
            testService.GetField("FailAfterRegistration")!.SetValue(sink, true);
            check("direct transfer: no retry or replacement on late failure", Send("Other") == TemplateResult.Unconfirmed &&
                registered.Count == 2 && Send("Other") == TemplateResult.Duplicate && ReferenceEquals(first, registered[0]));
            var dto = cp.GetType("CustomizePlus.Api.Data.IPCCharacterProfile", true)!;
            var payload = new JObject { ["Bones"] = input };
            var json = payload.ToString(Formatting.None);
            var value = JsonConvert.DeserializeObject(json, dto)!;
            var pair = dto.GetMethod("ToFullProfile")!.Invoke(null, [value, true])!;
            var temporary = pair.GetType().GetField("Item1")!.GetValue(pair);
            var copy = dto.GetMethod("FromFullProfile")!.Invoke(null, [temporary]);
            var emitted = JsonConvert.SerializeObject(copy, new JsonSerializerSettings { DefaultValueHandling = DefaultValueHandling.Ignore });
            check("actual Customize+ omits zero components", ShapeCodec.ParseObject(emitted)["Bones"]!["j_kosi"]!["Translation"]!["Y"] == null);
            var actual = ShapeCodec.Baseline(emitted);
            check("actual Customize+ IPC retains extended tail bend and independent spacing", TailMatches(actual));
            check("actual Customize+ IPC single-axis edits and identity", TransformValue.Read(actual["j_kosi"]) == single && TransformValue.Read(actual["j_kubi"]) == TransformValue.Identity);
            check("actual Customize+ IPC conversion round-trip retains child settings", TransformValue.Read(actual["j_kao"]) == v && (bool)actual["j_kao"]!["ChildScaleIndependent"]!);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.ToString());
            check("contract: no loader errors", false);
        }
        finally { context.Unload(); }
    }
}
