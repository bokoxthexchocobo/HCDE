using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using HCDE.Scripting;

namespace HCDE.Client;

/// <summary>Special-colormap construction and ReadPalette from palette.cpp.</summary>
public sealed class VmSpecialColormap1397Slice
{
    public sealed class SpecialMap
    {
        public Vector3 Start { get; internal set; }
        public Vector3 End { get; internal set; }
        public byte[] Colormap { get; } = new byte[256];
        public uint[] GrayscaleToColor { get; } = new uint[256];
    }

    private readonly uint[]? palette;
    private readonly List<SpecialMap> maps = new();
    public IReadOnlyList<SpecialMap> Maps => maps;
    public byte[,] DesaturateColormap { get; } = new byte[31, 256];

    public VmSpecialColormap1397Slice(uint[]? baseColors = null)
    {
        if (baseColors is not null && baseColors.Length < 256)
            throw new ArgumentException("256 colors required.", nameof(baseColors));
        palette = baseColors;
    }

    public void Update(int index, Vector3 start, Vector3 end)
    {
        if ((uint)index >= maps.Count) throw new ArgumentOutOfRangeException(nameof(index));
        ValidateColors(start, end);
        SpecialMap map = maps[index];
        map.Start = start;
        map.End = end;
        Vector3 delta = end - start;
        Vector3 scaled = start * 255;
        if (palette is not null)
        {
            for (int c = 0; c < 256; c++)
            {
                uint color = palette[c];
                double intensity = (((color >> 16) & 255) * 77 + ((color >> 8) & 255) * 143 + (color & 255) * 37) / 256.0;
                uint rgb = Pack(scaled.X + intensity * delta.X, scaled.Y + intensity * delta.Y, scaled.Z + intensity * delta.Z);
                map.Colormap[c] = (byte)VmPaletteBestColor.BestColor(palette,
                    (int)((rgb >> 16) & 255), (int)((rgb >> 8) & 255), (int)(rgb & 255), 1, 255);
            }
        }
        for (int i = 0; i < 256; i++)
            map.GrayscaleToColor[i] = Pack(scaled.X + i * delta.X, scaled.Y + i * delta.Y, scaled.Z + i * delta.Z);
    }

    public int Add(Vector3 start, Vector3 end)
    {
        ValidateColors(start, end);
        start = Vector3.Clamp(start, Vector3.Zero, new Vector3(2));
        end = Vector3.Clamp(end, Vector3.Zero, new Vector3(2));
        const float epsilon = 1.1920928955078125e-7f; // Native FLT_EPSILON, not float.Epsilon.
        for (int i = 1; i < maps.Count; i++)
        {
            Vector3 a = Vector3.Abs(maps[i].Start - start);
            Vector3 b = Vector3.Abs(maps[i].End - end);
            if (a.X < epsilon && a.Y < epsilon && a.Z < epsilon && b.X < epsilon && b.Y < epsilon && b.Z < epsilon)
                return i;
        }
        maps.Add(new SpecialMap());
        Update(maps.Count - 1, start, end);
        return maps.Count - 1;
    }

    public void Initialize()
    {
        if (palette is null) throw new InvalidOperationException("A base palette is required for desaturation tables.");
        Add(Vector3.One, Vector3.Zero);
        Add(Vector3.Zero, new Vector3(1.5f, .75f, 0));
        Add(Vector3.Zero, new Vector3(1.5f, 0, 0));
        Add(Vector3.Zero, new Vector3(1.25f, 1.5f, 1));
        Add(Vector3.Zero, new Vector3(0, 0, 1.5f));
        Add(Vector3.One, Vector3.Zero);
        for (int m = 0; m < 31; m++)
        for (int c = 0; c < 256; c++)
        {
            uint color = palette[c];
            int r = (int)((color >> 16) & 255), g = (int)((color >> 8) & 255), b = (int)(color & 255);
            int intensity = (r * 77 + g * 143 + b * 37) >> 8;
            DesaturateColormap[m, c] = (byte)VmPaletteBestColor.BestColor(palette,
                (r * (31 - m) + intensity * m) / 31, (g * (31 - m) + intensity * m) / 31,
                (b * (31 - m) + intensity * m) / 31, 1, 255);
        }
    }

    public static int ReadPalette(int lumpNumber, ReadOnlySpan<byte> data, Span<byte> buffer, string name = "palette")
    {
        if (lumpNumber < 0) return 0;
        if (buffer.Length < 768) throw new ArgumentException("768 palette bytes required.", nameof(buffer));
        // Host spans may alias; preserve the input before zero-filling the output.
        if (data.Overlaps(buffer[..768])) data = data.ToArray();
        buffer[..768].Clear();
        if (data.Length >= 8 && data[0] == 137 && data[1..8].SequenceEqual("PNG\r\n\x1a\n"u8))
            return ReadPngPalette(data, buffer);
        if (data.StartsWith("JASC-PAL"u8))
        {
            var scanner = new VmFScanner();
            scanner.OpenString(name, Encoding.Latin1.GetString(data));
            scanner.MustGetString();
            scanner.MustGetNumber(); // The native reader ignores the version.
            scanner.MustGetNumber();
            if (scanner.Number < 0) scanner.ScriptError("Negative palette color count.");
            int colors = Math.Min(256, scanner.Number);
            for (int i = 0; i < colors * 3; i++)
            {
                scanner.MustGetNumber();
                if ((uint)scanner.Number > 255) scanner.ScriptError($"Color {scanner.Number} value out of range.");
                buffer[i] = (byte)scanner.Number;
            }
            return colors;
        }
        data[..Math.Min(768, data.Length)].CopyTo(buffer);
        return 256;
    }

    private static int ReadPngPalette(ReadOnlySpan<byte> data, Span<byte> buffer)
    {
        int offset = 8, paletteOffset = -1, paletteLength = 0;
        bool sawIdat = false, first = true;
        while (data.Length - offset >= 12)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(data[offset..]);
            if (length > (uint)(data.Length - offset - 12)) throw new InvalidDataException("Truncated PNG chunk.");
            var type = data.Slice(offset + 4, 4);
            if (first && (!type.SequenceEqual("IHDR"u8) || length != 13))
                throw new InvalidDataException("PNG must start with IHDR.");
            first = false;
            if (type.SequenceEqual("PLTE"u8) && !sawIdat && paletteOffset < 0)
            {
                paletteOffset = offset + 8;
                paletteLength = (int)Math.Min(length, 768u);
            }
            if (type.SequenceEqual("IDAT"u8)) sawIdat = true;
            if (type.SequenceEqual("IEND"u8))
            {
                if (length != 0 || !sawIdat) throw new InvalidDataException("PNG lacks valid IDAT/IEND.");
                if (paletteOffset < 0) throw new InvalidDataException("PNG contains no palette.");
                data.Slice(paletteOffset, paletteLength).CopyTo(buffer);
                return paletteLength / 3;
            }
            offset += (int)length + 12;
        }
        throw new InvalidDataException("Incomplete PNG.");
    }

    private static uint Pack(double r, double g, double b) =>
        ((uint)unchecked((byte)Math.Min(255, (int)r)) << 16) |
        ((uint)unchecked((byte)Math.Min(255, (int)g)) << 8) | unchecked((byte)Math.Min(255, (int)b));

    private static void ValidateColors(Vector3 start, Vector3 end)
    {
        if (!float.IsFinite(start.X) || !float.IsFinite(start.Y) || !float.IsFinite(start.Z) ||
            !float.IsFinite(end.X) || !float.IsFinite(end.Y) || !float.IsFinite(end.Z))
            throw new ArgumentOutOfRangeException(nameof(start), "Color endpoints must be finite.");
    }
}
