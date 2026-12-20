using System.Runtime.InteropServices;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Forma;

internal sealed record ReferenceInput(string? Path = null, byte[]? Encoded = null, byte[]? Rgba = null,
    int Width = 0, int Height = 0);

/// <summary>One read per paste. Never subscribe to clipboard changes or store a copy on disk.</summary>
internal static class ReferenceClipboard
{
    private const uint Dib = 8, UnicodeText = 13, FileDrop = 15, DibV5 = 17;
    private const int MaxEncoded = 16 * 1024 * 1024, MaxPixels = 16_777_216;

    // Open and close on the same thread. A clipboard owner may take time to render
    // its data, so keep that wait and the pixel conversion off the game thread.
    internal static Task<ReferenceInput> ReadAsync(CancellationToken token) => Task.Run(async () =>
    {
        for (int attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            if (OpenClipboard(0)) break;
            if (attempt == 5) throw new IOException("Clipboard busy.");
            await Task.Delay(20, token).ConfigureAwait(false);
        }

        byte[]? bitmap;
        try
        {
            token.ThrowIfCancellationRequested();
            var drop = GetClipboardData(FileDrop);
            if (drop != 0) return DroppedFile(drop);
            foreach (var name in new[] { "PNG", "image/png", "JFIF", "JPEG", "image/jpeg" })
            {
                var format = RegisterClipboardFormatW(name);
                if (format != 0 && Copy(format, MaxEncoded) is { } data && EncodedImage(data))
                    return new ReferenceInput(Encoded: data);
            }
            // Leave room for DWORD row alignment, masks and a small embedded profile.
            const int limit = MaxPixels * 4 + 128 * 1024;
            bitmap = Copy(DibV5, limit) ?? Copy(Dib, limit);
            if (bitmap == null)
            {
                var text = Copy(UnicodeText, 65536) ?? throw new InvalidDataException();
                return TextPath(text);
            }
        }
        finally { CloseClipboard(); }
        return DecodeBitmap(bitmap, token);
    }, token);

    internal static bool EncodedImage(ReadOnlySpan<byte> data)
        => data.Length <= MaxEncoded && data is [137, 80, 78, 71, 13, 10, 26, 10, ..] or [255, 216, 255, ..];

    private static unsafe ReferenceInput DroppedFile(nint handle)
    {
        // The clipboard owns this HDROP. DragFinish would invalidate another app's data.
        if (DragQueryFileW(handle, uint.MaxValue, null, 0) != 1) throw new InvalidDataException();
        uint length = DragQueryFileW(handle, 0, null, 0);
        if (length is 0 or > 32767) throw new InvalidDataException();
        var buffer = new char[length + 1];
        fixed (char* path = buffer)
            if (DragQueryFileW(handle, 0, path, length + 1) != length) throw new InvalidDataException();
        return new(Path: new string(buffer, 0, (int)length));
    }

    internal static ReferenceInput TextPath(ReadOnlySpan<byte> data)
    {
        // GlobalSize can include allocator padding beyond the first terminating NUL.
        var text = MemoryMarshal.Cast<byte, char>(data);
        int end = text.IndexOf('\0');
        if (end < 1) throw new InvalidDataException();
        var path = text[..end].Trim().Trim('"');
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || path.ContainsAny('\r', '\n', '"'))
            throw new InvalidDataException();
        return new(Path: path.ToString());
    }

    private static unsafe byte[]? Copy(uint format, int limit)
    {
        nint handle = GetClipboardData(format);
        if (handle == 0) return null;
        nuint size = GlobalSize(handle);
        if (size == 0 || size > (nuint)limit) return null;
        nint ptr = GlobalLock(handle);
        if (ptr == 0) throw new IOException("Clipboard data unavailable.");
        try
        {
            var data = new ReadOnlySpan<byte>((void*)ptr, (int)size);
            if (format is DibV5 or Dib && !TryLayout(data, out _)) return null;
            return data.ToArray();
        }
        finally { GlobalUnlock(handle); }
    }

    private readonly record struct Layout(int Width, int Height, int Stride, int Start, bool BottomUp,
        int Bytes, bool RedFirst, bool Alpha);

    private static bool TryLayout(ReadOnlySpan<byte> data, out Layout layout)
    {
        layout = default;
        if (data.Length < 40) return false;
        int header = ReadInt32LittleEndian(data);
        int width = ReadInt32LittleEndian(data[4..]), signedHeight = ReadInt32LittleEndian(data[8..]);
        int bits = ReadUInt16LittleEndian(data[14..]), compression = ReadInt32LittleEndian(data[16..]);
        int colors = ReadInt32LittleEndian(data[32..]);
        if (header is not (40 or 52 or 56 or 108 or 124) || header > data.Length ||
            width is < 1 or > 8192 || signedHeight is < -8192 or 0 or > 8192 || width * Math.Abs(signedHeight) > MaxPixels ||
            ReadUInt16LittleEndian(data[12..]) != 1 || bits is not (24 or 32) || colors is < 0 or > 256)
            return false;

        int start = header + colors * 4;
        bool redFirst = false, alpha = bits == 32;
        if (compression is 3 or 6) // BI_BITFIELDS or BI_ALPHABITFIELDS
        {
            if (bits != 32 || (compression == 6 && header == 52)) return false;
            if (header == 40) start += compression == 6 ? 16 : 12;
            if (start > data.Length) return false;
            var red = ReadUInt32LittleEndian(data[40..]);
            var green = ReadUInt32LittleEndian(data[44..]);
            var blue = ReadUInt32LittleEndian(data[48..]);
            if (green != 0xff00 || (red, blue) is not ((0xff0000, 0xff) or (0xff, 0xff0000))) return false;
            redFirst = red == 0xff;
            uint mask = header >= 56 || compression == 6 ? ReadUInt32LittleEndian(data[52..]) : 0;
            if (mask is not (0 or 0xff000000)) return false;
            alpha = mask != 0;
        }
        else if (compression != 0) return false;

        int height = Math.Abs(signedHeight), bytes = bits / 8;
        int stride = (width * bytes + 3) & ~3;
        if (header == 124)
        {
            // Ignore embedded profiles. A packed DIB normally places them after the pixels.
            int profile = ReadInt32LittleEndian(data[112..]), size = ReadInt32LittleEndian(data[116..]);
            if (size != 0)
            {
                if (profile < start || size < 0 || size > data.Length - profile) return false;
                if (profile == start) start += size;
                else if (profile < start + stride * height) return false;
            }
        }
        if (stride * height > data.Length - start) return false;
        layout = new(width, height, stride, start, signedHeight > 0, bytes, redFirst, alpha);
        return true;
    }

    internal static ReferenceInput DecodeBitmap(ReadOnlySpan<byte> data, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (!TryLayout(data, out var l)) throw new InvalidDataException();
        var rgba = new byte[l.Width * l.Height * 4];
        int dst = 0;
        bool anyAlpha = false;
        for (int y = 0; y < l.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            int src = l.Start + (l.BottomUp ? l.Height - 1 - y : y) * l.Stride;
            for (int x = 0; x < l.Width; x++, src += l.Bytes)
            {
                rgba[dst++] = data[src + (l.RedFirst ? 0 : 2)];
                rgba[dst++] = data[src + 1];
                rgba[dst++] = data[src + (l.RedFirst ? 2 : 0)];
                byte alpha = l.Alpha ? data[src + 3] : (byte)255;
                rgba[dst++] = alpha;
                anyAlpha |= alpha != 0;
            }
        }
        // Common BGRX screen grabs leave the reserved byte at zero everywhere.
        if (!anyAlpha)
            for (int i = 3; i < rgba.Length; i += 4) rgba[i] = 255;
        return new(Rgba: rgba, Width: l.Width, Height: l.Height);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetClipboardData(uint format);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint RegisterClipboardFormatW(string name);

    [DllImport("shell32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern unsafe uint DragQueryFileW(nint drop, uint index, char* path, uint length);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nuint GlobalSize(nint memory);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GlobalLock(nint memory);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GlobalUnlock(nint memory);
}
