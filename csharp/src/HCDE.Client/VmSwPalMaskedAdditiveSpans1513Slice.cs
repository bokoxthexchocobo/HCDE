using Blend = HCDE.Client.VmSwPalWallColumns1502Slice.BlendMethod;
using Blended = HCDE.Client.VmSwPalBlendedSpans1511Slice;
using Opaque = HCDE.Client.VmSwPalOpaqueSpans1510Slice;

namespace HCDE.Client;

/// <summary>Draws clamped additive paletted spans with transparent texture gaps.</summary>
public sealed class VmSwPalMaskedAdditiveSpans1513Slice(ReadOnlyMemory<VmPaletteEntry> palette,
    VmColorBlendTableSet tables)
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

        var pixels = destination.Slice(span.Start, checked(span.StopInclusive - span.Start + 1));
        var sample = new Blended.Sampler(span);
        if (method == Blend.Packed)
            DrawPacked(pixels, sample, texture, colormap, lights, sourceBlend, destinationBlend);
        else
            DrawRgb(pixels, sample, texture, colormap, lights, weights);
    }

    private void DrawPacked(Span<byte> pixels, Blended.Sampler sample, ReadOnlySpan<byte> texture,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights,
        ReadOnlySpan<uint> sourceBlend, ReadOnlySpan<uint> destinationBlend)
    {
        for (var x = 0; x < pixels.Length; x++, sample.Advance())
        {
            var texel = texture[sample.TextureIndex];
            if (texel == 0)
                continue;

            var foreground = Shade(texel, colormap, lights, sample.ViewX);
            var sum = unchecked(sourceBlend[foreground] + destinationBlend[pixels[x]]);
            pixels[x] = QuantizePacked(sum);
        }
    }

    private void DrawRgb(Span<byte> pixels, Blended.Sampler sample, ReadOnlySpan<byte> texture,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights, Blended.Weights weights)
    {
        var colors = palette.Span;
        for (var x = 0; x < pixels.Length; x++, sample.Advance())
        {
            var texel = texture[sample.TextureIndex];
            if (texel == 0)
                continue;

            var foreground = colors[Shade(texel, colormap, lights, sample.ViewX)];
            var background = colors[pixels[x]];
            var r = WeightedChannel(foreground.R, background.R, weights);
            var g = WeightedChannel(foreground.G, background.G, weights);
            var b = WeightedChannel(foreground.B, background.B, weights);
            pixels[x] = tables.Rgb256k[(r * 64 + g) * 64 + b];
        }
    }

    private byte Shade(byte texel, ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights, float viewX)
    {
        var foreground = colormap[texel];
        return lights.IsEmpty ? foreground : _lighting.AddLightsSpan(lights, viewX, foreground, texel);
    }

    private byte QuantizePacked(uint sum)
    {
        // Carry bits expand into a mask that saturates each overflowing packed channel.
        var carries = sum & CarryMask;
        var packed = ((sum | FractionMask) & 0x3fffffff) | (carries - (carries >> 5));
        return tables.Rgb32k[(int)(packed & (packed >> 15))];
    }

    private static int WeightedChannel(byte foreground, byte background, Blended.Weights weights)
    {
        var component = foreground * weights.Source + background * weights.Destination;
        return Math.Max(component >> 18, 0);
    }
}
