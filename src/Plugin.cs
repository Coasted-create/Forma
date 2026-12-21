// Modified for Forma, based on Sculpt+ by Coasted-create and contributors (Apache-2.0).
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Command;
using Dalamud.Interface.DragDrop;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;

namespace Forma;

/// <summary>Forma, private live editor. Visual effects have one owner and one cleanup path.</summary>
public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/forma";

    private readonly IPlayerState _player;
    private readonly IClientState _client;
    private readonly bool _commandRegistered;
    private long _compatibilityAt;
    internal bool GameCompatible { get; } = LiveEditorEnvironment.Compatible();
    internal bool OtherPoseTools { get; private set; }
    internal bool ClosetLoaded { get; private set; }
    internal void OpenClosetSetup()
    {
        if (ClosetLoaded) _commands.ProcessCommand("/formacloset setup");
    }
    internal int OtherSculptors { get; private set; }
    internal bool AllowVisualsOnce { get; set; }
    internal bool VisualToolsAllowed => GameCompatible && (!OtherPoseTools || AllowVisualsOnce);
    internal CammyBridge Cammy { get; }
    internal bool ExternalCamera => Cammy.BlocksCamera;
    internal bool CameraAllowed => VisualToolsAllowed && !ExternalCamera;
    internal bool AnimationAllowed => VisualToolsAllowed && Speed.CanHold;
    internal EditorModeManager Modes { get; }
    internal IKeyState Keys { get; }
    private readonly ICommandManager _commands;
    private readonly IFramework _framework;
    private readonly ICondition _condition;
    private readonly WindowSystem _windows = new("Forma");
    private readonly List<IDisposable> _ipc = new();

    public IDalamudPluginInterface PluginInterface { get; }
    public IObjectTable Objects { get; }
    public IGameGui GameGui { get; }
    public ITextureProvider Textures { get; }
    internal IDragDropManager DragDrop { get; }
    public ITextureReadbackProvider Readback { get; }
    public IPluginLog Log { get; }
    public IDataManager Data { get; }
    public IFramework Framework => _framework;
    public Configuration Config { get; }
    public Theme Theme { get; }
    public AnimationSpeed Speed { get; }
    public FocusCamera Camera { get; }
    public Sculptor Sculptor { get; }
    public ShapePictures Pictures { get; }
    public SculptWindow Window { get; }

    public Plugin(IDalamudPluginInterface pi, ICommandManager commands, IFramework framework, IObjectTable objects, IGameGui gameGui,
        ITextureProvider textures, ITextureReadbackProvider readback, IPluginLog log, ICondition condition, IGameInteropProvider interop, IDataManager data,
        IPlayerState player, IClientState client, IKeyState keys, IDragDropManager dragDrop)
    {
        _player = player;
        _client = client;
        Keys = keys;
        PluginInterface = pi;
        _commands = commands;
        _framework = framework;
        _condition = condition;
        Objects = objects;
        GameGui = gameGui;
        Textures = textures;
        DragDrop = dragDrop;
        Readback = readback;
        Log = log;
        Data = data;

        Config = pi.GetPluginConfig() as Configuration ?? new Configuration();
        Config.Migrate();
        Modes = new EditorModeManager(Config);
        ApplyLanguage();
        Theme = new Theme(pi.UiBuilder);
        Speed = new AnimationSpeed(interop, log, GameCompatible);
        Cammy = new CammyBridge(commands);
        Camera = new FocusCamera(log) { ExternalCamera = () => ExternalCamera };
        Sculptor = new Sculptor(Config, new LiveEditorEnvironment(this, new CustomizePlusIpc(pi, CurrentActor)));
        Pictures = new ShapePictures(this);
        Window = new SculptWindow(this);
        _windows.AddWindow(Window);
        pi.UiBuilder.DisableGposeUiHide = true;

        _commandRegistered = _commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = Loc.T("Open Forma. /forma reset removes the preview."),
        });
        pi.UiBuilder.Draw += Draw;
        pi.UiBuilder.OpenMainUi += Window.Toggle;
        pi.UiBuilder.OpenConfigUi += Window.Toggle;
        pi.LanguageChanged += OnLanguageChanged;
        _framework.Update += OnUpdate;
        ProvideIpc();
    }

    /// <summary> Where pictures and the history are kept. </summary>
    public string DataDirectory
    {
        get
        {
            var dir = PluginInterface.GetPluginConfigDirectory();
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary> True while the game loads another area (nothing is read or sent then). </summary>
    public bool Zoning
        => _condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51];

    internal bool SameCharacter(LocalActor actor)
        => actor.IsLocal && _player.ContentId == actor.ContentId &&
            (actor.InPose ? CurrentActor() == actor :
                Objects.LocalPlayer?.Address == actor.Address && Objects.GetObjectAddress(0) == actor.Address);

    internal LocalActor? CurrentActor()
    {
        if (!GameCompatible || !_client.IsLoggedIn || Zoning ||
            _condition[ConditionFlag.LoggingOut] || _condition[ConditionFlag.CreatingCharacter] ||
            _condition[ConditionFlag.WatchingCutscene] || _condition[ConditionFlag.WatchingCutscene78] ||
            _condition[ConditionFlag.OccupiedInCutSceneEvent] || Objects.LocalPlayer is not { } me) return null;
        var actor = new LocalActor(_player.ContentId, me.Address, me.ObjectIndex);
        if (actor.Index != 0 || !SameCharacter(actor)) return null;
        if (!_client.IsGPosing) return actor;
        // Require an independently validated copy. Never fall back to the world
        // character while posing, including during creation or exit of GPose.
        if (Objects.Length <= LocalActor.PoseIndex || Objects[LocalActor.PoseIndex] is not IPlayerCharacter copy ||
            copy.Address == 0 || Objects.GetObjectAddress(LocalActor.PoseIndex) != copy.Address) return null;
        return actor.BindPose(copy.ObjectIndex, copy.Address, me.Name.TextValue, me.HomeWorld.RowId,
            copy.Name.TextValue, copy.HomeWorld.RowId);
    }

    public void SaveConfig()
    {
        try { PluginInterface.SavePluginConfig(Config); }
        catch (Exception ex) { Log.Error(ex, "Forma settings could not be saved."); }
    }

    private void Draw()
    {
        try { _windows.Draw(); }
        catch (Exception ex)
        {
            Log.Error(ex, "Forma drawing error. Closing the preview.");
            Window.IsOpen = false;
            Sculptor.Stop(false);
        }
    }

    public void ApplyLanguage()
        => Loc.SetLanguage(Config.Language == "auto" ? PluginInterface.UiLanguage : Config.Language);

    private void OnLanguageChanged(string _)
        => ApplyLanguage();

    private void OnUpdate(IFramework _)
    {
        try
        {
            if (Environment.TickCount64 >= _compatibilityAt)
            {
                _compatibilityAt = Environment.TickCount64 + 2000;
                var loaded = PluginInterface.InstalledPlugins.Where(x => x.IsLoaded).Select(x => x.InternalName).ToList();
                Cammy.Refresh(loaded.Contains("Cammy", StringComparer.OrdinalIgnoreCase));
                OtherPoseTools = loaded.Any(x => x.Equals("Brio", StringComparison.OrdinalIgnoreCase) || x.Equals("Ktisis", StringComparison.OrdinalIgnoreCase));
                OtherSculptors = loaded.Count(x => x == "SculptPlus");
                ClosetLoaded = loaded.Contains("FormaCloset", StringComparer.OrdinalIgnoreCase);
            }
            if (Camera.On && !CameraAllowed) Camera.End();
            Sculptor.Views?.Expire();
            if (!Window.IsOpen && Sculptor.Active) Sculptor.Stop();
            if (Sculptor.Active && Window.LastDraw > 0 && Environment.TickCount64 - Window.LastDraw > 2500) Sculptor.Stop(false);
            Pictures.Tick();
            Sculptor.Update();

            // sculpting ended (stopped, zoned, logged out): the camera goes back to how the game had it
            if (!Sculptor.Active && Camera.On)
                Camera.End();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Forma update failed. Closing the preview.");
            Sculptor.Stop(false);
        }
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "closet":
                Window.OpenPairing();
                break;
            case "reset":
                Sculptor.Emergency();
                Window.IsOpen = true;
                break;
            case "stop":
                Sculptor.Stop();
                Window.IsOpen = false;
                break;
            default:
                Window.Toggle();
                break;
        }
    }

    /// <summary>
    /// For other plugins (a wardrobe plugin that puts a body shape on with an outfit): the names of the kept shapes, the
    /// one that is worn, and putting one on or taking it off.
    /// </summary>
    private void ProvideIpc()
    {
        var pi = PluginInterface;

        var closet = pi.GetIpcProvider<string,string>("Forma.Closet.v1");
        closet.RegisterFunc(input => Framework.IsInFrameworkUpdateThread
            ? Sculptor.ClosetRequest(input) : """{"ok":false,"error":"wrong_thread"}""");
        _ipc.Add(new Unregister(closet.UnregisterFunc));

        var version = pi.GetIpcProvider<int>("Forma.ApiVersion");
        version.RegisterFunc(() => 1);
        _ipc.Add(new Unregister(version.UnregisterFunc));

        var shapes = pi.GetIpcProvider<List<string>>("Forma.GetShapes");
        shapes.RegisterFunc(() => Config.AllowWardrobe && Framework.IsInFrameworkUpdateThread && Sculptor.StorageReady
            ? Sculptor.Library.Shapes.Where(s=>s.Feature==null).Select(s => s.Name).ToList() : new List<string>());
        _ipc.Add(new Unregister(shapes.UnregisterFunc));

        var worn = pi.GetIpcProvider<string>("Forma.GetWornShape");
        worn.RegisterFunc(() => Config.AllowWardrobe && Framework.IsInFrameworkUpdateThread ? Sculptor.WornShape()?.Name ?? string.Empty : string.Empty);
        _ipc.Add(new Unregister(worn.UnregisterFunc));

        var wear = pi.GetIpcProvider<string, bool>("Forma.WearShape");
        wear.RegisterFunc(name => Config.AllowWardrobe && Framework.IsInFrameworkUpdateThread && !Sculptor.Active && Sculptor.WearByName(name));
        _ipc.Add(new Unregister(wear.UnregisterFunc));

        var off = pi.GetIpcProvider<bool>("Forma.TakeShapeOff");
        off.RegisterFunc(() =>
        {
            if (!Config.AllowWardrobe || !Framework.IsInFrameworkUpdateThread || Sculptor.Active || Sculptor.WornShape() == null)
                return false;
            return Sculptor.TakeShapeOff();
        });
        _ipc.Add(new Unregister(off.UnregisterFunc));
    }

    private sealed class Unregister(Action action) : IDisposable
    {
        public void Dispose()
            => action();
    }

    public void Dispose()
    {
        _framework.Update -= OnUpdate;
        PluginInterface.UiBuilder.Draw -= Draw;
        PluginInterface.UiBuilder.OpenMainUi -= Window.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= Window.Toggle;
        PluginInterface.LanguageChanged -= OnLanguageChanged;
        if (_commandRegistered) _commands.RemoveHandler(Command);
        foreach (var d in _ipc)
            d.Dispose();
        _windows.RemoveAllWindows();
        Sculptor.Dispose();
        Camera.Dispose();
        Speed.Dispose();
        Theme.Dispose();
    }
}
