using Draw = HCDE.Client.VmSwPalWallColumns1502Slice;

namespace HCDE.Client;

/// <summary>Draws translated, additive, and shaded paletted sprite columns.</summary>
public sealed class VmSwPalTranslatedColumns1506Slice(ReadOnlyMemory<VmPaletteEntry> palette, VmColorBlendTableSet tables)
{
    private const int FractionBits = 16;
    private const uint PackedFractionMask = 0x01f07c1f;

    public enum Mode { Translated, Additive, TranslatedAdditive, Shaded }
    public readonly record struct Column(int Count, int Offset, int Pitch, int Fraction, int Step,
        int SourceAlpha = 65536, int DestinationAlpha = 65536, byte SolidColor = 0);

    public void DrawColumn(Mode mode, Draw.BlendMethod method, Column column, Span<byte> destination,
        ReadOnlySpan<byte> source, ReadOnlySpan<byte> colormap, ReadOnlySpan<byte> translation,
        ReadOnlySpan<uint> sourceBlend, ReadOnlySpan<uint> destinationBlend)
    {
        if (column.Count <= 0)
            return;
        var last = column.Offset + (long)(column.Count - 1) * column.Pitch;
        if ((uint)column.Offset >= (uint)destination.Length || (ulong)last >= (ulong)destination.Length)
            throw new ArgumentOutOfRangeException(nameof(column), "The destination column exceeds the framebuffer.");

        var translated = mode is Mode.Translated or Mode.TranslatedAdditive;
        var fraction = column.Fraction;
        var offset = column.Offset;
        var colors = palette.Span;
        for (var row = 0; row < column.Count; row++)
        {
            var material = source[fraction >> FractionBits];
            var foreground = colormap[translated ? translation[material] : material];
            if (mode == Mode.Translated)
            {
                destination[offset] = foreground;
            }
            else if (mode == Mode.Shaded)
            {
                if (foreground != 0)
                    destination[offset] = Shade(method, foreground, destination[offset], column.SolidColor, colors);
            }
            else
            {
                var background = destination[offset];
                destination[offset] = method == Draw.BlendMethod.Packed
                    ? PackedAdd(sourceBlend[foreground], destinationBlend[background])
                    : RgbAdd(colors[foreground], colors[background], column.SourceAlpha, column.DestinationAlpha);
            }

            fraction = unchecked(fraction + column.Step);
            offset += column.Pitch;
        }
    }

    private byte Shade(Draw.BlendMethod method, int opacity, byte background, byte solidColor,
        ReadOnlySpan<VmPaletteEntry> colors)
    {
        if (method == Draw.BlendMethod.Packed)
        {
            var foreground = tables.Col2Rgb8[opacity, solidColor];
            var back = tables.Col2Rgb8[64 - opacity, background];
            return PackedAdd(foreground, back);
        }

        var weight = opacity * 4;
        var inverse = 256 - weight;
        var foregroundColor = colors[solidColor];
        var backgroundColor = colors[background];
        return Quantize(
            ShadeChannel(foregroundColor.R, backgroundColor.R, weight, inverse),
            ShadeChannel(foregroundColor.G, backgroundColor.G, weight, inverse),
            ShadeChannel(foregroundColor.B, backgroundColor.B, weight, inverse));
    }

    private byte PackedAdd(uint foreground, uint background)
    {
        var sum = unchecked(foreground + background) | PackedFractionMask;
        return tables.Rgb32k[(int)(sum & (sum >> 15))];
    }

    private byte RgbAdd(VmPaletteEntry foreground, VmPaletteEntry background, int sourceAlpha, int destinationAlpha)
        => Quantize(
            AddChannel(foreground.R, background.R, sourceAlpha, destinationAlpha),
            AddChannel(foreground.G, background.G, sourceAlpha, destinationAlpha),
            AddChannel(foreground.B, background.B, sourceAlpha, destinationAlpha));

    private byte Quantize(int red, int green, int blue)
        => tables.Rgb256k[(red << 12) | (green << 6) | blue];

    private static int AddChannel(byte foreground, byte background, int sourceAlpha, int destinationAlpha)
        => Math.Min((foreground * sourceAlpha + background * destinationAlpha) >> 18, 63);

    private static int ShadeChannel(byte foreground, byte background, int weight, int inverse)
        => Math.Clamp((background * inverse + foreground * weight) >> 10, 0, 63);
}
