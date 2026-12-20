namespace Forma;

internal sealed class PrecisionMode : IEditorMode
{
    public EditorMode Mode => EditorMode.Precision;
    public string Label => Loc.T("Precision");
    public string Hint => Loc.T("Use the axes, rings or numbers. Choose a bone in the hierarchy.");
    public Tools ToolsFor(ModeSettings preferences)
        => Tools.Points | Tools.Multi | Tools.Gizmo | Tools.Expert;
}
