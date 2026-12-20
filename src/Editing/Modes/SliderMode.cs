namespace Forma;

internal sealed class SliderMode : IEditorMode
{
    public EditorMode Mode => EditorMode.Sliders;
    public string Label => Loc.T("Sliders");
    public string Hint => Loc.T("Adjust proportions by region. Ctrl-click a slider to enter a value.");
    public Tools ToolsFor(ModeSettings preferences)
        => Tools.Sliders;
}
