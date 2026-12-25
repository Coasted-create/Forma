using System.Numerics;
using Dalamud.Interface.Textures;

namespace Forma;

/// <summary>One pre-ImGui character crop. All resizing and encoding stay in memory.</summary>
internal static class CharacterPicture
{
    private const int MaxJpegBytes = 180_000;
    private const int MaxSide = 1536;

    // Sample the central subject. Lift dark midtones, roll off toward white
    // and leave well-lit crops alone. Never change the game or the viewport.
    internal static bool Expose(byte[] rgba, int width, int height, int pitch)
    {
        if (pitch < width * 4 || (long)pitch * height > rgba.Length) throw new InvalidDataException();
        long sum = 0;
        int samples = 0;
        for (int y = height / 8; y < height - height / 8; y += 3)
        for (int x = width / 4; x < width - width / 4; x += 3)
        {
            int i = y * pitch + x * 4;
            sum += 54 * rgba[i] + 183 * rgba[i + 1] + 19 * rgba[i + 2];
            samples++;
        }
        float mean = sum / (256f * samples);
        if (mean >= 115) return false;
        float gain = Math.Clamp(115 * (255 - mean) / (140 * Math.Max(1, mean)), 1, 3.2f);
        Span<byte> curve = stackalloc byte[256];
        for (int i = 0; i < curve.Length; i++)
            curve[i] = (byte)MathF.Round(255 * gain * i / (255 + (gain - 1) * i));
        for (int y = 0; y < height; y++)
        for (int i = y * pitch; i < y * pitch + width * 4; i += 4)
        {
            rgba[i] = curve[rgba[i]];
            rgba[i+1] = curve[rgba[i+1]];
            rgba[i+2] = curve[rgba[i+2]];
        }
        return true;
    }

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
        var props = new Dictionary<string, object>();
        int targetWidth = (width * side + longest / 2) / longest;
        int targetHeight = (height * side + longest / 2) / longest;
        var spec = RawImageSpecification.Rgba32(targetWidth, targetHeight);
        var (info, pixels) = await plugin.Readback.GetRawImageAsync(shot, new TextureModificationArgs
        {
            NewWidth = targetWidth, NewHeight = targetHeight, DxgiFormat = spec.DxgiFormat, MakeOpaque = true
        }, true, token).ConfigureAwait(false);
        if (info.Width != targetWidth || info.Height != targetHeight || info.DxgiFormat != spec.DxgiFormat)
            throw new InvalidDataException("Character readback size changed.");
        token.ThrowIfCancellationRequested();
        using var lit = Expose(pixels, targetWidth, targetHeight, info.Pitch)
            ? await plugin.Textures.CreateFromRawAsync(info, pixels, "Forma.Character.Light", token).ConfigureAwait(false)
            : null;
        var original = lit ?? shot;
        // Prefer a second encode at full resolution over immediately losing
        // 44% of the pixels to a resize. Keep existing client byte limits.
        for (int attempt = 0; attempt < 6 && side >= 8; attempt++)
        {
            if (attempt > 1) side = side * 3 / 4;
            props["ImageQuality"] = attempt == 0 ? .97f : .91f;
            token.ThrowIfCancellationRequested();
            int w = Math.Max(1, (width * side + longest / 2) / longest);
            int h = Math.Max(1, (height * side + longest / 2) / longest);
            // Always resample the same snapshot. A retry must not capture a later frame.
            using var scaled = original.Width == w && original.Height == h ? null :
                await plugin.Textures.CreateFromExistingTextureAsync(original,
                    new TextureModificationArgs { NewWidth = w, NewHeight = h, MakeOpaque = true },
                    true, "Forma.Character.Scale", token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var source = scaled ?? original;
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
