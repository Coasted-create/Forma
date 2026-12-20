using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace Forma;

public sealed partial class SculptWindow
{
    private async Task<Vector2[]> FindMarks(IDalamudTextureWrap source, Vector2[] seed, CancellationToken token)
    {
        using var shared = source.CreateWrapSharingLowLevelResource();
        int w = source.Width, h = source.Height;
        var factor = Math.Min(1f, 768f / Math.Max(w, h));
        var width = (int)Math.Round(w * factor);
        var height = (int)Math.Round(h * factor);
        if (width < 32 || height < 32) return [];
        var format = RawImageSpecification.Rgba32(width, height).DxgiFormat;
        var (info, pixels) = await _plugin.Readback.GetRawImageAsync(shared, new TextureModificationArgs
        {
            NewWidth = width, NewHeight = height, MakeOpaque = true, DxgiFormat = format
        }, true, token).ConfigureAwait(false);
        if (info.Width != width || info.Height != height || info.DxgiFormat != format) return [];
        return await Task.Run(() =>
        {
            var photo = new PortraitMarks(width, height, info.Pitch, pixels);
            var scaling = new Vector2((float)width / w, (float)height / h);
            var marks = seed.Length == 2 ? photo.Detect(seed[0] * scaling, seed[1] * scaling, token) : photo.Detect(token: token);
            return marks.Select(v => v / scaling).ToArray();
        }, token).ConfigureAwait(false);
    }

    private void DetectButtons(ReferencePhoto photo)
    {
        if (_bodyMatch || photo.Load is not { IsCompletedSuccessfully: true } image) return;
        if (photo.Analysis is { IsCompleted: true } task)
        {
            photo.Analysis = null;
            if (task.IsCompletedSuccessfully && task.Result.Length > photo.Points.Count)
            {
                photo.Points.AddRange(task.Result.Skip(photo.Points.Count));
                photo.Hint = Loc.T("Estimates only. Drag marks to correct them.");
            }
            else
            {
                _ = task.Exception;
                photo.Hint = Loc.T("No clear match. Mark both pupils or continue by hand.");
            }
        }
        bool analyzing = photo.Analysis != null;
        if (photo.Points.Count is 0 or 2)
        {
            var title = analyzing ? Loc.T("Looking for features…") :
                photo.Points.Count == 0 ? Loc.T("Auto-mark face") : Loc.T("Find remaining marks");
            ImGui.BeginDisabled(analyzing || _referenceImport != null);
            if (ImGui.SmallButton(title))
            {
                photo.Hint = "";
                photo.Analysis = FindMarks(image.Result, photo.Points.ToArray(), _photoLifetime!.Token);
            }
            ImGui.EndDisabled();
            Tip(Loc.T("Local contrast detection for one front-facing portrait. You can mark the pupils first."));
        }
        if (photo.Hint.Length != 0) Wrapped(Theme.Muted, photo.Hint);
    }
}
