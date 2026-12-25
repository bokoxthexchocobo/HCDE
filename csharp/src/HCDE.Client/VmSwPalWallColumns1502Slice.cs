using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace HCDE.Client;

/// <summary>Draws paletted wall columns with integer sampling, dynamic lighting, and additive blending.</summary>
public sealed class VmSwPalWallColumns1502Slice(ReadOnlyMemory<VmPaletteEntry> palette, VmColorBlendTableSet tables)
{
    public enum Mode { Normal, Masked, Add, AddClamp }
    public enum BlendMethod { Packed, PaletteRgb }

    public readonly record struct Light(uint Color, float HorizontalDistanceSquared, float NormalDot,
        float Z, float RadiusFactor);

    public readonly record struct Column(int Count, int DestinationOffset, int Pitch, uint Fraction,
        uint FractionStep, int FractionBits, float ViewZ, float ViewZStep);

    public void Draw(Mode mode, BlendMethod method, Column column, Span<byte> destination,
        ReadOnlySpan<byte> source, ReadOnlySpan<byte> colormap, ReadOnlySpan<Light> lights,
        ReadOnlySpan<uint> sourceBlend, ReadOnlySpan<uint> destinationBlend)
    {
        if (column.Count <= 0)
            return;

        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)column.FractionBits, 31u);
        var lastOffset = column.DestinationOffset + (long)(column.Count - 1) * column.Pitch;
        if ((uint)column.DestinationOffset >= (uint)destination.Length ||
            (ulong)lastOffset >= (ulong)destination.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(column), "The destination column exceeds the framebuffer.");
        }

        var fraction = column.Fraction;
        var offset = column.DestinationOffset;
        var viewZ = column.ViewZ;
        var lightColumn = !lights.IsEmpty && mode != Mode.Add;
        var masked = mode != Mode.Normal;
        var blend = mode is Mode.Add or Mode.AddClamp;
        var clamp = mode == Mode.AddClamp;
        var colors = palette.Span;
        for (var row = 0; row < column.Count; row++)
        {
            var material = source[(int)(fraction >> column.FractionBits)];
            if (!masked || material != 0)
            {
                var lit = colormap[material];
                if (lightColumn)
                    lit = AddLights(lights, viewZ, lit, material);
                if (!blend)
                {
                    destination[offset] = lit;
                }
                else
                {
                    var background = destination[offset];
                    destination[offset] = method == BlendMethod.Packed
                        ? BlendPacked(sourceBlend[lit], destinationBlend[background], clamp)
                        : BlendRgb(colors[lit], colors[background]);
                }
            }
            viewZ += column.ViewZStep;
            fraction = unchecked(fraction + column.FractionStep);
            offset += column.Pitch;
        }
    }

    public byte AddLights(ReadOnlySpan<Light> lights, float viewZ, byte foreground, byte material)
    {
        uint red = 0;
        uint green = 0;
        uint blue = 0;
        foreach (var light in lights)
        {
            var amount = Attenuation(light, viewZ);
            var color = light.Color;
            red += (((color >> 16) & 255) * amount) >> 8;
            green += (((color >> 8) & 255) * amount) >> 8;
            blue += ((color & 255) * amount) >> 8;
        }
        if ((red | green | blue) == 0)
            return foreground;

        var colors = palette.Span;
        var baseColor = colors[foreground];
        var albedo = colors[material];
        return Quantize(
            (int)Math.Min(baseColor.R + ((red * albedo.R) >> 8), 255u),
            (int)Math.Min(baseColor.G + ((green * albedo.G) >> 8), 255u),
            (int)Math.Min(baseColor.B + ((blue * albedo.B) >> 8), 255u));
    }

    private static uint Attenuation(Light light, float viewZ)
    {
        var z = light.Z - viewZ;
        var squaredDistance = light.HorizontalDistanceSquared + z * z;
        var reciprocalDistance = Sse.IsSupported
            ? Sse.ReciprocalSqrtScalar(Vector128.CreateScalar(squaredDistance)).ToScalar()
            : 1f / (squaredDistance * 0.01f);
        var distance = squaredDistance * reciprocalDistance;
        var distanceAttenuation = 256f - MathF.Min(distance * light.RadiusFactor, 256f);
        var attenuation = light.NormalDot == 0
            ? distanceAttenuation : light.NormalDot * reciprocalDistance * distanceAttenuation;
        return unchecked((uint)attenuation);
    }

    private byte BlendPacked(uint foreground, uint background, bool clamp)
    {
        var sum = unchecked(foreground + background);
        const uint fractionMask = 0x01f07c1f;
        if (clamp)
        {
            // Each carry bit saturates the corresponding packed channel.
            var carries = sum & 0x40100400;
            sum = ((sum | fractionMask) & 0x3fffffff) | (carries - (carries >> 5));
        }
        else
        {
            sum |= fractionMask;
        }
        return tables.Rgb32k[(int)(sum & (sum >> 15))];
    }

    private byte BlendRgb(VmPaletteEntry foreground, VmPaletteEntry background)
    {
        var red = Math.Min(foreground.R + background.R, 255);
        var green = Math.Min(foreground.G + background.G, 255);
        var blue = Math.Min(foreground.B + background.B, 255);
        return Quantize(red, green, blue);
    }

    private byte Quantize(int red, int green, int blue)
    {
        var index = ((red >> 2) << 12) | ((green >> 2) << 6) | (blue >> 2);
        return tables.Rgb256k[index];
    }
}
