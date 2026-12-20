namespace Forma;

internal sealed class ControlPointMode : IEditorMode
{
    public EditorMode Mode => EditorMode.Points;
    public string Label => Loc.T("Points");
    public string Hint => Loc.T("Pick handles by region. Add several to a selection.");
    public Tools ToolsFor(ModeSettings preferences)
        => Tools.Points | Tools.Multi;
}
