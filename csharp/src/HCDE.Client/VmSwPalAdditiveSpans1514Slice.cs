using Blend = HCDE.Client.VmSwPalWallColumns1502Slice.BlendMethod;
using Blended = HCDE.Client.VmSwPalBlendedSpans1511Slice;
using Opaque = HCDE.Client.VmSwPalOpaqueSpans1510Slice;

namespace HCDE.Client;

/// <summary>Draws unmasked paletted additive spans and solid fills.</summary>
public sealed class VmSwPalAdditiveSpans1514Slice(ReadOnlyMemory<VmPaletteEntry> palette, VmColorBlendTableSet tables)
{
    private const uint FractionMask = 0x01f07c1f;
    private const uint CarryMask = 0x40100400;
    private readonly Opaque _lighting = new(palette, tables);

    public void Draw(Opaque.SpanDraw span, Span<byte> destination, ReadOnlySpan<byte> texture,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights, Blend method,
        Blended.Weights weights, ReadOnlySpan<uint> sourceBlend, ReadOnlySpan<uint> destinationBlend)
    {
        if (span.StopInclusive < span.Start)
            return;
        var pixels = Destination(span.Start, span.StopInclusive, destination);
        var sample = new Blended.Sampler(span);
        if (method == Blend.Packed)
        {
            DrawPacked(pixels, sample, texture, colormap, lights, sourceBlend, destinationBlend);
            return;
        }
        DrawRgb(pixels, sample, texture, colormap, lights, weights);
    }

    public static void Fill(Span<byte> destination, int first, int lastInclusive, byte color)
    {
        if (lastInclusive >= first)
            Destination(first, lastInclusive, destination).Fill(color);
    }

    private void DrawPacked(Span<byte> pixels, Blended.Sampler sample, ReadOnlySpan<byte> texture,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights,
        ReadOnlySpan<uint> sourceBlend, ReadOnlySpan<uint> destinationBlend)
    {
        for (var x = 0; x < pixels.Length; x++, sample.Advance())
        {
            var foreground = Shade(texture[sample.TextureIndex], colormap, lights, sample.ViewX);
            var sum = unchecked(sourceBlend[foreground] + destinationBlend[pixels[x]]);
            var carries = sum & CarryMask;
            var packed = ((sum | FractionMask) & 0x3fffffff) | (carries - (carries >> 5));
            pixels[x] = tables.Rgb32k[(int)(packed & (packed >> 15))];
        }
    }

    private void DrawRgb(Span<byte> pixels, Blended.Sampler sample, ReadOnlySpan<byte> texture,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights, Blended.Weights weights)
    {
        var colors = palette.Span;
        for (var x = 0; x < pixels.Length; x++, sample.Advance())
        {
            var foreground = colors[Shade(texture[sample.TextureIndex], colormap, lights, sample.ViewX)];
            var background = colors[pixels[x]];
            var r = WeightedChannel(foreground.R, background.R, weights);
            var g = WeightedChannel(foreground.G, background.G, weights);
            var b = WeightedChannel(foreground.B, background.B, weights);
            pixels[x] = tables.Rgb256k[(r * 64 + g) * 64 + b];
        }
    }

    private byte Shade(byte material, ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights, float viewX)
    {
        // Unmasked spans process palette index zero just like every other material.
        var foreground = colormap[material];
        return lights.IsEmpty ? foreground : _lighting.AddLightsSpan(lights, viewX, foreground, material);
    }

    private static int WeightedChannel(byte foreground, byte background, Blended.Weights weights)
    {
        var weighted = foreground * weights.Source + background * weights.Destination;
        // The native span path floors negative sums after quantizing to six-bit units.
        return Math.Max(weighted >> 18, 0);
    }

    private static Span<byte> Destination(int first, int lastInclusive, Span<byte> destination)
    {
        var count = checked(lastInclusive - first + 1);
        return destination.Slice(first, count);
    }
}
