using Column = HCDE.Client.VmSwPalFuzz1509Slice.Column;

namespace HCDE.Client;

/// <summary>Draws truecolor fuzz with fixed-point phase scaling and opaque output.</summary>
public static class VmSwTruecolorFuzz1517Slice
{
    private const int FractionBits = 16;
    private const int ReferenceHeight = 200;
    private const int FullBrightness = 32;

    public static void DrawScaled(Column column, Span<uint> framebuffer, ReadOnlySpan<int> shadeOffsets,
        ReadOnlySpan<int> randomX)
    {
        var top = Math.Max(column.Top, 1);
        var bottom = Math.Min(column.Bottom, column.ViewHeight);
        if (bottom < top)
            return;

        var offset = Destination(column, top);
        var scaledX = column.X * ReferenceHeight / column.ViewHeight;
        var initialPhase = randomX[scaledX % randomX.Length] + column.Position;
        var step = (ReferenceHeight << FractionBits) / column.ViewHeight;
        var period = shadeOffsets.Length << FractionBits;
        var phase = ((initialPhase << FractionBits) + top * step) % period;
        for (var y = top; y <= bottom; y++)
        {
            var brightness = FullBrightness - shadeOffsets[phase >> FractionBits];
            framebuffer[offset] = Darken(framebuffer[offset], brightness);
            offset += column.Pitch;
            phase = (phase + step) % period;
        }
    }

    public static void DrawUnscaled(Column column, Span<uint> framebuffer, ReadOnlySpan<int> shadeOffsets)
    {
        var top = Math.Max(column.Top, 1);
        var bottom = Math.Min(column.Bottom, column.ViewHeight);
        if (bottom < top)
            return;

        var offset = Destination(column, top);
        var phase = column.Position % shadeOffsets.Length;
        for (var y = top; y <= bottom; y++)
        {
            var brightness = FullBrightness - shadeOffsets[phase];
            framebuffer[offset] = Darken(framebuffer[offset], brightness);
            offset += column.Pitch;
            phase = NextPhase(phase, shadeOffsets.Length);
        }
    }

    public static void DrawClassic(Column column, Span<uint> framebuffer, ReadOnlySpan<int> pixelOffsets)
    {
        var top = Math.Max(column.Top, 1);
        var bottom = Math.Min(column.Bottom, column.ViewHeight);
        if (bottom < top)
            return;

        var offset = Destination(column, top);
        var phase = column.Position % pixelOffsets.Length;
        for (var y = top; y <= bottom; y++)
        {
            // Read from the live framebuffer so a previous fuzz row can feed this one.
            var neighbor = framebuffer[offset + pixelOffsets[phase]];
            framebuffer[offset] = Darken(neighbor, 24);
            offset += column.Pitch;
            phase = NextPhase(phase, pixelOffsets.Length);
        }
    }

    private static int Destination(Column column, int top)
    {
        // The truecolor framebuffer is addressed in pixels, including its pitch.
        return column.Origin + top * column.Pitch + column.X;
    }

    private static int NextPhase(int phase, int period)
    {
        phase++;
        return phase == period ? 0 : phase;
    }

    private static uint Darken(uint pixel, int brightness)
    {
        var red = (((pixel >> 16) & 255) * (uint)brightness) >> 5;
        var green = (((pixel >> 8) & 255) * (uint)brightness) >> 5;
        var blue = ((pixel & 255) * (uint)brightness) >> 5;
        return 0xff000000u | (red << 16) | (green << 8) | blue;
    }
}
