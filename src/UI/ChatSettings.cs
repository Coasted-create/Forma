using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Forma;

public sealed partial class SculptWindow
{
    private void DrawCammy()
    {
        var cammy = _plugin.Cammy;
        if (!cammy.Loaded) return;
        Icons.Section("Cammy");
        if (!cammy.CanToggle)
        {
            Wrapped(Theme.Warn, Loc.T("Cammy controls unavailable. Check that the plugin is ready."));
            return;
        }
        bool active = cammy.Active;
        ImGui.BeginDisabled(!active && !_plugin.VisualToolsAllowed);
        if (ImGui.Button(active ? Loc.T("End Cammy freecam") : Loc.T("Start Cammy freecam")))
        {
            Sculptor.Views?.Discard();
            _aimGroup = null;
            _plugin.Camera.End();
            if (!cammy.Toggle()) _message = Loc.T("Cammy controls unavailable. Check that the plugin is ready.");
        }
        ImGui.EndDisabled();
        Wrapped(Theme.Muted, Loc.T("Position the camera with Cammy for a current view. End freecam to use automatic angles. Cammy stays under your control when Forma closes."));
        Theme.Divider();
    }

    private IViewTurn? TurnForView(float angle, FocusCamera.PortraitGuide? portrait = null)
    {
        bool Enabled() => _plugin.CameraAllowed && Sculptor.Active && _missingRig == 0 &&
            Sculptor.Actor is { IsLocal: true } actor && actor == _plugin.CurrentActor() &&
            _pictureFor == null && !_hideDots;
        if (!Enabled() || ImGui.IsMouseDown(ImGuiMouseButton.Left) || ImGui.IsMouseDown(ImGuiMouseButton.Right) ||
            !FaceDirections(Sculptor.Live, portrait != null, out var forward, out var left)) return null;
        var target = forward * MathF.Cos(angle) + left * MathF.Sin(angle);
        Vector3? Direction()
        {
            if (!Sculptor.Live.TryGetValue("j_kosi", out var waist)) return null;
            // Read the optical axis, independent of hip motion and parallax.
            return _viewport.CaptureRegion(waist.World, Quaternion.Identity, Vector3.One, Vector3.Zero)?.Direction
                ?? _viewport.ModelRay(ImGui.GetMainViewport().Size * .5f, Vector3.Zero, Quaternion.Identity, Vector3.One)?.Direction
                ?? Camera(waist.World)?.Away;
        }
        FocusCamera.BodyFrame? Measure()
        {
            var live = Sculptor.Live;
            var view = ImGui.GetMainViewport();
            if (portrait != null)
                return CharacterCrop.MeasureFace(view.Pos, view.Size, live, world =>
                    _viewport.WorldToScreen(world, out var p, out _) ? p : null);
            if (!(view.Size.Y > 320) || !live.TryGetValue("j_kao", out var head) ||
                !live.TryGetValue("j_asi_d_l", out var l) || !live.TryGetValue("j_asi_d_r", out var r) ||
                !_viewport.WorldToScreen(head.World, out var top, out _) ||
                !_viewport.WorldToScreen((l.World + r.World) * .5f, out var bottom, out _)) return null;
            return new((top.Y - view.Pos.Y) / view.Size.Y, (bottom.Y - view.Pos.Y) / view.Size.Y, view.Size.Y);
        }
        CharacterCrop? Bounds() => FrameCharacter(portrait == null, portrait?.Feature);
        return _plugin.Camera.Inspect(MathF.Atan2(target.X, target.Z), Direction, Enabled, Measure,
            () => Bounds().HasValue, portrait, () => FrameCharacter(portrait == null));
    }

    private CharacterCrop? FrameCharacter(bool body, string? feature = null)
    {
        if (!_plugin.GameCompatible || !Sculptor.Active || _missingRig != 0 ||
            _viewport.Hidden || _viewport.TextInput || Sculptor.Actor is not { IsLocal: true } actor ||
            actor != _plugin.CurrentActor()) return null;
        var viewport = ImGui.GetMainViewport();
        Vector2? Project(LiveBone bone)
        {
            var world = AnatomyGroups.IsFeature(bone.Name) ? AtSkin(bone).World : bone.World;
            return _viewport.WorldToScreen(world, out var point, out var inBounds) && inBounds ? point : null;
        }
        return CharacterCrop.Frame(body, viewport.ID, viewport.Pos, viewport.Size, Sculptor.Live, Project, feature);
    }

    private void ChatSettings(float s)
    {
        var edits = Sculptor.ChatEdits;
        var face = Sculptor.Views != null;
        var body = Sculptor.Views?.AllowBody == true;
        var angles = Sculptor.Views?.AllowFaceAngles == true;
        bool changed = ImGui.Checkbox(Loc.T("Assistant · automatic previews this session"), ref edits);
        changed |= ImGui.Checkbox(Loc.T("Share face on request"), ref face);
        bool showFace = ImGui.IsItemHovered();
        bool showBody = false;
        if (face)
        {
            ImGui.Indent(18 * s);
            changed |= ImGui.Checkbox(Loc.T("Also allow full character views"), ref body);
            showBody = ImGui.IsItemHovered();
            changed |= ImGui.Checkbox(Loc.T("Allow automatic camera angles"), ref angles);
            Wrapped(Theme.Muted, Loc.T("Forma can briefly turn and zoom to frame your character, then restore the camera. Drag to cancel."));
            if (angles && !_plugin.CameraAllowed)
                Wrapped(Theme.Warn, Loc.T("Automatic angles are paused. Check the Camera tab."));
            ImGui.Unindent(18 * s);
        }
        if (changed)
        {
            CharacterViews? views = face ? new(body, full => FrameCharacter(full),
                (crop, cancellation) => CharacterPicture.CaptureAsync(_plugin, crop, cancellation),
                turn: body && angles ? angle => TurnForView(angle) : null,
                camera: () => _plugin.Cammy.Active ? "cammy" :
                    _plugin.CameraAllowed ? "forma" : "blocked",
                detail: feature => FrameCharacter(false, feature),
                portrait: angles ? TurnForView : null,
                hideHud: () => _plugin.GameCompatible ? CaptureHud.Hide() : null) : null;
            Sculptor.ConfigureChat(edits, views);
        }
        Wrapped(Theme.Muted, Loc.T("Access lasts until you close the editor. Apps on this Windows account can use the enabled options."));
        if (face) Wrapped(Theme.Warn, Loc.T("Requested images can include players and game UI and may reach the AI provider. Hover a view option to see the frame."));
        if (showFace || showBody)
        {
            if (FrameCharacter(showBody) is { } crop)
            {
                var origin = ImGui.GetMainViewport().Pos;
                ImGui.GetBackgroundDrawList().AddRect(origin + crop.Uv0 * crop.ViewportSize,
                    origin + crop.Uv1 * crop.ViewportSize, Theme.U32(Theme.Accent), 5 * s, ImDrawFlags.None, 2 * s);
            }
            else Wrapped(Theme.Warn, Loc.T("Keep the requested area visible with space around it."));
        }
        if (Sculptor.ChatFailed) Wrapped(Theme.Warn, Loc.T("The local connection is unavailable. Check for another running instance of Forma."));
        Theme.Divider();
    }
}
