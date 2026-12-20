using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Forma;

internal static class CharacterPictureTests
{
    public class FakeService : DispatchProxy
    {
        internal Func<string, object?[], object?> Call = null!;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => Call(method!.Name, args ?? []);
    }

    private static T Fake<T>(Func<string, object?[], object?> call) where T : class
    {
        var result = DispatchProxy.Create<T, FakeService>();
        ((FakeService)(object)result).Call = call;
        return result;
    }

    internal static void Run(Action<string, bool> check)
    {
        var plugin = (Plugin)RuntimeHelpers.GetUninitializedObject(typeof(Plugin));
        void Set(string property, object value) => typeof(Plugin).GetField("<" + property + ">k__BackingField",
            BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(plugin, value);
        var crop = new CharacterCrop(11, new(.25f, .25f), new(.75f, .75f)) { ViewportSize = new(2048, 4096) };
        int width = 1024, height = 2048, shots = 0, wraps = 0, disposed = 0;
        var sizes = new List<(int, int)>();
        var streams = new List<Stream>();
        using var cancel = new CancellationTokenSource();
        bool cancelInEncoder = false, corrupt = false;
        var token = cancel.Token;
        var jpeg = Guid.NewGuid();
        var encoder = Fake<IBitmapCodecInfo>((method, _) => method switch
        {
            "get_Extensions" => new[] { ".JPEG" },
            "get_ContainerGuid" => jpeg,
            _ => throw new InvalidOperationException(method)
        });
        IDalamudTextureWrap Texture(int w, int h)
        {
            wraps++;
            return Fake<IDalamudTextureWrap>((method, _) =>
            {
                if (method == "get_Width") return w;
                if (method == "get_Height") return h;
                if (method == "Dispose") { disposed++; return null; }
                throw new InvalidOperationException(method);
            });
        }
        Set("Textures", Fake<ITextureProvider>((method, args) =>
        {
            if ((CancellationToken)args[^1]! != token) throw new InvalidOperationException("Lost capture token.");
            if (method == "CreateFromImGuiViewportAsync")
            {
                var options = (ImGuiViewportTextureArgs)args[0]!;
                if (options.ViewportId != crop.ViewportId || options.Uv0 != crop.Uv0 || options.Uv1 != crop.Uv1 ||
                    options.AutoUpdate || options.KeepTransparency || !options.TakeBeforeImGuiRender)
                    throw new InvalidOperationException("Unexpected capture region or render stage.");
                shots++;
                return Task.FromResult(Texture(width, height));
            }
            if (method == "CreateFromExistingTextureAsync" && args[2] is true)
            {
                var resize = (TextureModificationArgs)args[1]!;
                return Task.FromResult(Texture(resize.NewWidth, resize.NewHeight));
            }
            throw new InvalidOperationException(method);
        }));
        int oversized = 1;
        Set("Readback", Fake<ITextureReadbackProvider>((method, args) =>
        {
            if (method == "GetSupportedImageEncoderInfos") return new[] { encoder };
            if (method != "SaveToStreamAsync" || args[2] is not MemoryStream stream ||
                (Guid)args[1]! != jpeg || args[4] is not true || args[5] is not true || (CancellationToken)args[6]! != token)
                throw new InvalidOperationException(method);
            var source = (IDalamudTextureWrap)args[0]!;
            streams.Add(stream);
            sizes.Add((source.Width, source.Height));
            stream.SetLength(oversized-- > 0 ? 180001 : 180000);
            stream.Write([0xff, 0xd8, 0xff]);
            stream.Position = stream.Length - 2;
            if (!corrupt) stream.Write([0xff, 0xd9]);
            if (cancelInEncoder) cancel.Cancel();
            return Task.CompletedTask;
        }));
        byte[] Capture(CharacterCrop request) => CharacterPicture.CaptureAsync(plugin, request, token).GetAwaiter().GetResult();
        bool Fails<T>(CharacterCrop request) where T : Exception
        {
            try { Capture(request); return false; }
            catch (T) { return true; }
        }
        bool Released() => disposed == wraps && streams.All(s => !s.CanWrite);
        check("picture: reject default, invalid and oversized bounds before reading pixels",
            Fails<InvalidDataException>(default) && Fails<InvalidDataException>(crop with { Uv1 = default }) &&
            Fails<InvalidDataException>(crop with { Uv0 = new(float.NaN) }) &&
            Fails<InvalidDataException>(crop with { Uv0 = new(-.1f, 0) }) &&
            Fails<InvalidDataException>(crop with { Uv0 = default, Uv1 = Vector2.One }) &&
            Fails<InvalidDataException>(crop with { Uv0 = default, Uv1 = new(.8f, .6f) }) && shots == 0);
        check("picture: one pre-ImGui crop, preserve aspect and downsample again above byte budget",
            Capture(crop).Length == 180000 && shots == 1 && sizes.SequenceEqual([(512, 1024), (384, 768)]) && Released());
        width = 2048;
        height = 4096;
        check("picture: never encode an unexpected full viewport", Fails<InvalidDataException>(crop) && sizes.Count == 2 && Released());
        crop = crop with { ViewportSize = new(1600, 900) };
        width = 800;
        height = 450;
        check("picture: smaller captures stay at native resolution", Capture(crop).Length == 180000 &&
            sizes[^1] == (800, 450) && Released());
        corrupt = true;
        check("picture: incomplete JPEG rejected with resource cleanup", Fails<InvalidDataException>(crop) && Released());
        corrupt = false;
        oversized = 99;
        check("picture: oversized output has a bounded retry count", Fails<InvalidDataException>(crop) &&
            shots == 5 && sizes.Count == 9 && Released());
        oversized = 0;
        cancelInEncoder = true;
        check("picture: cancellation after encode discards result, releases textures and prevents another capture",
            Fails<OperationCanceledException>(crop) && Fails<OperationCanceledException>(crop) && shots == 6 && Released());
    }
}
