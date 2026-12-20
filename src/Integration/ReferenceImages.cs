using System.Buffers.Binary;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;

namespace Forma;

/// <summary>Local reference input only. Windows bitmaps stay in RAM and never pass through a temporary file.</summary>
internal static class ReferenceImages
{
    internal const int MaxBytes = 16 * 1024 * 1024;
    internal sealed class TooLarge : Exception;
    internal sealed class InvalidPath : Exception;
    internal sealed class ClipboardEmpty : Exception;
    internal sealed class ClipboardBusy : Exception;
    internal sealed record Loaded(string Path, IDalamudTextureWrap Texture);

    internal static bool IsImage(string? path)
        => Path.GetExtension(path)?.ToLowerInvariant() is ".png" or ".jpg" or ".jpeg";

    internal static bool OneImage(IReadOnlyList<string> files, IReadOnlyList<string> directories)
        => files.Count == 1 && directories.Count == 0 && IsImage(files[0]);

    internal static string CleanPath(string path)
    {
        path = path.Trim().Trim('"');
        if (path.Length < 4 || path.Length > 32767 || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            !Path.IsPathFullyQualified(path) || path.AsSpan(2).Contains(':') || !IsImage(path) ||
            path.AsSpan().ContainsAny('\0', '\n', '\r') ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new InvalidPath();
        return Path.GetFullPath(path);
    }

    internal static async Task<Loaded> LoadAsync(ITextureProvider textures, string? path,
        Func<CancellationToken, Task<ReferenceInput>> clipboard, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ReferenceInput input;
        if (path != null) input = new(Path: path);
        else
        {
            try { input = await clipboard(token).ConfigureAwait(false); }
            catch (InvalidDataException) { throw new ClipboardEmpty(); }
            catch (IOException) { throw new ClipboardBusy(); }
        }
        token.ThrowIfCancellationRequested();
        if (input.Rgba is { } pixels)
        {
            if (input.Width is <= 0 or > 8192 || input.Height is <= 0 or > 8192 ||
                input.Width * input.Height > 16_777_216 || pixels.Length != input.Width * input.Height * 4)
                throw new InvalidDataException();
            var spec = RawImageSpecification.Rgba32(input.Width, input.Height);
            return new("", await textures.CreateFromRawAsync(spec, pixels, "Forma.Reference", token).ConfigureAwait(false));
        }
        var source = "";
        var data = input.Encoded;
        if (data == null)
        {
            source = CleanPath(input.Path ?? "");
            using var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, true);
            var length = stream.Length;
            if (length > MaxBytes) throw new TooLarge();
            if (length <= 0) throw new InvalidDataException();
            data = new byte[length];
            await stream.ReadExactlyAsync(data, token).ConfigureAwait(false);
        }
        Validate(data);
        token.ThrowIfCancellationRequested();
        return new(source, await textures.CreateFromImageAsync(data, "Forma.Reference", token).ConfigureAwait(false));
    }

    // Bound the *decoded* texture as well as the file size. Let Dalamud decode the image.
    internal static void Validate(ReadOnlySpan<byte> data)
    {
        if (data.Length > MaxBytes) throw new TooLarge();
        if (data.Length >= 33 && data[0] == 137 && data[1..].StartsWith("PNG\r\n\x1a\n"u8) &&
            data[12..].StartsWith("IHDR"u8) && BinaryPrimitives.ReadUInt32BigEndian(data[8..]) == 13)
        {
            CheckSize(BinaryPrimitives.ReadUInt32BigEndian(data[16..]), BinaryPrimitives.ReadUInt32BigEndian(data[20..]));
            return;
        }
        if (data.Length < 4 || data[0] != 0xff || data[1] != 0xd8) throw new InvalidDataException();
        // Walk JPEG segments up to the frame header, including EXIF and progressive JPEGs.
        int at = 2;
        while (at < data.Length && data[at] == 0xff)
        {
            do { at++; } while (at < data.Length && data[at] == 0xff);
            if (at + 3 > data.Length) break;
            int marker = data[at++];
            if (marker is 0xda or 0xd9) break;
            if (marker is 1 or >= 0xd0 and <= 0xd7) continue;
            int size = BinaryPrimitives.ReadUInt16BigEndian(data[at..]);
            if (size < 2 || size > data.Length - at) break;
            if (marker is >= 0xc0 and <= 0xcf and not (0xc4 or 0xc8 or 0xcc) && size >= 8)
            {
                CheckSize(BinaryPrimitives.ReadUInt16BigEndian(data[(at + 5)..]),
                    BinaryPrimitives.ReadUInt16BigEndian(data[(at + 3)..]));
                return;
            }
            at += size;
        }
        throw new InvalidDataException();
    }

    private static void CheckSize(uint width, uint height)
    {
        if (width == 0 || height == 0) throw new InvalidDataException();
        if (width > 8192 || height > 8192 || width * height > 33_554_432) throw new TooLarge();
    }
}
