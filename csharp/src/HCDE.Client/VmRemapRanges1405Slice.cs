using RemapTable = HCDE.Client.VmTranslationTables1402Slice.RemapTable;

namespace HCDE.Client;

/// <summary>Palette remap range operations from common/engine/palettecontainer.cpp.</summary>
public sealed class VmRemapRanges1405Slice
{
    public readonly record struct Rgb(int R, int G, int B);
    public readonly record struct Channels(double R, double G, double B);
    private readonly uint[] palette;
    private readonly byte[] remap;
    private readonly Func<int, int, int, int> match;
    private readonly Action<string> diagnostic;

    public VmRemapRanges1405Slice(ReadOnlySpan<uint> palette, ReadOnlySpan<byte> remap,
        Func<int, int, int, int> match, Action<string> diagnostic)
    {
        if (palette.Length != 256 || remap.Length != 256) throw new ArgumentException("256 palette and remap entries required.");
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(diagnostic);
        this.palette = palette.ToArray();
        this.remap = remap.ToArray();
        this.match = match;
        this.diagnostic = diagnostic;
    }

    public bool IndexOutOfRange(params int[] indices)
    {
        var invalid = false;
        foreach (var index in indices)
            if ((uint)index >= 256)
            {
                diagnostic($"Palette index {index} is out of range [0..255]\n");
                invalid = true;
            }
        return invalid;
    }

    public bool AddIndexRange(RemapTable table, int start, int end, int first, int last)
    {
        if (IndexOutOfRange(start, end, first, last)) return false;
        if (start > end) { (start, end) = (end, start); (first, last) = (last, first); }
        if (start == end)
        {
            SetIndex(table, remap[start], remap[first]);
            return true;
        }
        double color = first;
        var step = (last - color) / (end - start);
        for (var i = start; i <= end; i++, color += step)
            SetIndex(table, remap[i], remap[(int)Math.Round(color, MidpointRounding.AwayFromZero)]);
        return true;
    }

    public bool AddColorRange(RemapTable table, int start, int end, Rgb first, Rgb last)
    {
        if (IndexOutOfRange(start, end)) return false;
        if (start > end) { (start, end) = (end, start); (first, last) = (last, first); }
        double r = first.R, g = first.G, b = first.B;
        if (start == end) WriteColor(table, remap[start], (int)r, (int)g, (int)b);
        else
        {
            var rs = ((double)last.R - r) / (end - start);
            var gs = ((double)last.G - g) / (end - start);
            var bs = ((double)last.B - b) / (end - start);
            for (var i = start; i <= end; i++)
            {
                WriteColor(table, remap[i], (int)r, (int)g, (int)b);
                r += rs;
                g += gs;
                b += bs;
            }
        }
        return true;
    }

    public bool AddDesaturation(RemapTable table, int start, int end, Channels first, Channels last)
    {
        if (IndexOutOfRange(start, end)) return false;
        first = Clamp(first);
        last = Clamp(last);
        if (start > end) { (start, end) = (end, start); (first, last) = (last, first); }
        var dr = last.R - first.R;
        var dg = last.G - first.G;
        var db = last.B - first.B;
        for (var i = start; i <= end; i++)
        {
            var color = palette[i];
            var intensity = (((color >> 16) & 255) * 77 + ((color >> 8) & 255) * 143 + (color & 255) * 37) / 256.0;
            WriteColor(table, remap[i], Math.Min(255, (int)(first.R * 255 + intensity * dr)),
                Math.Min(255, (int)(first.G * 255 + intensity * dg)), Math.Min(255, (int)(first.B * 255 + intensity * db)), matchFirst: true);
        }
        return true;
    }

    public bool AddColourisation(RemapTable table, int start, int end, Rgb color)
    {
        if (IndexOutOfRange(start, end)) return false;
        // Native colorization and tint ranges deliberately exclude the final index.
        for (var i = start; i < end; i++)
        {
            var source = palette[i];
            var grey = Math.Min(1.0, (((source >> 16) & 255) * 0.299 + ((source >> 8) & 255) * 0.587 + (source & 255) * 0.114) / 255.0f);
            WriteColor(table, remap[i], (int)(color.R * grey), (int)(color.G * grey), (int)(color.B * grey));
        }
        return true;
    }

    public bool AddTint(RemapTable table, int start, int end, Rgb color, int amount)
    {
        if (IndexOutOfRange(start, end)) return false;
        var a = amount * 0.01f;
        var inverse = 1.0f - a;
        for (var i = start; i < end; i++)
        {
            var source = palette[i];
            float r = (source >> 16) & 255, g = (source >> 8) & 255, b = source & 255;
            WriteColor(table, remap[i], (int)(r * inverse + color.R * a), (int)(g * inverse + color.G * a), (int)(b * inverse + color.B * a));
        }
        return true;
    }

    public bool AddColors(RemapTable table, int start, int count, ReadOnlySpan<byte> colors, int transparentColor = 0)
    {
        var end = unchecked(start + count);
        if (IndexOutOfRange(start, unchecked(end - 1))) return false;
        if (count > 0 && colors.Length < (long)count * 3) throw new ArgumentException("RGB input is truncated.", nameof(colors));
        for (var i = start; i < end; i++)
        {
            var offset = (i - start) * 3;
            WriteColor(table, remap[i], colors[offset], colors[offset + 1], colors[offset + 2], transparentColor);
        }
        return true;
    }

    private static Channels Clamp(Channels value)
    {
        if (!double.IsFinite(value.R) || !double.IsFinite(value.G) || !double.IsFinite(value.B))
            throw new ArgumentOutOfRangeException(nameof(value), "Desaturation factors must be finite.");
        return new(Math.Clamp(value.R, 0, 2), Math.Clamp(value.G, 0, 2), Math.Clamp(value.B, 0, 2));
    }

    private void SetIndex(RemapTable table, int index, byte target)
    {
        table.Remap[index] = target;
        table.Palette[index] = (palette[target] & 0xffffff) | (index == 0 ? 0u : 0xff000000u);
    }

    private void WriteColor(RemapTable table, int index, int r, int g, int b, int transparentColor = 0, bool matchFirst = false)
    {
        // PalEntry converts channels to bytes rather than saturating them.
        byte red = unchecked((byte)r), green = unchecked((byte)g), blue = unchecked((byte)b);
        var color = ((uint)red << 16) | ((uint)green << 8) | blue | (index == transparentColor ? 0u : 0xff000000u);
        if (!matchFirst) table.Palette[index] = color;
        var picked = match(red, green, blue);
        if ((uint)picked >= 256) throw new InvalidOperationException("Invalid matched palette index.");
        table.Remap[index] = (byte)picked;
        if (matchFirst) table.Palette[index] = color;
    }
}
