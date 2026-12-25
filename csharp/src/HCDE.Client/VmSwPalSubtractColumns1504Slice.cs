using Wall = HCDE.Client.VmSwPalWallColumns1502Slice;

namespace HCDE.Client;

/// <summary>Draws clamped subtractive paletted wall and solid sprite columns.</summary>
public sealed class VmSwPalSubtractColumns1504Slice(ReadOnlyMemory<VmPaletteEntry> palette, VmColorBlendTableSet tables)
{
    private const uint CarryMask = 0x40100400;
    private const uint FractionMask = 0x01f07c1f;
    private readonly Wall _lighting = new(palette, tables);

    public enum Operation { Subtract, ReverseSubtract }

    public readonly record struct FillColumn(int Count, int DestinationOffset, int Pitch, uint SourceColor,
        int SourceAlpha, int DestinationAlpha);

    public void DrawWall(Operation operation, Wall.BlendMethod method, Wall.Column column,
        Span<byte> destination, ReadOnlySpan<byte> source, ReadOnlySpan<byte> colormap,
        ReadOnlySpan<Wall.Light> lights, ReadOnlySpan<uint> sourceBlend, ReadOnlySpan<uint> destinationBlend)
    {
        if (column.Count <= 0)
            return;
        ValidateRange(column.Count, column.DestinationOffset, column.Pitch, destination.Length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)column.FractionBits, 31u);

        var fraction = column.Fraction;
        var offset = column.DestinationOffset;
        var viewZ = column.ViewZ;
        var reverse = operation == Operation.ReverseSubtract;
        var colors = palette.Span;
        for (var row = 0; row < column.Count; row++)
        {
            var material = source[(int)(fraction >> column.FractionBits)];
            if (material != 0)
            {
                var foreground = colormap[material];
                if (!lights.IsEmpty)
                    foreground = _lighting.AddLights(lights, viewZ, foreground, material);
                var background = destination[offset];
                destination[offset] = method == Wall.BlendMethod.Packed
                    ? SubtractWallPacked(sourceBlend[foreground], destinationBlend[background], reverse)
                    : SubtractWallRgb(colors[foreground], colors[background], reverse);
            }

            fraction = unchecked(fraction + column.FractionStep);
            viewZ += column.ViewZStep;
            offset += column.Pitch;
        }
    }

    public void Fill(Operation operation, Wall.BlendMethod method, FillColumn column,
        Span<byte> destination, ReadOnlySpan<uint> destinationBlend)
    {
        if (column.Count <= 0)
            return;
        ValidateRange(column.Count, column.DestinationOffset, column.Pitch, destination.Length);

        var reverse = operation == Operation.ReverseSubtract;
        var offset = column.DestinationOffset;
        if (method == Wall.BlendMethod.Packed)
        {
            for (var row = 0; row < column.Count; row++)
            {
                var background = destinationBlend[destination[offset]];
                var difference = reverse ? unchecked((background | CarryMask) - column.SourceColor)
                    : unchecked(column.SourceColor - background);
                destination[offset] = QuantizePacked(difference);
                offset += column.Pitch;
            }
            return;
        }

        // The native solid sprite path takes green from the low byte and blue from the middle byte.
        var red = (int)((column.SourceColor >> 16) & 255) * column.SourceAlpha;
        var green = (int)(column.SourceColor & 255) * column.SourceAlpha;
        var blue = (int)((column.SourceColor >> 8) & 255) * column.SourceAlpha;
        var colors = palette.Span;
        for (var row = 0; row < column.Count; row++)
        {
            var background = colors[destination[offset]];
            var r = FillChannel(red, background.R, column.DestinationAlpha, reverse);
            var g = FillChannel(green, background.G, column.DestinationAlpha, reverse);
            var b = FillChannel(blue, background.B, column.DestinationAlpha, reverse);
            destination[offset] = tables.Rgb256k[(r << 12) | (g << 6) | b];
            offset += column.Pitch;
        }
    }

    private byte SubtractWallPacked(uint foreground, uint background, bool reverse)
    {
        var difference = reverse ? unchecked((background | CarryMask) - foreground)
            : unchecked((foreground | CarryMask) - background);
        return QuantizePacked(difference);
    }

    private byte QuantizePacked(uint difference)
    {
        var carries = difference & CarryMask;
        var channelMask = carries - (carries >> 5);
        var packed = (difference & channelMask) | FractionMask;
        return tables.Rgb32k[(int)(packed & (packed >> 15))];
    }

    private byte SubtractWallRgb(VmPaletteEntry foreground, VmPaletteEntry background, bool reverse)
    {
        var (left, right) = reverse ? (foreground, background) : (background, foreground);
        var r = Math.Max(left.R - right.R, 0) >> 2;
        var g = Math.Max(left.G - right.G, 0) >> 2;
        var b = Math.Max(left.B - right.B, 0) >> 2;
        return tables.Rgb256k[(r << 12) | (g << 6) | b];
    }

    private static int FillChannel(int source, byte background, int alpha, bool reverse)
    {
        var weighted = background * alpha;
        return Math.Max((reverse ? source - weighted : weighted - source) >> 18, 0);
    }

    private static void ValidateRange(int count, int offset, int pitch, int length)
    {
        var last = offset + (long)(count - 1) * pitch;
        if ((uint)offset >= (uint)length || (ulong)last >= (ulong)length)
            throw new ArgumentOutOfRangeException(nameof(offset), "The destination column exceeds the framebuffer.");
    }
}
