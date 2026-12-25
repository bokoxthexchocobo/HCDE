using Blend = HCDE.Client.VmSwPalWallColumns1502Slice.BlendMethod;
using Opaque = HCDE.Client.VmSwPalOpaqueSpans1510Slice;

namespace HCDE.Client;

/// <summary>Draws masked and translucent spans into a paletted framebuffer.</summary>
public sealed class VmSwPalBlendedSpans1511Slice(ReadOnlyMemory<VmPaletteEntry> palette, VmColorBlendTableSet tables)
{
    private const uint PackedFractionMask = 0x01f07c1f;
    private readonly Opaque _lighting = new(palette, tables);

    public readonly record struct Weights(int Source, int Destination);

    public void DrawMasked(Opaque.SpanDraw span, Span<byte> destination, ReadOnlySpan<byte> texture,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights)
    {
        if (span.StopInclusive < span.Start)
            return;

        var pixels = Destination(span, destination);
        var sample = new Sampler(span);
        for (var index = 0; index < pixels.Length; index++)
        {
            var texel = texture[sample.TextureIndex];
            if (texel != 0)
                pixels[index] = Light(texel, colormap, lights, sample.ViewX);
            sample.Advance();
        }
    }

    public void DrawTranslucent(Opaque.SpanDraw span, Span<byte> destination, ReadOnlySpan<byte> texture,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights, Blend blend, Weights weights,
        ReadOnlySpan<uint> sourceBlend, ReadOnlySpan<uint> destinationBlend)
    {
        if (span.StopInclusive < span.Start)
            return;

        var pixels = Destination(span, destination);
        var sample = new Sampler(span);
        if (blend == Blend.Packed)
        {
            for (var index = 0; index < pixels.Length; index++)
            {
                var texel = texture[sample.TextureIndex];
                var foreground = Light(texel, colormap, lights, sample.ViewX);
                var sum = unchecked(sourceBlend[foreground] + destinationBlend[pixels[index]]);
                var packed = sum | PackedFractionMask;
                pixels[index] = tables.Rgb32k[(int)(packed & (packed >> 15))];
                sample.Advance();
            }
            return;
        }

        var colors = palette.Span;
        for (var index = 0; index < pixels.Length; index++)
        {
            var texel = texture[sample.TextureIndex];
            var foreground = colors[Light(texel, colormap, lights, sample.ViewX)];
            var background = colors[pixels[index]];
            var red = WeightedChannel(foreground.R, background.R, weights);
            var green = WeightedChannel(foreground.G, background.G, weights);
            var blue = WeightedChannel(foreground.B, background.B, weights);
            pixels[index] = tables.Rgb256k[(red * 64 + green) * 64 + blue];
            sample.Advance();
        }
    }

    private byte Light(byte texel, ReadOnlySpan<byte> colormap, ReadOnlySpan<Opaque.SpanLight> lights, float viewX)
    {
        var foreground = colormap[texel];
        return lights.IsEmpty ? foreground : _lighting.AddLightsSpan(lights, viewX, foreground, texel);
    }

    private static int WeightedChannel(byte foreground, byte background, Weights weights)
    {
        var weighted = foreground * weights.Source + background * weights.Destination;
        return Math.Max(weighted >> 18, 0);
    }

    private static Span<byte> Destination(Opaque.SpanDraw span, Span<byte> destination)
        => destination.Slice(span.Start, checked(span.StopInclusive - span.Start + 1));

    internal struct Sampler
    {
        private readonly uint _width;
        private readonly uint _height;
        private readonly uint _uStep;
        private readonly uint _vStep;
        private readonly float _viewXStep;
        private readonly bool _is64Square;
        private uint _u;
        private uint _v;

        public Sampler(Opaque.SpanDraw span)
        {
            _width = (uint)span.TextureWidth;
            _height = (uint)span.TextureHeight;
            _u = span.U;
            _v = span.V;
            _uStep = span.UStep;
            _vStep = span.VStep;
            _viewXStep = span.ViewXStep;
            _is64Square = _width == 64 && _height == 64;
            ViewX = span.ViewX;
        }

        public float ViewX { get; private set; }
        public int TextureIndex => (int)(_is64Square
            ? ((_u >> 20) & (63u * 64)) + (_v >> 26)
            : Scale(_u, _width) * _height + Scale(_v, _height));

        public void Advance()
        {
            _u = unchecked(_u + _uStep);
            _v = unchecked(_v + _vStep);
            ViewX += _viewXStep;
        }

        private static uint Scale(uint fraction, uint extent) => unchecked((fraction >> 16) * extent) >> 16;
    }
}
