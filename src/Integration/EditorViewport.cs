using System.Numerics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Forma;

/// <summary>Projection and input context are specific to the environment, independent of the selected tool.</summary>
internal interface IEditorViewport
{
    bool Hidden { get; }
    bool TextInput { get; }
    bool OverGameUi { get; }
    bool WorldToScreen(Vector3 position, out Vector2 point);
    bool WorldToScreen(Vector3 position, out Vector2 point, out bool inBounds);
    SurfaceRay? ModelRay(Vector2 mouse, Vector3 position, Quaternion rotation, Vector3 scale);
}

internal sealed unsafe class LiveViewport(IGameGui gui) : IEditorViewport
{
    public bool Hidden => gui.GameUiHidden;
    public bool TextInput => LiveEditorEnvironment.TextInput();
    public bool OverGameUi
    {
        get
        {
            var stage = AtkStage.Instance();
            return stage != null && stage->AtkCollisionManager != null && stage->AtkCollisionManager->IntersectingCollisionNode != null;
        }
    }
    public bool WorldToScreen(Vector3 position, out Vector2 point) => gui.WorldToScreen(position, out point);
    public bool WorldToScreen(Vector3 position, out Vector2 point, out bool inBounds) => gui.WorldToScreen(position, out point, out inBounds);
    public SurfaceRay? ModelRay(Vector2 mouse, Vector3 position, Quaternion rotation, Vector3 scale)
        => LiveEditorEnvironment.Ray(mouse, position, rotation, scale);
}
