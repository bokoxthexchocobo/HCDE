using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace HCDE.Client;

/// <summary>Palette blending and averageColor from palette.cpp, chunk 1396.</summary>
public static class VmPaletteBlend1396Slice
{
    public static void Blend(ReadOnlySpan<uint> source, Span<uint> destination,
        int r, int g, int b, int alpha)
    {
        if ((uint)r > 255 || (uint)g > 255 || (uint)b > 255)
            throw new ArgumentOutOfRangeException(nameof(r), "RGB components must be bytes.");
        if ((uint)alpha > 256) throw new ArgumentOutOfRangeException(nameof(alpha));
        if (destination.Length < source.Length) throw new ArgumentException("Destination is too short.", nameof(destination));
        if (source.Overlaps(destination, out int offset) && offset != 0)
            throw new ArgumentException("Partial overlap is unsupported; use exact in-place blending.", nameof(destination));
        if (alpha == 0)
        {
            source.CopyTo(destination);
            return;
        }
        if (alpha == 256)
        {
            destination[..source.Length].Fill((uint)((r << 16) | (g << 8) | b));
            return;
        }

        int vectorCount = Sse2.IsSupported ? source.Length & ~3 : 0;
        if (vectorCount > 0) BlendSse2(source[..vectorCount], destination[..vectorCount], r, g, b, alpha);
        int inverse = 256 - alpha;
        r *= alpha;
        g *= alpha;
        b *= alpha;
        for (int i = vectorCount; i < source.Length; i++)
        {
            uint color = source[i];
            uint red = (uint)((r + ((color >> 16) & 255) * inverse) >> 8);
            uint green = (uint)((g + ((color >> 8) & 255) * inverse) >> 8);
            uint blue = (uint)((b + (color & 255) * inverse) >> 8);
            // Native scalar stores RGB fields only; destination alpha survives.
            destination[i] = (destination[i] & 0xff000000) | (red << 16) | (green << 8) | blue;
        }
    }

    private static void BlendSse2(ReadOnlySpan<uint> source, Span<uint> destination,
        int r, int g, int b, int alpha)
    {
        var premultiplied = Vector128.Create((ushort)(b * alpha), (ushort)(g * alpha),
            (ushort)(r * alpha), (ushort)0, (ushort)(b * alpha), (ushort)(g * alpha), (ushort)(r * alpha), (ushort)0);
        ushort inverseAlpha = (ushort)(256 - alpha);
        var inverse = Vector128.Create(inverseAlpha, inverseAlpha, inverseAlpha, (ushort)0,
            inverseAlpha, inverseAlpha, inverseAlpha, (ushort)0);
        for (int i = 0; i < source.Length; i += 4)
        {
            var input = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), (nuint)i).AsByte();
            var low = Sse2.UnpackLow(input, Vector128<byte>.Zero).AsUInt16();
            var high = Sse2.UnpackHigh(input, Vector128<byte>.Zero).AsUInt16();
            low = Sse2.ShiftRightLogical(Sse2.AddSaturate(premultiplied, Sse2.MultiplyLow(low, inverse)), 8);
            high = Sse2.ShiftRightLogical(Sse2.AddSaturate(premultiplied, Sse2.MultiplyLow(high, inverse)), 8);
            // Both native aligned/unaligned paths clear alpha for complete SIMD groups.
            Sse2.PackUnsignedSaturate(low.AsInt16(), high.AsInt16()).AsUInt32()
                .StoreUnsafe(ref MemoryMarshal.GetReference(destination), (nuint)i);
        }
    }

    public static uint AverageColor(ReadOnlySpan<uint> pixels, int maxout = 0)
    {
        if ((uint)maxout > 255) throw new ArgumentOutOfRangeException(nameof(maxout));
        if (pixels.IsEmpty) return 0x00ffffff;
        // Wide accumulators avoid native uint overflow on large textures.
        ulong r = 0, g = 0, b = 0;
        foreach (uint color in pixels)
        {
            r += (color >> 16) & 255;
            g += (color >> 8) & 255;
            b += color & 255;
        }
        r /= (uint)pixels.Length;
        g /= (uint)pixels.Length;
        b /= (uint)pixels.Length;
        ulong max = Math.Max(r, Math.Max(g, b));
        if (max != 0 && maxout != 0)
        {
            r = r * (uint)maxout / max;
            g = g * (uint)maxout / max;
            b = b * (uint)maxout / max;
        }
        return 0xff000000 | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
    }
}
