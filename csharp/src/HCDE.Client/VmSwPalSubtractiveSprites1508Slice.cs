using Blend = HCDE.Client.VmSwPalWallColumns1502Slice.BlendMethod;
using Column = HCDE.Client.VmSwPalTranslatedColumns1506Slice.Column;

namespace HCDE.Client;

/// <summary>Draws translated subtractive and reverse-subtractive paletted sprites.</summary>
public sealed class VmSwPalSubtractiveSprites1508Slice(ReadOnlyMemory<VmPaletteEntry> palette,
    VmColorBlendTableSet tables)
{
    private const int FractionBits = 16;
    private const uint CarryMask = 0x40100400;
    private const uint FractionMask = 0x01f07c1f;

    public enum Mode { TranslatedSubtract, ReverseSubtract, TranslatedReverseSubtract }

    public void Draw(Mode mode, Blend method, Column column, Span<byte> destination, ReadOnlySpan<byte> source,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<byte> translation,
        ReadOnlySpan<uint> sourceBlend, ReadOnlySpan<uint> destinationBlend)
    {
        if (column.Count <= 0)
            return;
        ValidateDestination(column, destination.Length);

        var translated = mode != Mode.ReverseSubtract;
        var reverse = mode != Mode.TranslatedSubtract;
        var offset = column.Offset;
        var fraction = column.Fraction;
        var colors = palette.Span;
        for (var row = 0; row < column.Count; row++)
        {
            var texel = source[fraction >> FractionBits];
            var foreground = colormap[translated ? translation[texel] : texel];
            var background = destination[offset];
            if (method == Blend.Packed)
            {
                var fg = sourceBlend[foreground];
                var bg = destinationBlend[background];
                destination[offset] = reverse ? SubtractPacked(bg, fg) : SubtractPacked(fg, bg);
            }
            else
            {
                destination[offset] = SubtractRgb(colors[foreground], colors[background], column, reverse);
            }

            offset += column.Pitch;
            fraction = unchecked(fraction + column.Step);
        }
    }

    private byte SubtractPacked(uint minuend, uint subtrahend)
    {
        // A retained carry marks a channel that did not underflow.
        var difference = unchecked((minuend | CarryMask) - subtrahend);
        var carries = difference & CarryMask;
        var channelMask = carries - (carries >> 5);
        var packed = (difference & channelMask) | FractionMask;
        return tables.Rgb32k[(int)(packed & (packed >> 15))];
    }

    private byte SubtractRgb(VmPaletteEntry foreground, VmPaletteEntry background, Column column, bool reverse)
    {
        var red = SubtractChannel(foreground.R, background.R, column, reverse);
        var green = SubtractChannel(foreground.G, background.G, column, reverse);
        var blue = SubtractChannel(foreground.B, background.B, column, reverse);
        return tables.Rgb256k[(red * 64 + green) * 64 + blue];
    }

    private static int SubtractChannel(byte foreground, byte background, Column column, bool reverse)
    {
        var fg = foreground * column.SourceAlpha;
        var bg = background * column.DestinationAlpha;
        var difference = reverse ? bg - fg : fg - bg;
        return Math.Max(difference >> 18, 0);
    }

    private static void ValidateDestination(Column column, int length)
    {
        var last = column.Offset + (long)(column.Count - 1) * column.Pitch;
        if ((uint)column.Offset >= (uint)length || (ulong)last >= (ulong)length)
            throw new ArgumentOutOfRangeException(nameof(column), "The destination column exceeds the framebuffer.");
    }
}
