namespace HCDE.Client;

/// <summary>Applies paletted fuzz columns and in-place fog boundary remapping.</summary>
public static class VmSwPalFuzz1509Slice
{
    private const int FractionBits = 16;
    private const int ReferenceHeight = 200;
    private const int PaletteSize = 256;
    private const int ClassicShade = 6;

    public readonly record struct Column(int Origin, int Pitch, int X, int Top, int Bottom,
        int ViewHeight, int Position);

    public static void DrawScaled(Column column, Span<byte> framebuffer, ReadOnlySpan<int> shadeRows,
        ReadOnlySpan<int> randomX, ReadOnlySpan<byte> colormaps)
    {
        var top = Math.Max(column.Top, 1);
        var bottom = Math.Min(column.Bottom, column.ViewHeight);
        if (top > bottom)
            return;

        var offset = column.Origin + top * column.Pitch + column.X;
        var scaledX = column.X * ReferenceHeight / column.ViewHeight;
        var phase = randomX[scaledX % randomX.Length] + column.Position;
        var step = (ReferenceHeight << FractionBits) / column.ViewHeight;
        var period = shadeRows.Length << FractionBits;
        var fuzz = ((phase << FractionBits) + top * step) % period;
        for (var y = top; y <= bottom; y++)
        {
            var row = shadeRows[fuzz >> FractionBits];
            framebuffer[offset] = colormaps[row * PaletteSize + framebuffer[offset]];
            offset += column.Pitch;
            fuzz = (fuzz + step) % period;
        }
    }

    public static void DrawUnscaled(Column column, Span<byte> framebuffer, ReadOnlySpan<int> shadeRows,
        ReadOnlySpan<byte> colormaps)
    {
        var top = Math.Max(column.Top, 1);
        var bottom = Math.Min(column.Bottom, column.ViewHeight);
        if (top > bottom)
            return;

        var offset = column.Origin + top * column.Pitch + column.X;
        var fuzz = column.Position % shadeRows.Length;
        for (var y = top; y <= bottom; y++)
        {
            var row = shadeRows[fuzz];
            framebuffer[offset] = colormaps[row * PaletteSize + framebuffer[offset]];
            offset += column.Pitch;
            fuzz++;
            if (fuzz == shadeRows.Length)
                fuzz = 0;
        }
    }

    public static void DrawClassic(Column column, Span<byte> framebuffer, ReadOnlySpan<int> pixelOffsets,
        ReadOnlySpan<byte> colormaps)
    {
        var top = Math.Max(column.Top, 1);
        var bottom = Math.Min(column.Bottom, column.ViewHeight);
        if (top > bottom)
            return;

        // Classic fuzz consumes the byte offsets supplied for this framebuffer pitch.
        var map = colormaps.Slice(ClassicShade * PaletteSize, PaletteSize);
        var offset = column.Origin + top * column.Pitch + column.X;
        var fuzz = column.Position % pixelOffsets.Length;
        for (var y = top; y <= bottom; y++)
        {
            var source = offset + pixelOffsets[fuzz];
            framebuffer[offset] = map[framebuffer[source]];
            offset += column.Pitch;
            fuzz++;
            if (fuzz == pixelOffsets.Length)
                fuzz = 0;
        }
    }

    public static void DrawFogBoundary(Span<byte> framebuffer, int rowOffset, int firstX, int lastX,
        ReadOnlySpan<byte> colormap)
    {
        if (lastX < firstX)
            return;
        var pixels = framebuffer.Slice(rowOffset + firstX, lastX - firstX + 1);
        for (var x = 0; x < pixels.Length; x++)
            pixels[x] = colormap[pixels[x]];
    }
}
