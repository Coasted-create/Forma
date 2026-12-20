namespace Forma;

internal sealed class DirectMode : IEditorMode
{
    public EditorMode Mode => EditorMode.Direct;
    public string Label => Loc.T("Direct");
    public string Hint => Loc.T("Drag the surface to reshape it. Scroll to resize.");
    public Tools ToolsFor(ModeSettings preferences)
        => Tools.Surface | Tools.Smart;
}
