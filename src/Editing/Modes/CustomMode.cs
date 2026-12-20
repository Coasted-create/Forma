namespace Forma;

internal sealed class CustomMode : IEditorMode
{
    public EditorMode Mode => EditorMode.Custom;
    public string Label => Loc.T("Custom");
    public string Hint => Loc.T("Combine surface, points, brush, gizmos and sliders.");
    public Tools ToolsFor(ModeSettings preferences)
    {
        var tools = preferences.Custom | Tools.Multi;
        if ((tools & (Tools.Surface | Tools.Points | Tools.Expert)) == 0 && tools.HasFlag(Tools.Gizmo))
            tools |= Tools.Expert;
        return tools;
    }
}
