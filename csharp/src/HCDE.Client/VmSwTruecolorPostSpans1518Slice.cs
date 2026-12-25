using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using Lighting = HCDE.Client.VmSwPalOpaqueSpans1510Slice;

namespace HCDE.Client;

/// <summary>Applies truecolor span fills, fog shading, and tilted-plane dynamic lighting.</summary>
public static class VmSwTruecolorPostSpans1518Slice
{
    private const uint FullLight = 256;

    public readonly record struct Channels(uint Red, uint Green, uint Blue);
    public readonly record struct Fog(bool Simple, uint Desaturate, Channels Fade, Channels Tint);

    public static void Fill(Span<uint> framebuffer, int first, int lastInclusive, VmPaletteEntry color, uint light)
    {
        if (lastInclusive < first)
            return;
        var multiplier = LightMultiplier(light);
        var pixels = framebuffer.Slice(first, checked(lastInclusive - first + 1));
        pixels.Fill(Pack(ShadeSimple(new(color.R, color.G, color.B), multiplier)));
    }

    public static void DrawFogBoundary(Span<uint> framebuffer, int first, int lastInclusive, uint light, Fog fog)
    {
        if (lastInclusive < first)
            return;
        var multiplier = LightMultiplier(light);
        var pixels = framebuffer.Slice(first, checked(lastInclusive - first + 1));
        foreach (ref var pixel in pixels)
        {
            var source = Unpack(pixel);
            pixel = Pack(fog.Simple ? ShadeSimple(source, multiplier) : ShadeFog(source, multiplier, fog));
        }
    }

    public static uint AddTiltedLights(uint material, uint color, ReadOnlySpan<Lighting.TiltedLight> lights,
        Vector3 projectedPosition, Vector3 normal)
    {
        var inverseZ = 1f / projectedPosition.Z;
        var view = new Vector3(projectedPosition.X * inverseZ, projectedPosition.Y * inverseZ, inverseZ);
        uint r = 0, g = 0, b = 0;
        foreach (var light in lights)
        {
            var direction = light.Position - view;
            var squared = direction.X * direction.X + direction.Y * direction.Y + direction.Z * direction.Z;
            var inverseDistance = Sse.IsSupported
                ? Sse.ReciprocalSqrtScalar(Vector128.CreateScalar(squared)).ToScalar()
                : 1f / (squared * 0.01f);
            var distance = squared * inverseDistance;
            var attenuation = FullLight - MathF.Min(distance * MathF.Abs(light.SignedRadius), FullLight);
            if (light.SignedRadius >= 0)
            {
                var unit = direction * inverseDistance;
                attenuation *= MathF.Max(normal.X * unit.X + normal.Y * unit.Y + normal.Z * unit.Z, 0f);
            }

            var amount = unchecked((uint)attenuation);
            var rgb = Unpack(light.Color);
            r += (rgb.Red * amount) >> 8;
            g += (rgb.Green * amount) >> 8;
            b += (rgb.Blue * amount) >> 8;
        }

        var foreground = Unpack(color);
        var surface = Unpack(material);
        var result = new Channels(AddLight(foreground.Red, surface.Red, r),
            AddLight(foreground.Green, surface.Green, g), AddLight(foreground.Blue, surface.Blue, b));
        return (color & 0xff000000) | (Pack(result) & 0x00ffffff);
    }

    public static uint LightMultiplier(uint light) => unchecked(FullLight - (light >> 8));

    internal static Channels ShadeSimple(Channels source, uint light)
        => new(source.Red * light / FullLight, source.Green * light / FullLight, source.Blue * light / FullLight);

    internal static Channels ShadeFog(Channels source, uint light, Fog fog)
    {
        var intensity = ((source.Red * 77 + source.Green * 143 + source.Blue * 37) >> 8) * fog.Desaturate;
        var saturation = FullLight - fog.Desaturate;
        var inverseLight = FullLight - light;
        return new(
            FogChannel(source.Red, intensity, saturation, light, inverseLight, fog.Fade.Red, fog.Tint.Red),
            FogChannel(source.Green, intensity, saturation, light, inverseLight, fog.Fade.Green, fog.Tint.Green),
            FogChannel(source.Blue, intensity, saturation, light, inverseLight, fog.Fade.Blue, fog.Tint.Blue));
    }

    private static uint FogChannel(uint source, uint intensity, uint saturation, uint light, uint inverseLight,
        uint fade, uint tint)
    {
        var desaturated = (source * saturation + intensity) / FullLight;
        var faded = (fade * inverseLight + desaturated * light) / FullLight;
        return faded * tint / FullLight;
    }

    private static uint AddLight(uint source, uint material, uint accumulated)
        => Math.Min(source + ((material * Math.Min(accumulated, FullLight)) >> 8), 255u);

    internal static Channels Unpack(uint color) => new((color >> 16) & 255, (color >> 8) & 255, color & 255);

    internal static uint Pack(Channels color) => 0xff000000u | (color.Red << 16) | (color.Green << 8) | color.Blue;
}
