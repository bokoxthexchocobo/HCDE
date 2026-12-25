using System.Numerics;
using Lighting = HCDE.Client.VmSwPalOpaqueSpans1510Slice;

namespace HCDE.Client;

/// <summary>Draws perspective-correct paletted spans with per-column colormap rows.</summary>
public sealed class VmSwPalTiltedSpans1515Slice(Lighting lighting)
{
    private const int BlockSize = 16;
    private const int PaletteSize = 256;
    private const int FractionBits = 16;
    private const double MaxVisibility = 24;

    public readonly record struct Projection(Vector3 InverseDepth, Vector3 UOverDepth, Vector3 VOverDepth,
        float CenterX, float CenterY, int UOffset, int VOffset);

    public readonly record struct SpanDraw(int Start, int End, int Y, int WidthBits, int HeightBits,
        bool PlaneShaded, int PlaneShade, float PlaneLight);

    public readonly record struct LightGeometry(Vector3 Position, Vector3 Step, Vector3 Normal);

    public void Draw(SpanDraw span, Projection projection, Span<byte> destination, ReadOnlySpan<byte> texture,
        ReadOnlySpan<byte> colormap, ReadOnlySpan<byte> planeColormaps,
        ReadOnlySpan<Lighting.TiltedLight> lights, LightGeometry geometry)
    {
        if (span.End < span.Start)
            return;
        var pixels = destination.Slice(span.Start, checked(span.End - span.Start + 1));
        var screenX = span.Start - projection.CenterX;
        var screenY = projection.CenterY - span.Y;
        var inverseDepth = Evaluate(projection.InverseDepth, screenX, screenY);
        var uOverDepth = Evaluate(projection.UOverDepth, screenX, screenY);
        var vOverDepth = Evaluate(projection.VOverDepth, screenX, screenY);

        Span<byte> rows = span.PlaneShaded ? new byte[pixels.Length] : default;
        if (span.PlaneShaded)
        {
            var endDepth = inverseDepth + projection.InverseDepth.X * (pixels.Length - 1);
            CalculateLighting(rows, inverseDepth * span.PlaneLight, endDepth * span.PlaneLight, span.PlaneShade);
        }

        var map = span.PlaneShaded ? planeColormaps : colormap;
        var position = geometry.Position;
        var stepZ = (double)(projection.InverseDepth.X * BlockSize);
        var stepU = (double)(projection.UOverDepth.X * BlockSize);
        var stepV = (double)(projection.VOverDepth.X * BlockSize);
        var startDepth = 1.0 / inverseDepth;
        var startU = uOverDepth * startDepth;
        var startV = vOverDepth * startDepth;
        var index = 0;
        while (index < pixels.Length)
        {
            var count = Math.Min(BlockSize, pixels.Length - index);
            if (count == 1)
            {
                // The native one-pixel tail samples the projected coordinates directly.
                pixels[index] = Sample(texture, map, rows, index, unchecked((uint)(long)startU),
                    unchecked((uint)(long)startV), span, lights, position, geometry.Normal);
                break;
            }

            var full = count == BlockSize;
            inverseDepth += full ? stepZ : projection.InverseDepth.X * (double)count;
            uOverDepth += full ? stepU : projection.UOverDepth.X * (double)count;
            vOverDepth += full ? stepV : projection.VOverDepth.X * (double)count;
            var endDepth = 1.0 / inverseDepth;
            var endU = uOverDepth * endDepth;
            var endV = vOverDepth * endDepth;
            var inverseCount = 1.0 / count;
            var uStep = unchecked((uint)(long)((endU - startU) * inverseCount));
            var vStep = unchecked((uint)(long)((endV - startV) * inverseCount));
            var u = unchecked((uint)((long)startU + projection.UOffset));
            var v = unchecked((uint)((long)startV + projection.VOffset));
            var end = index + count;
            for (; index < end; index++)
            {
                pixels[index] = Sample(texture, map, rows, index, u, v, span, lights, position, geometry.Normal);
                u = unchecked(u + uStep);
                v = unchecked(v + vStep);
                position += geometry.Step;
            }

            startU = endU;
            startV = endV;
        }
    }

    public static void CalculateLighting(Span<byte> rows, double start, double end, int shade)
    {
        if (rows.IsEmpty)
            return;
        var first = PaletteRow(start, shade);
        if (rows.Length == 1 || first == PaletteRow(end, shade))
        {
            rows.Fill(first);
            return;
        }

        var step = (end - start) / (rows.Length - 1);
        for (var i = 0; i < rows.Length; i++, start += step)
            rows[i] = PaletteRow(start, shade);
    }

    private byte Sample(ReadOnlySpan<byte> texture, ReadOnlySpan<byte> map, ReadOnlySpan<byte> rows, int index,
        uint u, uint v, SpanDraw span, ReadOnlySpan<Lighting.TiltedLight> lights, Vector3 position, Vector3 normal)
    {
        var column = HighBits(u, span.WidthBits);
        var row = HighBits(v, span.HeightBits);
        var material = texture[(int)((column << span.HeightBits) | row)];
        var foreground = map[(rows.IsEmpty ? 0 : rows[index] * PaletteSize) + material];
        return lights.IsEmpty ? foreground : lighting.AddLightsTilted(lights, position, normal, foreground, material);
    }

    private static uint HighBits(uint coordinate, int bits) => bits == 0 ? 0 : coordinate >> (32 - bits);

    private static double Evaluate(Vector3 plane, float x, float y) => plane.Z + plane.Y * y + plane.X * x;

    private static byte PaletteRow(double visibility, int shade)
    {
        var fixedVisibility = (int)Math.Round(Math.Min(MaxVisibility, visibility) * (1 << FractionBits));
        return (byte)Math.Clamp(unchecked(shade - fixedVisibility) >> FractionBits, 0, 31);
    }
}
