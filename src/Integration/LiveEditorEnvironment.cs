using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace Forma;

internal sealed class LiveEditorEnvironment(Plugin plugin, IScalingProvider scaling) : IEditorEnvironment
{
    internal const string GameVersion = "2026.11.25.0000.0000";
    private static readonly Guid ClientStructs = new("8c73f916-1491-4df6-adff-6c61588a7cfb");

    public IScalingProvider Scaling { get; } = scaling;
    public string StorageRoot => plugin.DataDirectory;
    public static bool Compatible()
    {
        if (typeof(CameraManager).Assembly.ManifestModule.ModuleVersionId != ClientStructs) return false;
        try
        {
            var path = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, "ffxivgame.ver");
            return File.ReadAllText(path).Trim() == GameVersion;
        }
        catch { return false; }
    }
    public RigFrame ReadRig(LocalActor actor)
    {
        if (actor != Scaling.Local) throw new InvalidOperationException();
        var bones = SculptBones.Read(actor.Address, out var rotation, out var scale);
        var rest = SculptBones.ReadRest(actor.Address, true);
        if (!bones.ContainsKey("j_kao") || !bones.ContainsKey("j_kosi") || bones.Count < 16 ||
            !float.IsFinite(scale.LengthSquared() + rotation.LengthSquared())) throw new InvalidDataException("A playable humanoid rig is required.");
        var error = new List<float>();
        foreach (var (name, at) in rest)
            if (name.EndsWith("_l", StringComparison.Ordinal) && SculptBones.MirrorOf(name) is { } twin && rest.TryGetValue(twin, out var other))
                error.Add(Vector3.Distance(at.Position, other.Position with { X = -other.Position.X }));
        error.Sort();
        if (error.Count < 4 || !(error[error.Count / 2] < .01f)) rest.Clear();
        return new(bones, rotation, scale, rest);
    }
    public void Hold(LocalActor actor, float speed)
    {
        if (actor != Scaling.Local || speed >= .995f || !plugin.AnimationAllowed)
        {
            if (plugin.Speed.Held != 0) plugin.Speed.Release(plugin.SameCharacter(actor));
            return;
        }
        plugin.Speed.Hold(actor.Address, speed);
    }
    public void Release()
    {
        try { plugin.Window.ReleaseScene(); }
        finally
        {
            try { plugin.Camera.End(); }
            finally
            {
                if (plugin.Speed.Held != 0)
                    plugin.Speed.Release(plugin.Sculptor.Actor is { } held && held.Address == plugin.Speed.Held && plugin.SameCharacter(held));
            }
        }
    }
    public void SaveSettings() => plugin.SaveConfig();
    public void Report(Exception error) => plugin.Log.Warning($"Forma: {error.GetType().Name} · {error.Message}");

    internal static unsafe bool TextInput()
    {
        var module = RaptureAtkModule.Instance();
        return module == null || module->IsTextInputActive();
    }
    internal static unsafe SurfaceRay? Ray(Vector2 viewportRelativeMouse, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        if (FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Camera.MemberFunctionPointers.ScreenPointToRay == null) return null;
        var manager = CameraManager.Instance();
        if (manager == null || manager->Camera == null || manager->GetActiveCamera() != manager->Camera ||
            MathF.Min(MathF.Abs(scale.X), MathF.Min(MathF.Abs(scale.Y), MathF.Abs(scale.Z))) < .0001f) return null;
        var ray = manager->Camera->SceneCamera.ScreenPointToRay(new FFXIVClientStructs.FFXIV.Common.Math.Vector2(viewportRelativeMouse.X, viewportRelativeMouse.Y));
        var inverse = Quaternion.Inverse(rotation);
        return new(Vector3.Transform((Vector3)ray.Origin - position, inverse) / scale,
            Vector3.Transform((Vector3)ray.Direction, inverse) / scale);
    }
}
