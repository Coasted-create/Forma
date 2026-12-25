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
        public float Zoom { get; set; } = 1;
        public bool LimitToPatch { get; set; }
        private static readonly Vector2 Nose = new(940, 100);
        public bool WorldToScreen(Vector3 p, out Vector2 point)
        {
            point = new(940 + p.X * 1000, 680 - (p.Y - 1) * 1000);
            point = Nose + (point - Nose) * Zoom;
            return !LimitToPatch || point.X >= 952;
        }
        public bool WorldToScreen(Vector3 p, out Vector2 point, out bool inBounds)
        {
            inBounds = WorldToScreen(p, out point);
            return true;
        }
        public SurfaceRay? ModelRay(Vector2 mouse, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            mouse = Nose + (mouse - Nose) / Zoom;
            return new(new((mouse.X - 940) / 1000, 1 + (680 - mouse.Y) / 1000, 3), -Vector3.UnitZ);
        }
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
            var cammyCommands = new CammyBridgeTests.Commands();
            cammyCommands.Entries.Add("/cammy", new Dalamud.Game.Command.CommandInfo((_, _) => { }));
            var cammy = new CammyBridge(cammyCommands, () => typeof(Cammy.FreeCam).Assembly);
            cammy.Refresh(true);
            Property(p, "Cammy", cammy);
            Property(p, "Speed", new AnimationSpeed(DispatchProxy.Create<IGameInteropProvider, FakeService>(), log, false));
            Property(p, "Keys", DispatchProxy.Create<IKeyState, FakeService>());
            var viewport = new TestViewport();
            var interactive = false;
            var window = new SculptWindow(p, viewport);
            var launchCalls = new List<(AssistantApp App, AssistantAction Action)>();
            window.LaunchAssistant = (app, action, _, _) =>
            {
                launchCalls.Add((app, action));
                return new(@"C:\Forma\Test", AssistantOutcome.Terminal);
            };
            var found = new AssistantTools(@"C:\Program Files\PowerShell\7\pwsh.exe", @"C:\Tools\codex.cmd", @"C:\Tools\claude.exe", true);
            Property(p, "Window", window);
            var nav = typeof(SculptWindow).GetField("_panel", Private)!;
            int capture = Array.IndexOf(args, "--screens");
            string? shots = capture < 0 ? null : Path.GetFullPath(args[capture + 1]);
            if (shots != null) Directory.CreateDirectory(shots);
            int width = 550, height = 780;
            ImDrawListPtr background = default;
            bool drawSibling = false;
            bool parentDisabled = false;
            int siblingClicks = 0;
            Vector2 siblingButton = default;
            static (int Disabled, int Items, ImGuiItemFlags Flags, float Alpha, int Vars, int Colors) SharedState()
            {
                var g = ImGui.GetCurrentContext();
                return (g.DisabledStackSize, g.ItemFlagsStack.Size, g.CurrentItemFlags, ImGui.GetStyle().Alpha,
                    g.StyleVarStack.Size, g.ColorStack.Size);
            }
            int Frame(string? file = null)
            {
                io.DisplaySize = new(interactive || drawSibling ? 1260 : width + 16, height + 16);
                ImGui.NewFrame();
                var incoming = SharedState();
                window.PreDraw();
                ImGui.SetNextWindowPos(new(8, 8));
                ImGui.SetNextWindowSize(new(width, height));
                ImGui.Begin("Forma###FormaMain", ImGuiWindowFlags.NoCollapse);
                if (parentDisabled)
                {
                    ImGui.BeginDisabled();
                    try
                    {
                        var parent = SharedState();
                        window.DrawPanels(new(e.Live), Theme.S);
                        if (parent != SharedState()) throw new InvalidOperationException("Forma changed the parent disabled state.");
                    }
                    finally { ImGui.EndDisabled(); }
                }
                else if (e.Active && interactive) window.DrawInteractive(new(e.Live), Theme.S);
                else if (e.Active) window.DrawPanels(new(e.Live), Theme.S);
                else window.Draw();
                ImGui.End();
                window.PostDraw();
                var outgoing = SharedState();
                if (incoming != outgoing)
                    throw new InvalidOperationException($"Forma leaked shared ImGui state in {nav.GetValue(window)}. Before {incoming}, after {outgoing}");
                if (drawSibling)
                {
                    ImGui.SetNextWindowPos(new(800, 8));
                    ImGui.SetNextWindowSize(new(300, 180));
                    ImGui.Begin("Independent window");
                    if (ImGui.Button("Test input")) siblingClicks++;
                    siblingButton = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f;
                    ImGui.End();
                }
                background = ImGui.GetBackgroundDrawList();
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
                    check($"UI: {language} {wide}x{tall}, six modes and eleven panels", ok);
                    var setup = typeof(SculptWindow).GetField("_assistantOpen", Private)!;
                    typeof(SculptWindow).GetField("_assistantScan", Private)!.SetValue(window,
                        Task.FromResult(found));
                    setup.SetValue(window, true);
                    foreach (var app in Enum.GetValues<AssistantApp>())
                    {
                        config.PreferredAssistant = app;
                        for (var index = 1; index <= 3; index++)
                        {
                            var outcome = index == 3 ? AssistantOutcome.Prepared : app switch
                            {
                                AssistantApp.Codex => AssistantOutcome.Chat,
                                AssistantApp.ClaudeCode => AssistantOutcome.Terminal,
                                _ => AssistantOutcome.Desktop
                            };
                            typeof(SculptWindow).GetField("_assistantLaunch", Private)!.SetValue(window, index == 1 ? null :
                                Task.FromResult(new AssistantLaunch($@"C:\Users\Player\AppData\Local\Forma\Assistant\{app}-3.7.1",
                                    outcome, app == AssistantApp.ClaudeDesktop ? DesktopInstall.Installed : null)));
                            Frame();
                            ok &= Frame($"{language}-{width}-Assistant-{app}-{index}") > 400;
                        }
                    }
                    setup.SetValue(window, false);
                    config.PreferredAssistant = AssistantApp.Codex;
                    typeof(SculptWindow).GetField("_assistantLaunch", Private)!.SetValue(window, null);
                    check($"UI: {language} {wide}x{tall}, all assistant setups keep session access off", ok && !e.ChatEnabled);
                }
            }
            check("UI: Cammy ready without automatic toggles", cammy.CanToggle && cammyCommands.Calls.Count == 0);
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
            // Real navigation and click events, with a simulated launcher. Never start a real app from a test.
            var wizard = typeof(SculptWindow).GetField("_assistantOpen", Private)!;
            Click(305, 222);
            check("UI: settings opens assistant setup", (bool)wizard.GetValue(window)!);
            Frame();
            Click(395, 223);
            check("UI: select Claude Code directly", config.PreferredAssistant == AssistantApp.ClaudeCode && !e.ChatEnabled);
            Click(405, 91);
            check("UI: AI shortcut returns to editor", !(bool)wizard.GetValue(window)!);
            Click(405, 91);
            check("UI: AI shortcut opens assistant directly without changing the character", (bool)wizard.GetValue(window)! &&
                !e.ChatEnabled && before == e.Document.Snapshot() && host.Ipc.Sent.Count == 0 && launchCalls.Count == 0);
            Frame();
            Click(380, 467);
            var request = (Task<AssistantLaunch>?)typeof(SculptWindow).GetField("_assistantLaunch", Private)!.GetValue(window);
            check("UI: one action starts chosen app without implicit access", request?.Wait(2000) == true &&
                launchCalls.SequenceEqual([(AssistantApp.ClaudeCode, AssistantAction.Open)]) && !e.ChatEnabled);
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
            // Recreate Direct + Smart 3% + Whole face, with head-bound hair in front.
            Click(76, 132);
            var direct = config.For(EditorMode.Direct);
            direct.Smart = true;
            direct.Spread = .03f;
            e.ResetAll();
            Click(218, 475);
            Frame("Picking-map");
            Click(190, 641);
            Frame("Picking-face");
            check("input: Whole face button clears a stale body selection and enables individual features",
                direct.Groups.SetEquals(FacePickingTests.FaceOnly().Groups) && Read("_selected") == null);
            var initialProfile = e.Compose();
            var headLayer = FacePickingTests.Layer(1.58f, .143f, "j_kao");
            var facePicker = new SurfacePicker();
            facePicker.Add(headLayer, "hair");
            var points = new[] { "j_f_hana", "j_f_eye_l", "j_f_eye_r", "j_f_hoho_l", "j_f_hoho_r", "j_f_lip_l", "j_f_lip_r" };
            foreach (var name in points)
            {
                var joint = e.Live[name].Model;
                var skin = FacePickingTests.Layer(0, joint.Z, name, .22f);
                for (int i = 0; i < skin.Positions.Length; i += 3)
                {
                    skin.Positions[i] = joint.X + skin.Positions[i] * .04f;
                    skin.Positions[i + 1] = joint.Y + skin.Positions[i + 1] * .04f;
                }
                facePicker.Add(skin, "face");
            }
            Property(overlay, "Current", new LiveSurface.Result(facePicker, 2, 0, [], 1));
            object? Read(string key) => typeof(SculptWindow).GetField(key, Private)!.GetValue(window);
            foreach (var name in points)
            {
                viewport.WorldToScreen(e.Live[name].Model, out var at);
                Hover(at.X, at.Y);
                var stack = (List<string>)Read("_stack")!;
                bool hover = stack.Count == 1 && stack[0] == name;
                if (name == "j_f_eye_l")
                {
                    Frame("Picking-eye");
                    var stops = new HashSet<uint>();
                    float farthest = 0;
                    var vertices = background.Handle->VtxBuffer;
                    for (int i = 0; i < vertices.Size; i++)
                    {
                        stops.Add(vertices.Data[i].Col >> 24);
                        farthest = Math.Max(farthest, Vector2.Distance(vertices.Data[i].Pos, at));
                    }
                    // This fixture is a uniformly weighted square. Its interior
                    // should remain filled, with intermediate alpha only along
                    // the edge, never a radial gradient from the pointer.
                    var contour = ((RegionMask)Read("_regionMask")!);
                    var eyeMask = contour.Pixels.ToArray();
                    var corner = contour.Corner;
                    var step = contour.Step;
                    int mid = contour.Height / 2 * contour.Width + contour.Width / 2;
                    check("UI: through rigid hair, the eye has a filled centre and smooth bounded edge",
                        stops.Count >= 5 && stops.Contains(0) && stops.Max() is >= 65 and <= 92 && farthest < 12 &&
                        eyeMask.Length > 0 && eyeMask[mid] > .7f && Math.Abs(eyeMask[mid] - eyeMask[mid + 4]) < .001f);
                    Hover(at.X + 4, at.Y - 3);
                    check("UI: moving across an eye leaves every corner and opacity unchanged",
                        contour.Corner == corner && contour.Step == step && contour.Pixels.SequenceEqual(eyeMask));
                    Hover(at.X, at.Y);
                    config.HighlightOpacity = 0;
                    Frame();
                    check("UI: opacity zero hides the tint and leaves the target active",
                        background.Handle->VtxBuffer.Size == 0 && stack.Count == 1 && stack[0] == name);
                    config.HighlightOpacity = .36f;
                }
                var state = e.Document.Snapshot();
                Drag(at.X, at.Y, 0, -3);
                check($"input: Direct hover and drag {name} through hair at 3% spread", hover && (string?)Read("_selected") == name &&
                    e.Get(name).Move.Y > .002f && e.Get("j_kao").Move == Vector3.Zero && e.Get("j_f_face").Move == Vector3.Zero &&
                    e.Layer.Hand.Properties().All(b => AnatomyGroups.GroupOf(b.Name) == AnatomyGroups.GroupOf(name)));
                e.Undo();
                check($"input: Undo restores the whole face after {name}", e.Document.Snapshot() == state);
            }
            viewport.Zoom = 5;
            io.AddKeyEvent(ImGuiKey.ModShift, true);
            Drag(940, 100, 0, -5);
            io.AddKeyEvent(ImGuiKey.ModShift, false);
            Frame();
            check("input: close-up depth drag tracks the projected millimetre", Math.Abs(Math.Abs(e.Get("j_f_hana").Move.Z) - .001f) < .00001f);
            e.Undo();
            viewport.LimitToPatch = true;
            Drag(958, 100, 0, -5);
            check("input: zoomed skin remains draggable with its pivot outside the viewport",
                Math.Abs(e.Get("j_f_hana").Move.Y - .001f) < .00001f);
            e.Undo();
            viewport.LimitToPatch = false;
            viewport.Zoom = 1;
            Click(206, 570);
            Frame("Picking-nose");
            check("input: Anatomy nose shape activates a single surface group", direct.Groups.SetEquals(["nose"]));
            Drag(987, 100, 0, -4);
            check("input: nose filter leaves the cheek alone", !e.HasChanges);
            Hover(940, 100);
            io.AddMouseWheelEvent(0, 1);
            Frame(); Frame();
            check("input: wheel scales the nose without scaling the head", e.Get("j_f_hana").Size.X > 1 && e.Get("j_kao").Size == Vector3.One);
            e.ResetAll();
            Click(272, 641);
            check("input: All areas restores the general surface filter", direct.Groups.Contains("torso") && direct.Groups.Contains("eyes"));
            Hover(940, 100);
            io.AddKeyEvent(ImGuiKey.ModCtrl, true);
            Frame();
            io.AddMouseWheelEvent(0, -1);
            Frame(); Frame();
            io.AddKeyEvent(ImGuiKey.ModCtrl, false);
            Frame();
            check("input: explicit Ctrl-wheel picks head without resizing", (string?)Read("_surfacePick") == "j_kao" && !e.HasChanges);
            Hover(908, 73);
            check("input: moving to the opposite eye clears manual head selection",
                Read("_surfacePick") == null && ((List<string>)Read("_stack")!).FirstOrDefault() == "j_f_eye_r");
            Property(overlay, "Current", new LiveSurface.Result(new SurfacePicker(), 0, 1, [], 1));
            Hover(940, 80);
            check("input: projected fallback favors a visible feature over a coincident head",
                overlay.Fallback && ((List<string>)Read("_stack")!).FirstOrDefault() == "j_f_uhana");
            Hover(940, 100);
            check("input: projected fallback follows the cursor to the nose tip",
                ((List<string>)Read("_stack")!).FirstOrDefault() == "j_f_hana");
            var rigidPicker = new SurfacePicker();
            rigidPicker.Add(headLayer, "hair");
            Property(overlay, "Current", new LiveSurface.Result(rigidPicker, 1, 0, [], 1));
            direct.Smart = false;
            Drag(940, 100, 0, -3);
            check("input: a rigid head still targets the nose with Smart off", e.Get("j_f_hana").Move.Y > .002f &&
                e.Get("j_kao").Move == Vector3.Zero && e.Layer.Hand.Count == 1);
            e.ResetAll();
            config.Symmetry = true;
            Drag(972, 73, 0, -3);
            check("input: eye symmetry mirrors only the other eye", e.Get("j_f_eye_l").Move.Y > .002f &&
                e.Get("j_f_eye_r").Move.Y > .002f && e.Layer.Hand.Count == 2);
            config.Symmetry = false;
            e.ResetAll();
            DirectSculptTests.CheckNudges(check, window, e);
            Property(overlay, "Current", new LiveSurface.Result(facePicker, 2, 0, [], 1));
            Click(420, 132);
            config.For(EditorMode.Sculpt).Groups = ["nose"];
            config.For(EditorMode.Sculpt).Radius = .2f;
            Drag(940, 100, 1, 0);
            check("input: large sculpt brush respects the nose filter", e.Get("j_f_hana").Size.X > 1 &&
                e.Layer.Hand.Properties().All(b => AnatomyGroups.GroupOf(b.Name) == "nose"));
            e.ResetAll();
            Click(650, 132);
            Drag(920, 130, 6, 0);
            check("input: custom surface rotates a single lip, leaves the head still", e.Get("j_f_lip_r").Turn.Length() > .5f &&
                e.Get("j_kao").Turn == Vector3.Zero);
            check("input: facial edits preserve every original Customize+ property",
                initialProfile.Count > 0 && initialProfile.Properties().All(b => Newtonsoft.Json.Linq.JToken.DeepEquals(b.Value, e.Compose()[b.Name])));
            CameraTests.CheckStudioUi(check, p, window, atlases, w, h, shots);
            BodyStudioTests.CheckUi(check, p, window, overlay, picker);
            ReferencePanelTests.Run(check, p, window, root, name =>
            {
                if (shots != null) UiRenderer.Save(ImGui.GetDrawData().Handle, atlases, w, h, Path.Combine(shots, name + ".png"));
            });
            e.ResetAll();
            TailTests.Attach(e,5,true);
            nav.SetValue(window, Enum.ToObject(nav.FieldType, 0));
            viewport.Zoom = 1;
            viewport.LimitToPatch = false;
            config.Language = "en";
            p.ApplyLanguage();
            width = 720;
            height = 850;
            interactive = true;
            Property(overlay, "Current", new LiveSurface.Result(new SurfacePicker(), 0, 1, [], 1));
            typeof(SculptWindow).GetMethod("Select",Private)!.Invoke(window,["n_sippo_c",false]);
            var tailBefore = e.Document.Snapshot();
            foreach (var mode in Enum.GetValues<EditorMode>())
            {
                config.For(mode).Groups = ["tail"];
                p.Modes.Switch(mode);
                Frame();
                check("UI: tail in " + mode, Frame("Tail-" + mode) > 400 && e.Document.Snapshot() == tailBefore);
            }
            p.Modes.Switch(EditorMode.Points);
            config.For(EditorMode.Points).MultiSelect = false;
            config.For(EditorMode.Points).Operation = Operation.Move;
            Frame();
            Drag(1060,600,0,-12);
            check("input: tail point drag orbits its parent without translating the joint",
                e.Get("n_sippo_b").Turn.Length() > 1 && e.Get("n_sippo_c").Move == Vector3.Zero && !e.InGesture);
            e.ResetAll();
            p.Modes.Switch(EditorMode.Direct);
            config.For(EditorMode.Direct).Operation = Operation.Move;
            Frame();
            Drag(1060,600,0,14);
            check("input: Direct bends a tail joint without exposing points", e.Get("n_sippo_b").Turn.Length() > 1 &&
                e.Get("n_sippo_c").Move == Vector3.Zero && !e.InGesture);
            e.ResetAll();
            p.Modes.Switch(EditorMode.Sliders);
            height = 1410;
            Frame(); Frame();
            var beforeLength = e.Document.Snapshot();
            Drag(310,673,-35,0);
            check("input: tail length is a single undoable slider gesture", e.Layer.Tail is { LengthPct:<95, ThicknessPct:100 } &&
                !e.InGesture);
            if (e.Layer.Tail != null) e.Undo();
            check("input: undo tail length", beforeLength == e.Document.Snapshot());
            e.SetTail(TailShape.Presets[0].Shape);
            Frame(); Frame("Tail-Shiba");
            Click(191,858);
            Frame(); Frame("Tail-Curve");
            var beforeCurve = e.Document.Snapshot();
            Drag(527,950,12,-31);
            check("input: dragging a bend curve handle adds a spline to the current tail pose",
                e.Layer.Tail is { CurlDeg:310,Spline.Y1:>0 } && !e.InGesture);
            if (e.Layer.Tail?.Spline != null) e.Undo();
            check("input: curve undo restores preset",beforeCurve==e.Document.Snapshot());
            config.Language = "de";
            p.ApplyLanguage();
            width = 460;
            Frame(); Frame("Tail-Narrow");
            config.Language = "en";
            p.ApplyLanguage();
            width = 720;
            e.ResetAll();
            height = 850;
            Click(367, 89);
            check("UI: emergency button exits session", !e.Active && host.Ipc.Temporary == null);

            // A successful adaptation swaps the document and exits Layers immediately.
            // Exercise the real mouse path and draw a second plugin window in the same context.
            interactive = false;
            drawSibling = true;
            if (!e.Start()) throw new InvalidOperationException(e.Note);
            e.AddLayer("Details");
            e.FaceWeights = null;
            e.SetSlider("nose", .15f);
            nav.SetValue(window, Enum.Parse(nav.FieldType, "Layers"));
            Frame(); Frame();
            Click(210, 526);
            check("UI: face upgrade waits for weights", e.Layer.FaceWeightsV1 == null);
            e.FaceWeights = new Dictionary<string, float> { ["j_f_hana"] = .5f, ["j_f_uhana"] = .9f };
            e.Layer.Locked = true;
            Click(210, 526);
            check("UI: locked layer denies face upgrade", e.Layer.FaceWeightsV1 == null);
            e.Layer.Locked = false;
            parentDisabled = true;
            Click(210, 526);
            check("UI: active layer respects a disabled parent", e.Layer.FaceWeightsV1 == null);
            parentDisabled = false;
            Click(210, 526);
            check("UI: adaptive face upgrade restores shared ImGui state", e.Layer.FaceWeightsV1?.GetValueOrDefault("j_f_hana") == .5f);
            Click(siblingButton.X, siblingButton.Y);
            check("UI: sibling accepts clicks after face upgrade", siblingClicks == 1);
            e.FaceWeights = new Dictionary<string, float> { ["j_f_hana"] = .95f, ["j_f_uhana"] = .2f };
            Click(210, 526);
            check("UI: recalibration restores shared ImGui state", e.Layer.FaceWeightsV1?.GetValueOrDefault("j_f_hana") == .95f);
            Click(siblingButton.X, siblingButton.Y);
            check("UI: sibling accepts clicks after recalibration", siblingClicks == 2);
            e.Stop();
        }
        finally { Icons.IconFont = original; Loc.SetLanguage(lang); ImGui.DestroyContext(ctx); }
    }
}
