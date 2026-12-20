using System.Text;
using Forma;
using static System.Buffers.Binary.BinaryPrimitives;

internal static class ReferenceClipboardTests
{
    // Synthetic data only. Running the test suite must never inspect or replace the user's clipboard.
    internal static void Run(Action<string, bool> check)
    {
        static byte[] Bitmap(int width, int height, ushort bits, byte[] pixels,
            int header = 40, int compression = 0, bool redFirst = false)
        {
            int start = header + (header == 40 ? compression switch { 3 => 12, 6 => 16, _ => 0 } : 0);
            var data = new byte[start + pixels.Length];
            WriteInt32LittleEndian(data, header);
            WriteInt32LittleEndian(data.AsSpan(4), width);
            WriteInt32LittleEndian(data.AsSpan(8), height);
            WriteUInt16LittleEndian(data.AsSpan(12), 1);
            WriteUInt16LittleEndian(data.AsSpan(14), bits);
            WriteInt32LittleEndian(data.AsSpan(16), compression);
            if (compression is 3 or 6)
            {
                WriteInt32LittleEndian(data.AsSpan(40), redFirst ? 0xff : 0xff0000);
                WriteInt32LittleEndian(data.AsSpan(44), 0xff00);
                WriteInt32LittleEndian(data.AsSpan(48), redFirst ? 0xff0000 : 0xff);
                if (start >= 56) WriteUInt32LittleEndian(data.AsSpan(52), 0xff000000);
            }
            pixels.CopyTo(data, start);
            return data;
        }
        static bool Invalid(byte[] data)
        {
            try { ReferenceClipboard.DecodeBitmap(data); return false; }
            catch (InvalidDataException) { return true; }
        }
        var padded = Bitmap(1, 2, 24, [30, 20, 10, 248, 3, 2, 1, 249]);
        var image = ReferenceClipboard.DecodeBitmap(padded);
        check("clipboard: padded bottom-up BGR rows become top-down RGBA",
            image is { Width: 1, Height: 2, Path: null, Encoded: null, Rgba: [1, 2, 3, 255, 10, 20, 30, 255] });
        var screenshot = Bitmap(1, -2, 32, [8, 7, 6, 0, 9, 0, 0, 0]);
        check("clipboard: opaque top-down screenshot when reserved alpha bytes are zero",
            ReferenceClipboard.DecodeBitmap(screenshot).Rgba is [6, 7, 8, 255, 0, 0, 9, 255]);
        var v5 = Bitmap(2, 1, 32, [30, 20, 10, 0, 3, 2, 1, 99], 124, 3);
        check("clipboard: V5 bitfields preserve real transparency and channel order",
            ReferenceClipboard.DecodeBitmap(v5).Rgba is [10, 20, 30, 0, 1, 2, 3, 99]);
        var swapped = Bitmap(1, 1, 32, [44, 55, 66, 77], 40, 6, true);
        check("clipboard: RGB and BGR masks stored after the info header",
            ReferenceClipboard.DecodeBitmap(swapped).Rgba is [44, 55, 66, 77] &&
            ReferenceClipboard.DecodeBitmap(Bitmap(1, 1, 32, [11, 22, 33, 99], 40, 3)).Rgba is [33, 22, 11, 255]);
        WriteInt32LittleEndian(swapped.AsSpan(40), 0x7fff);
        WriteInt32LittleEndian(v5.AsSpan(112), int.MaxValue);
        WriteInt32LittleEndian(v5.AsSpan(116), 4);
        check("clipboard: unsupported masks, profiles and compression are rejected",
            Invalid(swapped) && Invalid(v5) && Invalid(Bitmap(1, 1, 24, [1, 2, 3, 4], compression: 1)));
        check("clipboard: truncated, oversized and overflowing DIBs are rejected before allocation",
            Invalid([]) && Invalid(padded[..^1]) && Invalid(Bitmap(8193, 1, 24, [])) &&
            Invalid(Bitmap(8192, 8192, 32, [])) && Invalid(Bitmap(1, int.MinValue, 32, [])) &&
            Invalid(Bitmap(-1, -2, 32, [])) && Invalid(Bitmap(0, 3, 32, [])));
        check("clipboard: PNG and JPEG signatures recognized without accepting a random byte stream",
            ReferenceClipboard.EncodedImage([137,80,78,71,13,10,26,10,0]) &&
            ReferenceClipboard.EncodedImage([255,216,255,225]) &&
            !ReferenceClipboard.EncodedImage([137,80,78,71,0]) && !ReferenceClipboard.EncodedImage([0,1,2]));
        static string? PathOf(string text)
        {
            try { return ReferenceClipboard.TextPath(Encoding.Unicode.GetBytes(text)).Path; }
            catch (InvalidDataException) { return null; }
        }
        const string file = @"D:\Bilder\Profil größe 02.jpg";
        check("clipboard: Windows Copy as path accepts spaces, Unicode and allocator padding",
            PathOf($" \"{file}\" \0xyz") == file && PathOf($"{file}\0") == file);
        check("clipboard: reject a list, network path, URL or unbounded clipboard string",
            PathOf($"{file}\r\n{file}\0") == null && PathOf("\\\\host\\x.png\0") == null &&
            PathOf("https://example.invalid/x.png\0") == null && PathOf(file) == null);
        bool cancelled = false;
        try { ReferenceClipboard.DecodeBitmap(screenshot, new CancellationToken(true)); }
        catch (OperationCanceledException) { cancelled = true; }
        check("clipboard: cancellation stops image conversion", cancelled);

        static bool AcceptHeader(byte[] bytes)
        {
            try { ReferenceImages.Validate(bytes); return true; }
            catch (Exception ex) when (ex is InvalidDataException or ReferenceImages.TooLarge) { return false; }
        }
        byte[] frame = [0xff,0xd8, 0xff,0xe1,0,6,1,2,3,4, 0xff,0xc2,0,11,8,2,0,3,0,1,1,0x11,0];
        check("reference input: progressive JPEG with EXIF and bounded frame",
            AcceptHeader(frame) && !AcceptHeader(frame[..^1]));
        frame[17] = 0xff;
        var bomb = new byte[33];
        new byte[] { 137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82 }.CopyTo(bomb, 0);
        WriteUInt32BigEndian(bomb.AsSpan(16), 8192);
        WriteUInt32BigEndian(bomb.AsSpan(20), 8192);
        check("reference input: reject oversized JPEG and PNG before allocating textures",
            !AcceptHeader(frame) && !AcceptHeader(bomb));
        static bool IsLocal(string file)
        {
            try { return ReferenceImages.CleanPath(file).Length != 0; }
            catch (ReferenceImages.InvalidPath) { return false; }
        }
        check("reference input: a single local image only, no URLs, device paths, streams or folders",
            !IsLocal(@"\\?\C:\photo.png") && !IsLocal(@"C:\image.jpg:other.png") &&
            !IsLocal(@"\\host\photo.png") && !IsLocal("https://example.invalid/photo.jpg") && !IsLocal("photo.jpg") &&
            ReferenceImages.OneImage(["x.JPEG"], []) && !ReferenceImages.OneImage(["x.JPG"], ["folder"]) &&
            !ReferenceImages.OneImage(["x.exe"], []) && !ReferenceImages.OneImage([], []));
        check("reference prompts: every face and body landmark has its own next click",
            new[] { false, true }.All(body => Enumerable.Range(0, 12).All(i =>
                SculptWindow.ReferencePrompt(body, i) != Loc.T("Complete") &&
                SculptWindow.ReferencePrompt(body, i) != SculptWindow.ReferencePrompt(body, i+1))));
    }
}
