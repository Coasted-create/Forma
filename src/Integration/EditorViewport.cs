using System.Numerics;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Control = FFXIVClientStructs.FFXIV.Client.Game.Control.Control;
using Device = FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Device;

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
    RegionProjection? CaptureRegion(Vector3 origin, Quaternion rotation, Vector3 scale, Vector3 sample) => null;
}

internal sealed unsafe class LiveViewport(IGameGui gui,Func<bool> inPose) : IEditorViewport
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
    {
        if(!inPose())return LiveEditorEnvironment.Ray(mouse,position,rotation,scale);
        var control=Control.StaticAddressPointers.pInstance;
        var slot=Device.StaticAddressPointers.ppInstance;
        if(control==null || slot==null || *slot==null)return null;
        var device=*slot;
        var vp=ImGuiHelpers.MainViewport;
        if(vp.Handle==null)return null;
        var snapshot=RegionProjection.Create(position,rotation,scale,control->ViewProjectionMatrix,
            vp.Pos,new(device->Width,device->Height));
        if(snapshot?.SightLine(mouse) is not { } ray)return null;
        var world=position+Vector3.Transform((ray.Origin+ray.Direction)*scale,rotation);
        return gui.WorldToScreen(world,out var expected,out _) &&
            Vector2.DistanceSquared(expected,vp.Pos+mouse)<=.75f*.75f ? ray:null;
    }

    public RegionProjection? CaptureRegion(Vector3 origin, Quaternion rotation, Vector3 scale, Vector3 sample)
    {
        // Same sources as Dalamud's WorldToScreen. Only copy values while the
        // live editor is drawing, never retain a client or viewport pointer.
        var control = Control.StaticAddressPointers.pInstance;
        var slot = Device.StaticAddressPointers.ppInstance;
        if (control == null || slot == null || *slot == null) return null;
        var device = *slot;
        var viewport = ImGuiHelpers.MainViewport;
        if (viewport.Handle == null || !float.IsFinite(sample.LengthSquared())) return null;
        if (RegionProjection.Create(origin, rotation, scale, control->ViewProjectionMatrix, viewport.Pos,
            new(device->Width, device->Height)) is not { } projection) return null;

        // A center sample alone cannot catch a mismatched zoom or render scale.
        // Use the in-front overload so offscreen parts of a feature stay valid.
        bool Matches(Vector3 model)
        {
            var world = origin + Vector3.Transform(model * scale, rotation);
            return gui.WorldToScreen(world, out var actual, out _) && projection.Agrees(model, actual);
        }
        return Matches(sample) && Matches(sample + new Vector3(.025f, .025f, 0)) ? projection : null;
    }
}
