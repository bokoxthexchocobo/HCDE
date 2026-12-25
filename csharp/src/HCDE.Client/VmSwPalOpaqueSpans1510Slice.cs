using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace HCDE.Client;

/// <summary>Samples paletted spans and applies view-space dynamic lights.</summary>
public sealed class VmSwPalOpaqueSpans1510Slice(ReadOnlyMemory<VmPaletteEntry> palette, VmColorBlendTableSet tables)
{
    public readonly record struct SpanDraw(int Start, int StopInclusive, uint U, uint V, uint UStep, uint VStep,
        int TextureWidth, int TextureHeight, float ViewX, float ViewXStep);
    public readonly record struct SpanLight(uint Color, float X, float YzSquared, float NormalProjection, float Radius);
    public readonly record struct TiltedLight(uint Color, Vector3 Position, float SignedRadius);

    public void DrawSpan(SpanDraw draw, Span<byte> destination, ReadOnlySpan<byte> texture,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<SpanLight> lights)
    {
        if (draw.StopInclusive < draw.Start)
            return;
        var pixels = destination.Slice(draw.Start, draw.StopInclusive - draw.Start + 1);
        var u = draw.U;
        var v = draw.V;
        var x = draw.ViewX;
        var is64Square = draw.TextureWidth == 64 && draw.TextureHeight == 64;
        var width = (uint)draw.TextureWidth;
        var height = (uint)draw.TextureHeight;
        for (var row = 0; row < pixels.Length; row++)
        {
            // Software flat textures are stored column-major.
            var spot = is64Square ? ((u >> 20) & (63u * 64)) + (v >> 26)
                : ScaleFraction(u, width) * height + ScaleFraction(v, height);
            var material = texture[(int)spot];
            var foreground = colormap[material];
            pixels[row] = lights.IsEmpty ? foreground : AddLightsSpan(lights, x, foreground, material);
            u = unchecked(u + draw.UStep);
            v = unchecked(v + draw.VStep);
            x += draw.ViewXStep;
        }
    }

    public byte AddLightsSpan(ReadOnlySpan<SpanLight> lights, float viewX, byte foreground, byte material)
    {
        var accumulated = new Channels();
        foreach (var light in lights)
        {
            var x = light.X - viewX;
            var squaredDistance = light.YzSquared + x * x;
            var inverse = ReciprocalDistance(squaredDistance);
            var attenuation = DistanceAttenuation(squaredDistance, inverse, light.Radius);
            if (light.NormalProjection != 0)
                attenuation = light.NormalProjection * inverse * attenuation;
            accumulated.Add(light.Color, attenuation);
        }
        return ApplyMaterial(accumulated, foreground, material);
    }

    public byte AddLightsTilted(ReadOnlySpan<TiltedLight> lights, Vector3 screenPosition, Vector3 normal,
        byte foreground, byte material)
    {
        var inverseZ = 1f / screenPosition.Z;
        var view = new Vector3(screenPosition.X * inverseZ, screenPosition.Y * inverseZ, inverseZ);
        var accumulated = new Channels();
        foreach (var light in lights)
        {
            var direction = light.Position - view;
            var squaredDistance = direction.X * direction.X + direction.Y * direction.Y + direction.Z * direction.Z;
            var inverse = ReciprocalDistance(squaredDistance);
            var attenuation = DistanceAttenuation(squaredDistance, inverse, MathF.Abs(light.SignedRadius));
            if (light.SignedRadius >= 0)
            {
                var unit = direction * inverse;
                var diffuse = MathF.Max(normal.X * unit.X + normal.Y * unit.Y + normal.Z * unit.Z, 0f);
                attenuation = diffuse * attenuation;
            }
            accumulated.Add(light.Color, attenuation);
        }
        return ApplyMaterial(accumulated, foreground, material);
    }

    private byte ApplyMaterial(Channels light, byte foreground, byte material)
    {
        if ((light.Red | light.Green | light.Blue) == 0)
            return foreground;
        var colors = palette.Span;
        var baseColor = colors[foreground];
        var albedo = colors[material];
        var r = Math.Min(baseColor.R + ((light.Red * albedo.R) >> 8), 255u) >> 2;
        var g = Math.Min(baseColor.G + ((light.Green * albedo.G) >> 8), 255u) >> 2;
        var b = Math.Min(baseColor.B + ((light.Blue * albedo.B) >> 8), 255u) >> 2;
        return tables.Rgb256k[(int)((r << 12) | (g << 6) | b)];
    }

    private struct Channels
    {
        public uint Red;
        public uint Green;
        public uint Blue;

        public void Add(uint color, float attenuation)
        {
            var value = unchecked((uint)attenuation);
            Red += (((color >> 16) & 255) * value) >> 8;
            Green += (((color >> 8) & 255) * value) >> 8;
            Blue += ((color & 255) * value) >> 8;
        }
    }

    private static uint ScaleFraction(uint fraction, uint extent)
        => unchecked((fraction >> 16) * extent) >> 16;

    private static float ReciprocalDistance(float squaredDistance) => Sse.IsSupported
        ? Sse.ReciprocalSqrtScalar(Vector128.CreateScalar(squaredDistance)).ToScalar()
        : 1f / (squaredDistance * 0.01f);

    private static float DistanceAttenuation(float squaredDistance, float inverse, float radius)
        => 256f - MathF.Min(squaredDistance * inverse * radius, 256f);
}
