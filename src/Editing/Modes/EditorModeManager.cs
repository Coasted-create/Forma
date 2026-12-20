namespace Forma;

internal sealed class EditorModeManager(Configuration config)
{
    internal static readonly IEditorMode[] Modes = [new DirectMode(),new ControlPointMode(),new PrecisionMode(),
        new SculptMode(),new SliderMode(),new CustomMode()];
    public EditorMode Mode => config.LastMode;
    public IEditorMode Current => Modes[(int)Mode];
    public ModeSettings Preferences => config.Current;
    public Tools Active => Current.ToolsFor(Preferences);
    public bool Has(Tools feature) => (Active & feature) != 0;
    public void Start() => Switch(config.RememberMode ? config.LastMode : config.DefaultMode);
    public void Switch(EditorMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        config.LastMode = mode;
    }
}
