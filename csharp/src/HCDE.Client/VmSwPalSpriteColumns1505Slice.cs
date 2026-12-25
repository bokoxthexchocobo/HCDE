using Draw = HCDE.Client.VmSwPalWallColumns1502Slice;
using Solid = HCDE.Client.VmSwPalSubtractColumns1504Slice.FillColumn;

namespace HCDE.Client;

/// <summary>Draws normal, solid, and additive paletted sprite columns.</summary>
public sealed class VmSwPalSpriteColumns1505Slice(ReadOnlyMemory<VmPaletteEntry> palette, VmColorBlendTableSet tables)
{
    private const uint FractionMask = 0x01f07c1f;
    private const uint CarryMask = 0x40100400;
    private const int FractionBits = 16;

    public readonly record struct Column(int Count, int Offset, int Pitch, int Fraction, int Step,
        int Light, uint DynamicLight);

    public void DrawColumn(Column column, Span<byte> destination, ReadOnlySpan<byte> source,
        ReadOnlySpan<byte> colormap)
    {
        if (column.Count <= 0)
            return;
        ValidateDestination(column.Count, column.Offset, column.Pitch, destination.Length);

        var offset = column.Offset;
        var fraction = column.Fraction;
        var light = unchecked((uint)(256 - (column.Light >> (FractionBits - 8))));
        var color = column.DynamicLight;
        var r = LightChannel(color >> 16, light);
        var g = LightChannel(color >> 8, light);
        var b = LightChannel(color, light);

        for (var row = 0; row < column.Count; row++)
        {
            var material = source[fraction >> FractionBits];
            var lit = colormap[material];
            destination[offset] = color == 0 ? lit : AddLights(lit, material, r, g, b);
            fraction = unchecked(fraction + column.Step);
            offset += column.Pitch;
        }
    }

    public static void FillColumn(int count, int offset, int pitch, byte color, Span<byte> destination)
    {
        if (count <= 0)
            return;
        ValidateDestination(count, offset, pitch, destination.Length);

        for (var row = 0; row < count; row++, offset += pitch)
            destination[offset] = color;
    }

    public void FillAddColumn(Solid column, Draw.BlendMethod method, bool clampPacked,
        Span<byte> destination, ReadOnlySpan<uint> destinationBlend)
    {
        if (column.Count <= 0)
            return;
        ValidateDestination(column.Count, column.DestinationOffset, column.Pitch, destination.Length);
        var offset = column.DestinationOffset;
        if (method == Draw.BlendMethod.Packed)
        {
            for (var row = 0; row < column.Count; row++, offset += column.Pitch)
            {
                var packed = unchecked(column.SourceColor + destinationBlend[destination[offset]]);
                if (clampPacked)
                {
                    var carries = packed & CarryMask;
                    packed = ((packed | FractionMask) & 0x3fffffff) | (carries - (carries >> 5));
                }
                else
                {
                    packed |= FractionMask;
                }
                destination[offset] = tables.Rgb32k[(int)(packed & (packed >> 15))];
            }
            return;
        }

        var source = column.SourceColor;
        var red = (int)((source >> 16) & 255) * column.SourceAlpha;
        var green = (int)(source & 255) * column.SourceAlpha;
        var blue = (int)((source >> 8) & 255) * column.SourceAlpha;
        var colors = palette.Span;
        for (var row = 0; row < column.Count; row++, offset += column.Pitch)
        {
            var background = colors[destination[offset]];
            var r = FillChannel(red, background.R, column.DestinationAlpha);
            var g = FillChannel(green, background.G, column.DestinationAlpha);
            var b = FillChannel(blue, background.B, column.DestinationAlpha);
            destination[offset] = tables.Rgb256k[(r * 64 + g) * 64 + b];
        }
    }

    private byte AddLights(byte foreground, byte material, uint red, uint green, uint blue)
    {
        if ((red | green | blue) == 0)
            return foreground;

        var colors = palette.Span;
        var lit = colors[foreground];
        var albedo = colors[material];
        var r = Math.Min(lit.R + ((red * albedo.R) >> 8), 255u) >> 2;
        var g = Math.Min(lit.G + ((green * albedo.G) >> 8), 255u) >> 2;
        var b = Math.Min(lit.B + ((blue * albedo.B) >> 8), 255u) >> 2;
        return tables.Rgb256k[(int)((r << 12) | (g << 6) | b)];
    }

    private static uint LightChannel(uint component, uint light) =>
        unchecked(Math.Min(light + (component & 255), 256u) - light);

    private static int FillChannel(int source, byte background, int alpha) =>
        Math.Clamp((source + background * alpha) >> 18, 0, 255);

    private static void ValidateDestination(int count, int offset, int pitch, int size)
    {
        var last = offset + (long)(count - 1) * pitch;
        if ((uint)offset >= (uint)size || (ulong)last >= (ulong)size)
            throw new ArgumentOutOfRangeException(nameof(offset), "The destination column exceeds the framebuffer.");
    }
}
