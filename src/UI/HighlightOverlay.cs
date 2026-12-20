using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Forma;

internal static class HighlightOverlay
{
    // Interpolate across a regular grid with identical colours on shared edges.
    // No translucent mesh polygons, edge AA fringes or overlapping discs.
    internal static void Draw(ImDrawListPtr draw, Vector2 corner, float step, ReadOnlySpan<float> mask, uint color)
        => Draw(draw, corner, new Vector2(step), SurfaceHighlight.Size, SurfaceHighlight.Size, mask, color);

    internal static void Draw(ImDrawListPtr draw, Vector2 corner, Vector2 step, int width, int height, ReadOnlySpan<float> mask, uint color)
    {
        var rgb = color & 0x00ffffff;
        var opacity = color >> 24;
        if (opacity == 0 || width < 2 || height < 2 || width > RegionMask.Limit || height > RegionMask.Limit || mask.Length != width * height) return;
        Span<uint> colors = stackalloc uint[width * height];
        for (int i = 0; i < colors.Length; i++)
            colors[i] = rgb | ((uint)(mask[i] * opacity + .5f) << 24);
        for (int y = 0; y < height - 1; y++)
        for (int x = 0; x < width - 1; x++)
        {
            int i = y * width + x;
            uint a = colors[i], b = colors[i + 1], c = colors[i + width + 1], d = colors[i + width];
            if ((a | b | c | d) >> 24 == 0) continue;
            var min = corner + new Vector2(x, y) * step;
            var max = corner + new Vector2(x + 1, y + 1) * step;
            draw.AddRectFilledMultiColor(min, max, a, b, c, d);
        }
    }
}
