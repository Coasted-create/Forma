namespace Forma;

internal sealed class SculptMode : IEditorMode
{
    public EditorMode Mode => EditorMode.Sculpt;
    public string Label => Loc.T("Sculpt");
    public string Hint => Loc.T("Stroke the surface with a weighted brush.");
    public Tools ToolsFor(ModeSettings preferences)
        => Tools.Surface | Tools.Brush;
}
