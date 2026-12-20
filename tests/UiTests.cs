using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Forma;
using Forma.Model;

/// <summary>Isolated native ImGui context. No Dalamud service or game object is created.</summary>
internal static unsafe class UiTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Property(object target, string key, object value)
        => target.GetType().GetField("<" + key + ">k__BackingField", Private)!.SetValue(target, value);
    private static T Blank<T>() where T : class => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    public class FakeService : DispatchProxy
    {
        public ImFontPtr Face;
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name == "Push") { ImGui.PushFont(Face); return new FontScope(); }
            if (method?.Name == "get_UiLanguage") return "de";
            if (method?.Name == "get_IsAvailable") return true;
            return method!.ReturnType == typeof(void) || !method.ReturnType.IsValueType ? null : Activator.CreateInstance(method.ReturnType);
        }
    }
    private sealed class FontScope : IDisposable { public void Dispose() => ImGui.PopFont(); }

    private sealed class TestViewport : IEditorViewport
    {
        public bool Hidden { get; set; }
        public bool TextInput { get; set; }
        public bool OverGameUi { get; set; }
        public bool WorldToScreen(Vector3 p, out Vector2 point)
        {
            point = new(940 + p.X * 1000, 680 - (p.Y - 1) * 1000);
            return true;
        }
        public bool WorldToScreen(Vector3 p, out Vector2 point, out bool inBounds)
        {
            inBounds = true;
            return WorldToScreen(p, out point);
        }
        public SurfaceRay? ModelRay(Vector2 mouse, Vector3 position, Quaternion rotation, Vector3 scale)
            => new(new((mouse.X - 940) / 1000, 1 + (680 - mouse.Y) / 1000, 3), -Vector3.UnitZ);
    }

    internal static void Run(Action<string, bool> check, string root, string[] args)
    {
        var ctx = ImGui.CreateContext();
        var original = Icons.IconFont;
        var lang = Loc.Language;
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.LogFilename = null;
            io.DisplaySize = new(1024, 900);
            io.DeltaTime = 1f / 60;
            var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            var assets = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "dalamudAssets", "dev", "UIRes");
            var regular = Path.Combine(fonts, "segoeui.ttf");
            var bold = Path.Combine(fonts, "seguisb.ttf");
            var awesome = Path.Combine(assets, "FontAwesomeFreeSolid.otf");
            var ranges = stackalloc ushort[] { 0x20, 0xff, 0x2000, 0x22ff, 0 };
            var icons = stackalloc ushort[] { 0xe000, 0xf900, 0 };
            io.FontDefault = io.Fonts.AddFontFromFileTTF(regular, 17, default, ranges);
            var theme = Blank<Theme>();
            IFontHandle Handle(float height)
            {
                var fake = DispatchProxy.Create<IFontHandle, FakeService>();
                ((FakeService)(object)fake).Face = io.Fonts.AddFontFromFileTTF(bold, height, default, ranges);
                return fake;
            }
            Property(theme, "Title", Handle(32));
            Property(theme, "Heading", Handle(24));
            var iconFont = io.Fonts.AddFontFromFileTTF(awesome, 15, default, icons);
            Icons.IconFont = () => iconFont;
            byte* data;
            int tw, th;
            io.Fonts.GetTexDataAsRGBA32(0, &data, &tw, &th);
            var atlases = new nint[io.Fonts.Textures.Size];
            for (int i = 0; i < atlases.Length; i++)
            {
                io.Fonts.GetTexDataAsRGBA32(i, &data, &tw, &th);
                atlases[i] = (nint)data;
                io.Fonts.SetTexID(i, new ImTextureID((ulong)(i + 1)));
            }
            int w = tw, h = th;
            check("UI: native context and actual fonts", atlases.Length > 0 && atlases.All(ptr => ptr != 0) && w > 0 && h > 0 && Theme.S > 0);
            var config = new Configuration { Language = "de" };
            config.Migrate();
            var host = new TestEnvironment(Path.Combine(root, "ui"));
            using var e = new Sculptor(config, host);
            var pi = DispatchProxy.Create<IDalamudPluginInterface, FakeService>();
            var log = DispatchProxy.Create<IPluginLog, FakeService>();
            var p = Blank<Plugin>();
            Property(p, "Config", config);
            Property(p, "Modes", new EditorModeManager(config));
            Property(p, "Sculptor", e);
            Property(p, "PluginInterface", pi);
            Property(p, "Theme", theme);
            Property(p, "Log", log);
            Property(p, "Pictures", new ShapePictures(p));
            Property(p, "Camera", new FocusCamera(log, _ => 0));
            Property(p, "Speed", new AnimationSpeed(DispatchProxy.Create<IGameInteropProvider, FakeService>(), log, false));
            Property(p, "Keys", DispatchProxy.Create<IKeyState, FakeService>());
            var viewport = new TestViewport();
            var interactive = false;
            var window = new SculptWindow(p, viewport);
            Property(p, "Window", window);
            var nav = typeof(SculptWindow).GetField("_panel", Private)!;
            int capture = Array.IndexOf(args, "--screens");
            string? shots = capture < 0 ? null : Path.GetFullPath(args[capture + 1]);
            if (shots != null) Directory.CreateDirectory(shots);
            int width = 550, height = 780;
            int Frame(string? file = null)
            {
                io.DisplaySize = new(interactive ? 1260 : width + 16, height + 16);
                ImGui.NewFrame();
                window.PreDraw();
                ImGui.SetNextWindowPos(new(8, 8));
                ImGui.SetNextWindowSize(new(width, height));
                ImGui.Begin("Forma###FormaMain", ImGuiWindowFlags.NoCollapse);
                if (e.Active && interactive) window.DrawInteractive(new(e.Live), Theme.S);
                else if (e.Active) window.DrawPanels(new(e.Live), Theme.S);
                else window.Draw();
                ImGui.End();
                window.PostDraw();
                ImGui.Render();
                var draw = ImGui.GetDrawData().Handle;
                if (shots != null && file != null)
                    UiRenderer.Save(draw, atlases, w, h, Path.Combine(shots, file + ".png"));
                return draw->TotalVtxCount;
            }
            p.ApplyLanguage();
            Frame();
            check("UI: unsupported client welcome", Frame("Gesperrt") > 100);
            Property(p, "GameCompatible", true);
            Frame();
            check("UI: supported welcome with simulated local actor", Frame("Anfang") > 100 && e.Local == Provider.Player);
            Click(289, 219);
            check("UI: actual welcome button starts local session with no preview write", e.Active && host.Ipc.Sent.Count == 0);
            if (!e.Active) throw new InvalidOperationException(e.Note);
            e.Checkpoint("Hips");
            e.SetSlider("hips", .2f);
            e.Save("Test A");
            e.AddLayer("Details");
            typeof(SculptWindow).GetMethod("Select", Private)!.Invoke(window, ["j_f_hana", false]);
            var before = e.Document.Snapshot();
            foreach (var language in new[] { "de", "en" })
            {
                config.Language = language;
                p.ApplyLanguage();
                check("UI: status follows language without changing layer or preset names " + language,
                    e.Note == Loc.F("Saved {0} · v{1}", "Test A", 1) && e.Layer.Name == "Details" && e.Library.Shapes.Single().Name == "Test A");
                foreach (var (wide, tall) in new[] { (460, 390), (550, 780), (720, 850) })
                {
                    width = wide;
                    height = tall;
                    var ok = true;
                    nav.SetValue(window, Enum.ToObject(nav.FieldType, 0));
                    foreach (var mode in Enum.GetValues<EditorMode>())
                    {
                        p.Modes.Switch(mode);
                        Frame();
                        ok &= Frame(language + "-" + width + "-" + mode) > 400;
                    }
                    foreach (var panel in Enum.GetValues(nav.FieldType))
                    {
                        nav.SetValue(window, panel);
                        Frame();
                        ok &= Frame(language + "-" + width + "-" + panel) > 400;
                    }
                    check($"UI: {language} {wide}x{tall}, six modes and seven panels", ok);
                }
            }
            check("UI: rendering is non-destructive", before == e.Document.Snapshot() && host.Ipc.Sent.Count == 0);
            nav.SetValue(window, Enum.ToObject(nav.FieldType, 0));
            width = 720; height = 850;
            void Click(float x, float y)
            {
                io.AddMousePosEvent(x, y);
                Frame();
                io.AddMouseButtonEvent(0, true);
                Frame();
                io.AddMouseButtonEvent(0, false);
                Frame();
            }
            Frame();
            foreach (var mode in Enum.GetValues<EditorMode>())
            {
                Click(76 + 115 * (int)mode, 132);
                check($"UI: click {mode}, keep selection and layers", p.Modes.Mode == mode && e.Document.Snapshot() == before &&
                    (string?)typeof(SculptWindow).GetField("_selected", Private)!.GetValue(window) == "j_f_hana");
            }
            foreach (var panel in Enum.GetValues(nav.FieldType))
            {
                Click(64, 186 + 42 * (int)panel);
                check($"UI: click panel {panel}", panel.Equals(nav.GetValue(window)));
            }
            Click(534, 132);
            Frame();
            Click(480, 523);
            check("UI: sliders accept actual mouse input", e.SliderValue("mouth") > .05f);
            Click(676, 523);
            check("UI: slider reset and no other layer edits", e.SliderValue("mouth") == 0 && e.Document.Snapshot() == before);
            Click(65, 226);
            Frame();
            Click(456, 386);
            check("UI: layer names respond across row width", e.Layer == e.Document.Layers[0]);
            Click(463, 308);
            check("UI: return to top layer by name", e.Layer == e.Document.Layers[^1]);
            Click(240, 88);
            check("UI: toolbar symmetry click", !config.Symmetry);
            interactive = true;
            window.IsOpen = true;
            var overlay = (LiveSurface)typeof(SculptWindow).GetField("_surface", Private)!.GetValue(window)!;
            var picker = new SurfacePicker();
            var mesh = new DecodedMesh
            {
                Positions = [-.08f, .96f, .12f, .08f, .96f, .12f, .08f, 1.04f, .12f, -.08f, 1.04f, .12f],
                BoneNames = ["j_kosi"],
                BoneIndices = [0, 0, 0, 0],
                Weights = [1, 1, 1, 1],
                Indices = [0, 1, 2, 0, 2, 3]
            };
            if (!picker.Add(mesh, "body")) throw new InvalidDataException();
            Property(overlay, "Current", new LiveSurface.Result(picker, 1, 0, [], 1));
            void Hover(float x, float y)
            {
                io.AddMousePosEvent(x, y);
                Frame(); Frame(); Frame();
            }
            void Key(ImGuiKey key)
            {
                io.AddKeyEvent(key, true);
                Frame();
                io.AddKeyEvent(key, false);
                Frame();
            }
            void Drag(float x, float y, float dx, float dy, bool cancel = false)
            {
                Hover(x, y);
                io.AddMouseButtonEvent(0, true);
                Frame();
                io.AddMousePosEvent(x + dx, y + dy);
                Frame();
                if (cancel) Key(ImGuiKey.Escape);
                io.AddMouseButtonEvent(0, false);
                Frame(); Frame();
                for (int i = 0; i < 22; i++) Frame();
            }
            Frame();
            Click(534, 132);
            Frame();
            var hasSymmetry = config.Symmetry;
            config.Symmetry = true;
            var sliderStart = e.Document.Snapshot();
            Drag(370, 523, 120, 0, true);
            check("input: Escape cancels a held slider and blocks reactivation", sliderStart == e.Document.Snapshot() && !e.InGesture);
            if (e.Document.Snapshot() != sliderStart) e.Restore(sliderStart);
            config.Symmetry = hasSymmetry;
            Click(76, 132);
            check("input: active main window switches modes", p.Modes.Mode == EditorMode.Direct);
            viewport.TextInput = true;
            Key(ImGuiKey.Key4);
            check("input: chat or other text editing disables mode keys", p.Modes.Mode == EditorMode.Direct);
            viewport.TextInput = false;
            viewport.Hidden = true;
            Key(ImGuiKey.Key4);
            check("input: hidden game UI disables mode keys", p.Modes.Mode == EditorMode.Direct);
            viewport.Hidden = false;
            Key(ImGuiKey.Key4);
            check("input: active editor accepts bound key", p.Modes.Mode == EditorMode.Sculpt);
            config.Bindings[EditorAction.Direct] = new(ImGuiKey.F11);
            Key(ImGuiKey.Key1);
            check("input: remap releases old key", p.Modes.Mode == EditorMode.Sculpt);
            Key(ImGuiKey.F11);
            check("input: new key selects direct mode", p.Modes.Mode == EditorMode.Direct);
            config.For(EditorMode.Direct).Smart = false;
            e.ResetAll();
            viewport.OverGameUi = true;
            Drag(940, 680, 0, -8);
            check("input: game window over character excludes surface", !e.HasChanges);
            viewport.OverGameUi = false;
            Drag(1080, 680, 0, -8);
            check("input: dragging in empty space leaves camera free", !e.HasChanges);
            Key(ImGuiKey.Key3);
            check("input: editor without focus ignores mode shortcuts", p.Modes.Mode == EditorMode.Direct);
            var prior = e.History.Count;
            Drag(940, 680, 0, -8);
            check("input: ImGui drag on weighted triangle moves bone by projected distance",
                Math.Abs(e.Get("j_kosi").Move.Y - .008f) < .00001f && e.History.Count == prior + 1 && !e.InGesture);
            e.Update(Environment.TickCount64 + 200);
            check("input: real editor gesture reaches simulated temporary IPC", host.Ipc.Sent.Count == 1 &&
                Math.Abs(TransformValue.Read(ShapeCodec.Baseline(host.Ipc.Sent[0])["j_kosi"]).Move.Y - .008f) < .00001f);
            var directState = e.Document.Snapshot();
            Hover(940, 680);
            io.AddMouseButtonEvent(0, true);
            Frame();
            io.AddMousePosEvent(940, 674);
            Frame();
            var wasDragging = e.InGesture && directState != e.Document.Snapshot();
            viewport.TextInput = true;
            Frame();
            io.AddMouseButtonEvent(0, false);
            Frame();
            viewport.TextInput = false;
            for (int i = 0; i < 24; i++) Frame();
            check("input: opening game chat interrupts the active stroke", wasDragging && !e.InGesture && directState == e.Document.Snapshot());
            Drag(940, 680, 0, -8, true);
            check("input: Escape during drag restores document", directState == e.Document.Snapshot() && !e.InGesture);
            Click(190, 132);
            Drag(940, 680, 0, -6);
            check("input: point drag reuses selected bone", p.Modes.Mode == EditorMode.Points && Math.Abs(e.Get("j_kosi").Move.Y - .014f) < .0001f);
            Click(305, 132);
            Drag(1012, 680, 6, 0);
            check("input: precision axis projects drag", p.Modes.Mode == EditorMode.Precision && e.Get("j_kosi").Move.X > .004f);
            Click(420, 132);
            config.For(EditorMode.Sculpt).Brush = BrushTool.Inflate;
            Drag(940, 680, 1, 0);
            check("input: sculpt stroke inflates touched surface", p.Modes.Mode == EditorMode.Sculpt && e.Get("j_kosi").Size.X > 1);
            Click(650, 132);
            config.For(EditorMode.Custom).Custom = Tools.Surface | Tools.Sliders;
            config.For(EditorMode.Custom).Operation = Operation.Rotate;
            Drag(940, 680, 8, 0);
            check("input: custom combination rotates surface", p.Modes.Mode == EditorMode.Custom && e.Get("j_kosi").Turn.Length() > 1);
            Click(367, 89);
            check("UI: emergency button exits session", !e.Active && host.Ipc.Temporary == null);
            e.Stop();
        }
        finally { Icons.IconFont = original; Loc.SetLanguage(lang); ImGui.DestroyContext(ctx); }
    }
}
