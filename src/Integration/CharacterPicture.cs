using System.Numerics;
using Dalamud.Interface.Textures;

namespace Forma;

/// <summary>One pre-ImGui character crop. All resizing and encoding stay in memory.</summary>
internal static class CharacterPicture
{
    private const int MaxJpegBytes = 180_000;
    private const int MaxSide = 1024;

    internal static async Task<byte[]> CaptureAsync(Plugin plugin, CharacterCrop crop, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (uv0, uv1) = (crop.Uv0, crop.Uv1);
        var extent = uv1 - uv0;
        var expected = extent * crop.ViewportSize;
        // A zero Uv1 has a special meaning in Dalamud: it selects the far corner.
        // Reject malformed bounds before passing them to the viewport provider.
        if (crop.ViewportId == 0 || !float.IsFinite(uv0.LengthSquared() + uv1.LengthSquared() + expected.LengthSquared()) ||
            uv0.X < 0 || uv0.Y < 0 || uv1.X > 1 || uv1.Y > 1 || extent.X <= 0 || extent.Y <= 0 ||
            extent.X * extent.Y > .400001f || expected.X is < 8 or > 16384 || expected.Y is < 8 or > 16384)
            throw new InvalidDataException("Invalid character crop.");

        var jpeg = plugin.Readback.GetSupportedImageEncoderInfos().FirstOrDefault(codec => codec.Extensions.Any(e =>
            e.Equals(".jpg", StringComparison.OrdinalIgnoreCase) || e.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)))
            ?? throw new NotSupportedException("JPEG encoding is unavailable.");
        var args = new ImGuiViewportTextureArgs
        {
            ViewportId = crop.ViewportId,
            TakeBeforeImGuiRender = true,
            KeepTransparency = false,
            AutoUpdate = false,
            Uv0 = uv0,
            Uv1 = uv1
        };
        token.ThrowIfCancellationRequested();
        using var shot = await plugin.Textures.CreateFromImGuiViewportAsync(args, "Forma.Character", token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        int width = shot.Width, height = shot.Height;
        // Independent rounding at both corners can differ by a pixel. A full
        // viewport or stale resize must never become the source of a reply.
        if (width is < 8 or > 16384 || height is < 8 or > 16384 ||
            Math.Abs(width - expected.X) > 2 || Math.Abs(height - expected.Y) > 2)
            throw new InvalidDataException("The captured region did not match the character crop.");

        int longest = Math.Max(width, height);
        int side = Math.Min(MaxSide, longest);
        var props = new Dictionary<string, object> { ["ImageQuality"] = .88f };
        for (int attempt = 0; attempt < 5 && side >= 8; attempt++, side = side * 3 / 4)
        {
            token.ThrowIfCancellationRequested();
            int w = Math.Max(1, (width * side + longest / 2) / longest);
            int h = Math.Max(1, (height * side + longest / 2) / longest);
            // Always resample the same snapshot. A retry must not capture a later frame.
            using var scaled = side == longest ? null :
                await plugin.Textures.CreateFromExistingTextureAsync(shot,
                    new TextureModificationArgs { NewWidth = w, NewHeight = h, MakeOpaque = true },
                    true, "Forma.Character.Scale", token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var source = scaled ?? shot;
            if (source.Width != w || source.Height != h) throw new InvalidDataException("Character resize failed.");
            using var output = new MemoryStream();
            await plugin.Readback.SaveToStreamAsync(source, jpeg.ContainerGuid, output, props, true, true, token)
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (output.Length > MaxJpegBytes) continue;
            var image = output.ToArray();
            if (image.Length < 5 || image[0] != 0xff || image[1] != 0xd8 || image[2] != 0xff ||
                image[^2] != 0xff || image[^1] != 0xd9)
                throw new InvalidDataException("The encoder returned an incomplete JPEG.");
            return image;
        }
        throw new InvalidDataException("The character image exceeds the reply limit.");
    }
}
