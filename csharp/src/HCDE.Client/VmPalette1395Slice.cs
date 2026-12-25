namespace HCDE.Client;

/// <summary>Precision matching, RGB-to-HSV, and transparent remapping from palette.cpp.</summary>
public static class VmPalette1395Slice
{
    public static int PrecisionBestColor(ReadOnlySpan<uint> palette, int r, int g, int b,
        bool reverseLookup, float exponent, int first, int end)
    {
        if ((uint)r > 255 || (uint)g > 255 || (uint)b > 255)
            throw new ArgumentOutOfRangeException(nameof(r), "RGB components must be bytes.");
        if (first < 0 || end < first || end > palette.Length)
            throw new ArgumentOutOfRangeException(nameof(end));
        // A call-local table preserves the native math without shared mutable cache races.
        Span<double> powers = stackalloc double[256];
        FillPrecisionPowers(powers, exponent);
        return PrecisionBestColor(palette, r, g, b, reverseLookup, powers, first, end);
    }

    internal static void FillPrecisionPowers(Span<double> powers, float exponent)
    {
        for (int i = 0; i < powers.Length; i++) powers[i] = Math.Pow((double)i / 255, exponent);
    }

    internal static int PrecisionBestColor(ReadOnlySpan<uint> palette, int r, int g, int b,
        bool reverseLookup, ReadOnlySpan<double> powers, int first, int end)
    {
        double bestDistance = double.MaxValue;
        int bestColor = 0;
        for (int color = first; color < end; color++)
        {
            uint entry = palette[color];
            double distance = powers[Math.Abs(r - (int)((entry >> 16) & 255))]
                + powers[Math.Abs(g - (int)((entry >> 8) & 255))]
                + powers[Math.Abs(b - (int)(entry & 255))];
            if (color == first || (reverseLookup ? distance <= bestDistance : distance < bestDistance))
            {
                if (distance == 0 && !reverseLookup) return color;
                bestDistance = distance;
                bestColor = color;
            }
        }
        return bestColor;
    }

    public static (float H, float S, float V) RgbToHsv(float r, float g, float b)
    {
        if (r == g && g == b) return (0, 0, r);
        float partial = r < g ? r : g;
        float min = partial < b ? partial : b;
        partial = r > g ? r : g;
        float max = partial > b ? partial : b;
        float delta = max - min;
        float saturation = delta / max;
        float hue;
        if (r == max) hue = (g - b) / delta;
        else if (g == max) hue = 2 + (b - r) / delta;
        else hue = 4 + (r - g) / delta;
        hue *= 60;
        if (hue < 0) hue += 360;
        return (hue, saturation, max);
    }

    public static void MakeGoodRemap(Span<uint> baseColors, Span<byte> remap,
        ReadOnlySpan<byte> lastColormap = default)
    {
        if (baseColors.Length < 256) throw new ArgumentException("256 colors required.", nameof(baseColors));
        if (remap.Length < 256) throw new ArgumentException("256 remap entries required.", nameof(remap));
        if (!lastColormap.IsEmpty && lastColormap.Length < 256)
            throw new ArgumentException("256 colormap entries required.", nameof(lastColormap));
        for (int i = 0; i < 256; i++) remap[i] = (byte)i;
        uint color0 = baseColors[0];
        for (int i = 1; i < 256; i++)
        {
            if (baseColors[i] == color0 && (lastColormap.IsEmpty || lastColormap[i] == lastColormap[0]))
            {
                remap[0] = (byte)i;
                return;
            }
        }

        var sorted = new uint[256];
        for (int i = 0; i < 256; i++) sorted[i] = (baseColors[i] & 0xffffff) | ((uint)i << 24);
        // Native sorts by RGB only. Preserve original index order for equal RGB values
        // so duplicate runs have a deterministic order across managed runtimes.
        Array.Sort(sorted, (left, right) =>
        {
            int rgb = (left & 0xffffff).CompareTo(right & 0xffffff);
            return rgb != 0 ? rgb : (left >> 24).CompareTo(right >> 24);
        });
        for (int i = 255; i > 0; i--)
        {
            if ((sorted[i] & 0xffffff) != (sorted[i - 1] & 0xffffff)) continue;
            int new0 = (int)(sorted[i] >> 24);
            int duplicate = (int)(sorted[i - 1] >> 24);
            if (!lastColormap.IsEmpty && lastColormap[new0] != lastColormap[duplicate]) continue;
            if (new0 > duplicate) (new0, duplicate) = (duplicate, new0);
            remap[0] = (byte)new0;
            remap[new0] = (byte)duplicate;
            baseColors[new0] = color0;
            return;
        }
        // No duplicate leaves remap[0] at zero; InitPalette owns the nearest-color fallback.
    }
}
