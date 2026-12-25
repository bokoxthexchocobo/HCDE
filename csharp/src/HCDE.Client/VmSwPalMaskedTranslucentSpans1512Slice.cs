using Blend = HCDE.Client.VmSwPalWallColumns1502Slice.BlendMethod;
using Blended = HCDE.Client.VmSwPalBlendedSpans1511Slice;
using Opaque = HCDE.Client.VmSwPalOpaqueSpans1510Slice;

namespace HCDE.Client;

/// <summary>Blends nontransparent paletted span texels with the framebuffer.</summary>
public sealed class VmSwPalMaskedTranslucentSpans1512Slice(ReadOnlyMemory<VmPaletteEntry> palette,
    VmColorBlendTableSet tables)
{
    private const uint PackedFractionMask = 0x01f07c1f;
    private readonly Opaque _lighting = new(palette, tables);

    public void Draw(Opaque.SpanDraw span, Span<byte> destination, ReadOnlySpan<byte> texture,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights, Blend blend,
        Blended.Weights weights, ReadOnlySpan<uint> sourceBlend, ReadOnlySpan<uint> destinationBlend)
    {
        if (span.StopInclusive < span.Start)
            return;

        var pixels = destination.Slice(span.Start, checked(span.StopInclusive - span.Start + 1));
        var sample = new Blended.Sampler(span);
        if (blend == Blend.Packed)
        {
            DrawPacked(pixels, ref sample, texture, colormap, lights, sourceBlend, destinationBlend);
            return;
        }

        DrawRgb(pixels, ref sample, texture, colormap, lights, weights);
    }

    private void DrawPacked(Span<byte> pixels, ref Blended.Sampler sample, ReadOnlySpan<byte> texture,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights,
        ReadOnlySpan<uint> sourceBlend, ReadOnlySpan<uint> destinationBlend)
    {
        for (var index = 0; index < pixels.Length; index++)
        {
            var texel = texture[sample.TextureIndex];
            if (texel != 0)
            {
                var foreground = Light(texel, colormap, lights, sample.ViewX);
                var background = pixels[index];
                var sum = unchecked(sourceBlend[foreground] + destinationBlend[background]);
                var packed = sum | PackedFractionMask;
                pixels[index] = tables.Rgb32k[(int)(packed & (packed >> 15))];
            }

            sample.Advance();
        }
    }

    private void DrawRgb(Span<byte> pixels, ref Blended.Sampler sample, ReadOnlySpan<byte> texture,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights, Blended.Weights weights)
    {
        var colors = palette.Span;
        for (var index = 0; index < pixels.Length; index++)
        {
            var texel = texture[sample.TextureIndex];
            if (texel != 0)
            {
                var foreground = colors[Light(texel, colormap, lights, sample.ViewX)];
                var background = colors[pixels[index]];
                var red = BlendChannel(foreground.R, background.R, weights);
                var green = BlendChannel(foreground.G, background.G, weights);
                var blue = BlendChannel(foreground.B, background.B, weights);
                pixels[index] = tables.Rgb256k[(red * 64 + green) * 64 + blue];
            }

            sample.Advance();
        }
    }

    private byte Light(byte texel, ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights, float viewX)
    {
        var foreground = colormap[texel];
        return lights.IsEmpty ? foreground : _lighting.AddLightsSpan(lights, viewX, foreground, texel);
    }

    private static int BlendChannel(byte foreground, byte background, Blended.Weights weights)
    {
        var weighted = foreground * weights.Source + background * weights.Destination;
        return Math.Max(weighted >> 18, 0);
    }
}
