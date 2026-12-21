using System.Buffers.Binary;
using System.Numerics;
using Forma.Model;

namespace Forma;

internal enum StudioBackdrop { Plain, Midnight, Dawn, Mist }

/// <summary>Studio approximations of the material's own colors. No changes to game shaders,
/// dyes, skin color, mod options or game files. Missing surfaces retain their clay shading.</summary>
internal sealed record StudioMaterial(TexImage? Color, TexImage? Index, TexImage? Normal,
    Vector3[] Rows, bool Hair, bool Skin, bool Iris)
{
    internal static Vector4 Texel(TexImage image, Vector2 uv)
    {
        int x = Math.Clamp((int)((uv.X - MathF.Floor(uv.X)) * image.Width), 0, image.Width - 1);
        int y = Math.Clamp((int)((uv.Y - MathF.Floor(uv.Y)) * image.Height), 0, image.Height - 1);
        int i = image.At(x, y);
        var p = image.Rgba;
        return new Vector4(p[i], p[i + 1], p[i + 2], p[i + 3]) / 255;
    }

    internal bool Sample(Vector2 uv, out Vector3 tint)
        => Sample(uv,out tint,out _);

    internal bool Sample(Vector2 uv, out Vector3 tint, out float opacity)
    {
        tint = Vector3.One;
        opacity = 1;
        var normal = Normal != null ? Texel(Normal, uv) : new Vector4(.5f, .5f, 1, 1);
        if (Hair)
        {
            opacity = Math.Clamp((normal.W-.06f)/.88f,0,1);
            if (opacity <= 0) return false;
        }
        if (!Hair && !Skin && !Iris && Normal != null && normal.Z < .33f) return false;
        if (Color != null)
        {
            var c = Texel(Color, uv);
            if (!Skin && !Iris && Normal == null)
            {
                opacity = c.W;
                if (opacity < .01f) return false;
            }
            tint = new(c.X, c.Y, c.Z);
        }
        else if (Hair) tint = new Vector3(.43f, .34f, .32f) * (.66f + normal.Z * .48f);
        else if (Skin) tint = new(.92f, .81f, .74f);
        else if (Iris) tint = new(.42f, .49f, .58f);
        if (Index != null && Rows.Length == 32)
        {
            var index = Texel(Index, uv);
            var pair = Math.Clamp((int)MathF.Round(index.X * 15), 0, 15) * 2;
            tint *= Vector3.SquareRoot(Vector3.Lerp(Rows[pair + 1], Rows[pair], index.Y));
        }
        if (Normal != null) tint *= 1 + .21f * (normal.Y - normal.X);
        return true;
    }
}

internal sealed class StudioMaterials
{
    private readonly Dictionary<(int Slot, int Material), StudioMaterial> _materials = [];
    internal int Count => _materials.Count;
    internal void Set(int slot, int material, StudioMaterial surface) => _materials[(slot, material)] = surface;
    internal StudioMaterial? Get(int slot, int material) => _materials.GetValueOrDefault((slot, material));

    // Run once on the render worker. Only paths for the player's already loaded resources
    // are eligible, never arbitrary file names embedded in the contents of a material.
    internal static StudioMaterials Load(IReadOnlyList<LiveModel> models, Func<string, byte[]?> game, CancellationToken token)
    {
        var result = new StudioMaterials();
        var loaded = new Dictionary<string, TexImage?>(StringComparer.OrdinalIgnoreCase);
        int remaining = 14 * 1024 * 1024; // texels, up to 56 MiB of decoded RGBA
        int requests = 0;
        foreach (var model in models.Where(m => !m.IsBodyProxy).OrderBy(m => m.Part == "face" ? -1 : m.Slot))
        for (int i = 0; i < model.Materials.Length && requests < 128; i++)
        {
            token.ThrowIfCancellationRequested();
            if (model.Materials[i] is not { } live) continue;
            requests++;
            try
            {
                if (ModelSource.ReadResource(live.Path, game, 512 * 1024, ".mtrl") is not { } bytes ||
                    MaterialFile.Read(bytes, out _) is not { } material) continue;
                TexImage? Map(uint id)
                {
                    if (!material.Samplers.TryGetValue(id, out int index) || index < 0 || index >= live.Textures.Length) return null;
                    var path = live.Textures[index];
                    if (string.IsNullOrEmpty(path) || !path.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)) return null;
                    if (loaded.TryGetValue(path, out var cached)) return cached;
                    if (loaded.Count >= 64 || remaining < 4096) return null;
                    token.ThrowIfCancellationRequested();
                    loaded[path] = null;
                    try
                    {
                        var image = LoadTexture(path, game, remaining);
                        if (image != null) remaining -= image.Width * image.Height;
                        return loaded[path] = image;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException) { return null; }
                }

                var color = Map(MaterialFile.SamplerDiffuse);
                var index = Map(MaterialFile.SamplerIndex);
                var normal = Map(MaterialFile.SamplerNormal);
                var rows = material.RowValues.Select(r => Vector3.Clamp(new Vector3(r[0], r[1], r[2]), Vector3.Zero, new(4))).ToArray();
                if (color != null || index != null && rows.Length == 32 || normal != null)
                    result.Set(model.Slot, i, new(color, index, normal, rows, material.IsHair, material.IsSkin, material.IsIris));
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { /* optional material */ }
        }
        return result;
    }

    internal static TexImage? LoadTexture(string path, Func<string, byte[]?> game, int remaining)
    {
        if (!ModelSource.ValidResource(path, ".tex")) return null;
        // Never load a full high-resolution mod texture just to use a small mip.
        using var file = Path.IsPathRooted(path) ? new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.RandomAccess) : null;
        byte[]? data;
        if (file == null) data = game(path);
        else
        {
            if (file.Length is < TexDecoder.HeaderSize or > 512 * 1024 * 1024) return null;
            data = new byte[TexDecoder.HeaderSize];
            file.ReadExactly(data);
        }
        if (data == null || TexDecoder.ReadHeader(data) is not { } header) return null;
        int mip = 0;
        long offset = header.Surfaces[0] == 0 ? TexDecoder.HeaderSize : header.Surfaces[0];
        while (true)
        {
            int w = Math.Max(1, header.Width >> mip), h = Math.Max(1, header.Height >> mip);
            if (TexDecoder.MipBytes(header.Format, w, h) is not { } size) return null;
            if (Math.Max(w, h) <= 512 && w * h <= remaining || mip + 1 == header.Mips)
            {
                if (w * h > Math.Min(remaining, 1024 * 1024) || offset < TexDecoder.HeaderSize ||
                    offset + size > (file?.Length ?? data.Length)) return null;
                if (file == null) return TexDecoder.Decode(data, out _, mip);
                var buffer = new byte[TexDecoder.HeaderSize + size];
                data.CopyTo(buffer, 0);
                BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(8), (ushort)w);
                BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(10), (ushort)h);
                buffer[14] = 1;
                BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(28), TexDecoder.HeaderSize);
                file.Position = offset;
                file.ReadExactly(buffer.AsSpan(TexDecoder.HeaderSize));
                return TexDecoder.Decode(buffer, out _);
            }
            offset += size;
            if (header.Surfaces[++mip] > header.Surfaces[0]) offset = header.Surfaces[mip];
        }
    }
}
