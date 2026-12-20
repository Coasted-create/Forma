using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Forma;
using Forma.Model;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class LanguageTests
{
    internal static void Run(Action<string, bool> check, string[] args)
    {
        string old = Loc.Language;
        try
        {
            Loc.SetLanguage("de");
            using var stream = typeof(Loc).Assembly.GetManifestResourceStream("Forma.Lang.de.json")!;
            using var reader = new StreamReader(stream);
            var german = ShapeCodec.ParseObject(reader.ReadToEnd()).ToObject<Dictionary<string, string>>()!;
            check("i18n: embedded German dictionary, stable ImGui identifiers", Loc.Language == "de" && german.Count == Loc.Count &&
                Loc.T("Direct##id") == "Direkt##id" && Loc.T("##private") == "##private" && Loc.T("custom_id") == "custom_id");
            var arguments = new Regex(@"\{\d+[^}]*\}");
            check("i18n: all translated format arguments valid", german.All(p => !string.IsNullOrWhiteSpace(p.Value) &&
                CompositeFormat.Parse(p.Key).MinimumArgumentCount == CompositeFormat.Parse(p.Value).MinimumArgumentCount &&
                arguments.Matches(p.Key).Select(m => m.Value).Order().SequenceEqual(arguments.Matches(p.Value).Select(m => m.Value).Order())));
            check("i18n: all reference bone names localized", SculptBones.Table.Count >= 270 && SculptBones.Table.Values.All(x => german.ContainsKey(x.Display)));
            var panels = typeof(SculptWindow).GetNestedType("Panel", BindingFlags.NonPublic)!;
            check("i18n: modes, tools, axis spaces, panels and brush operations", new[]{typeof(EditorMode),typeof(EditSide),typeof(AxisSpace),typeof(BrushTool),
                typeof(BrushReach),typeof(Operation),panels}.All(t => Enum.GetNames(t).All(german.ContainsKey)));
            check("i18n: reference landmarks and styles", ReferenceFit.Face.Concat(ReferenceFit.Body).All(x => german.ContainsKey(x.Label)) &&
                ((string[])typeof(SculptWindow).GetField("Styles", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!).All(german.ContainsKey));
            var display = typeof(SculptWindow).GetMethod("SliderLabel", BindingFlags.Static | BindingFlags.NonPublic)!;
            foreach (string language in new[] { "de", "en" })
            {
                Loc.SetLanguage(language);
                var names = Sculptor.Sliders.Select(s => (string)display.Invoke(null, [s.Key])!).ToArray();
                check("i18n: distinct names for every slider (" + language + ")", names.Distinct().Count() == names.Length);
            }
            Loc.SetLanguage("unknown");
            check("i18n: English fallback", Loc.Language == "en" && Loc.T("Direct") == "Direct");
            int source = Array.IndexOf(args, "--source");
            if (source >= 0)
            {
                var files = Directory.EnumerateFiles(Path.Combine(args[source + 1], "src"), "*.cs", SearchOption.AllDirectories);
                var pattern = new Regex("""(?:Loc\.[TF]|SetNote|Checkpoint|BeginGesture|PreviewException|Fail)\(\s*("(?:[^"\\]|\\.)*")""");
                var keys = files.SelectMany(f => pattern.Matches(File.ReadAllText(f)).Select(m => JsonConvert.DeserializeObject<string>(m.Groups[1].Value)!))
                    .Select(k => k.Split("##")[0]).Where(k => k.Length > 0).Distinct().ToList();
                var missing = keys.Where(k => !german.ContainsKey(k)).ToArray();
                if (missing.Length > 0) Console.WriteLine("Missing: " + string.Join(" / ", missing));
                check($"i18n: {keys.Count} static source keys covered", keys.Count > 400 && missing.Length == 0);
                var manifest = ShapeCodec.ParseObject(File.ReadAllText(Path.Combine(args[source + 1], "Forma.json")));
                check("manifest: unique Forma identity, assembly and API level match", manifest.Value<string>("InternalName") == "Forma" &&
                    manifest.Value<string>("AssemblyVersion") == typeof(Plugin).Assembly.GetName().Version!.ToString() &&
                    manifest.Value<int>("DalamudApiLevel") == 15);
            }
        }
        finally { Loc.SetLanguage(old); }
        bool fetched = false;
        byte[] Bytes(string path) { fetched = true; return [1, 2, 3]; }
        check("model source: normalized virtual names", LiveModels.Clean(@"|collection|CHARA\HUMAN\Example.MDL") == "chara/human/example.mdl");
        check("model source: no remote, traversal or non-model reads", ModelSource.Read(@"\\remote\mods\foo.mdl", Bytes, 32) == null &&
            ModelSource.Read("//remote/example.mdl", Bytes, 32) == null && ModelSource.Read(@"../foo.mdl", Bytes, 32) == null &&
            ModelSource.Read("chara/other.tex", Bytes, 32) == null && !fetched);
        check("model source: byte budget enforced", ModelSource.Read("chara/file.mdl", Bytes, 2) == null &&
            ModelSource.Read("chara/file.mdl", Bytes, 3)?.Length == 3);
    }
}
