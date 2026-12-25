using Lighting = HCDE.Client.VmSwPalOpaqueSpans1510Slice;
using Projection = HCDE.Client.VmSwPalTiltedSpans1515Slice.Projection;
using LightGeometry = HCDE.Client.VmSwPalTiltedSpans1515Slice.LightGeometry;
using Shade = HCDE.Client.VmSwTruecolorPostSpans1518Slice;

namespace HCDE.Client;

/// <summary>Draws truecolor tilted spans with perspective sampling and interpolated light.</summary>
public static class VmSwTruecolorTiltedSpans1519Slice
{
    private const int BlockSize = 16;
    private const double MaxVisibility = 24;
    private const int FractionUnit = 65536;

    public readonly record struct SpanDraw(int First, int LastInclusive, int Y, int WidthBits, int HeightBits,
        int Light, bool PlaneShaded, int PlaneShade, float PlaneLight, Shade.Fog ShadeConstants);

    public static void Draw(SpanDraw span, Projection projection, Span<uint> destination, ReadOnlySpan<uint> texture,
        ReadOnlySpan<Lighting.TiltedLight> lights, LightGeometry geometry)
    {
        if (span.LastInclusive < span.First)
            return;
        var pixels = destination.Slice(span.First, checked(span.LastInclusive - span.First + 1));
        var width = 1u << span.WidthBits;
        var height = 1u << span.HeightBits;
        var x = span.First - projection.CenterX;
        var y = projection.CenterY - span.Y;
        double iz = projection.InverseDepth.Z + projection.InverseDepth.Y * y + projection.InverseDepth.X * x;
        double uz = projection.UOverDepth.Z + projection.UOverDepth.Y * y + projection.UOverDepth.X * x;
        double vz = projection.VOverDepth.Z + projection.VOverDepth.Y * y + projection.VOverDepth.X * x;
        var light = span.Light;
        var lightStep = 0;
        if (span.PlaneShaded)
        {
            light = PlaneLight(iz * span.PlaneLight, span.PlaneShade);
            var end = (iz + projection.InverseDepth.X * pixels.Length) * span.PlaneLight;
            lightStep = (PlaneLight(end, span.PlaneShade) - light) / pixels.Length;
        }

        var position = geometry.Position;
        var index = 0;
        var depth = 1.0 / iz;
        var startU = uz * depth;
        var startV = vz * depth;
        while (index + BlockSize <= pixels.Length)
        {
            iz += projection.InverseDepth.X * BlockSize;
            uz += projection.UOverDepth.X * BlockSize;
            vz += projection.VOverDepth.X * BlockSize;
            depth = 1.0 / iz;
            var endU = uz * depth;
            var endV = vz * depth;
            var du = ToFraction((endU - startU) / BlockSize, 0);
            var dv = ToFraction((endV - startV) / BlockSize, 0);
            var u = ToFraction(startU, projection.UOffset);
            var v = ToFraction(startV, projection.VOffset);
            var end = index + BlockSize;
            for (; index < end; index++)
            {
                var material = TextureSample(texture, width, height, u, v);
                var lit = ShadePixel(material, light, span.ShadeConstants);
                pixels[index] = lights.IsEmpty ? lit : Shade.AddTiltedLights(material, lit, lights, position, geometry.Normal);
                u = unchecked(u + du);
                v = unchecked(v + dv);
                light += lightStep;
                position += geometry.Step;
            }
            startU = endU;
            startV = endV;
        }

        // The truecolor tail projects each remaining pixel instead of interpolating across it.
        for (; index < pixels.Length; index++)
        {
            depth = 1.0 / iz;
            var u = ToFraction(uz * depth, projection.UOffset);
            var v = ToFraction(vz * depth, projection.VOffset);
            var material = TextureSample(texture, width, height, u, v);
            var lit = ShadePixel(material, light, span.ShadeConstants);
            pixels[index] = lights.IsEmpty ? lit : Shade.AddTiltedLights(material, lit, lights, position, geometry.Normal);
            iz += projection.InverseDepth.X;
            uz += projection.UOverDepth.X;
            vz += projection.VOverDepth.X;
            light += lightStep;
            position += geometry.Step;
        }
    }

    private static uint ShadePixel(uint material, int light, Shade.Fog constants)
    {
        var multiplier = Shade.LightMultiplier(unchecked((uint)light));
        var color = Shade.Unpack(material);
        if (constants.Simple)
            return Shade.Pack(Shade.ShadeSimple(color, multiplier));
        var lit = Shade.ShadeFog(color, multiplier, constants);
        return (material & 0xff000000) | (Shade.Pack(lit) & 0x00ffffff);
    }

    private static int PlaneLight(double visibility, int shade)
    {
        var normalized = (shade / (double)FractionUnit - Math.Min(MaxVisibility, visibility)) / 32;
        return (int)Math.Round(Math.Clamp(normalized, 0, 31.0 / 32) * FractionUnit);
    }

    private static uint ToFraction(double value, int offset) => unchecked((uint)((long)value + offset));

    private static uint TextureSample(ReadOnlySpan<uint> texture, uint width, uint height, uint u, uint v)
    {
        var x = unchecked((u >> 16) * width) >> 16;
        var y = unchecked((v >> 16) * height) >> 16;
        return texture[(int)(x * height + y)];
    }
}
