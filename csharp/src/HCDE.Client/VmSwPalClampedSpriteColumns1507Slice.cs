using Blend = HCDE.Client.VmSwPalWallColumns1502Slice.BlendMethod;
using Column = HCDE.Client.VmSwPalTranslatedColumns1506Slice.Column;

namespace HCDE.Client;

/// <summary>Draws clamped additive and subtractive paletted sprite columns.</summary>
public sealed class VmSwPalClampedSpriteColumns1507Slice(ReadOnlyMemory<VmPaletteEntry> palette,
    VmColorBlendTableSet tables)
{
    private const uint FractionMask = 0x01f07c1f;
    private const uint CarryMask = 0x40100400;
    private const int FractionBits = 16;

    public enum Mode { Add, TranslatedAdd, Subtract, ShadedAdd }

    public void Draw(Mode mode, Blend blend, Column column, Span<byte> destination, ReadOnlySpan<byte> source,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<byte> translation, ReadOnlySpan<uint> sourceBlend,
        ReadOnlySpan<uint> destinationBlend)
    {
        if (column.Count <= 0)
            return;
        var last = column.Offset + (long)(column.Count - 1) * column.Pitch;
        if ((uint)column.Offset >= (uint)destination.Length || (ulong)last >= (ulong)destination.Length)
            throw new ArgumentOutOfRangeException(nameof(column), "The destination column exceeds the framebuffer.");

        var fraction = column.Fraction;
        var offset = column.Offset;
        var colors = palette.Span;
        var translated = mode == Mode.TranslatedAdd;
        for (var row = 0; row < column.Count; row++)
        {
            var texel = source[fraction >> FractionBits];
            var foreground = colormap[translated ? translation[texel] : texel];
            var background = destination[offset];
            destination[offset] = mode == Mode.ShadedAdd
                ? ShadedAdd(colors[column.SolidColor], colors[background], foreground)
                : blend == Blend.Packed
                    ? PackedBlend(sourceBlend[foreground], destinationBlend[background], mode)
                    : RgbBlend(colors[foreground], colors[background], column, mode);
            fraction = unchecked(fraction + column.Step);
            offset += column.Pitch;
        }
    }

    private byte ShadedAdd(VmPaletteEntry foreground, VmPaletteEntry background, byte coverage)
    {
        // Coverage adds to the full destination contribution, including for a zero sample.
        var weight = coverage << 2;
        var red = ShadedChannel(foreground.R, background.R, weight);
        var green = ShadedChannel(foreground.G, background.G, weight);
        var blue = ShadedChannel(foreground.B, background.B, weight);
        return QuantizeRgb(red, green, blue);
    }

    private byte PackedBlend(uint foreground, uint background, Mode mode)
    {
        uint packed;
        if (mode == Mode.Subtract)
        {
            var difference = unchecked((foreground | CarryMask) - background);
            var carries = difference & CarryMask;
            var mask = carries - (carries >> 5);
            packed = (difference & mask) | FractionMask;
        }
        else
        {
            var sum = unchecked(foreground + background);
            var carries = sum & CarryMask;
            packed = ((sum | FractionMask) & 0x3fffffff) | (carries - (carries >> 5));
        }
        return tables.Rgb32k[(int)(packed & (packed >> 15))];
    }

    private byte RgbBlend(VmPaletteEntry foreground, VmPaletteEntry background, Column column, Mode mode)
    {
        var sourceAlpha = column.SourceAlpha;
        var destinationAlpha = column.DestinationAlpha;
        var subtract = mode == Mode.Subtract;
        var red = BlendChannel(foreground.R * sourceAlpha, background.R * destinationAlpha, subtract);
        var green = BlendChannel(foreground.G * sourceAlpha, background.G * destinationAlpha, subtract);
        var blue = BlendChannel(foreground.B * sourceAlpha, background.B * destinationAlpha, subtract);
        return QuantizeRgb(red, green, blue);
    }

    private byte QuantizeRgb(int red, int green, int blue)
        => tables.Rgb256k[(red * 64 + green) * 64 + blue];

    private static int BlendChannel(int foreground, int background, bool subtract)
        => subtract ? Math.Max((foreground - background) >> 18, 0)
            : Math.Min((foreground + background) >> 18, 63);

    private static int ShadedChannel(byte foreground, byte background, int weight)
        => Math.Clamp((background * 256 + foreground * weight) >> 10, 0, 63);
}
