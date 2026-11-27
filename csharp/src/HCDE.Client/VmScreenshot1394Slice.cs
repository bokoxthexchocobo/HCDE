using System.Buffers.Binary;
using System.Globalization;

namespace HCDE.Client;

/// <summary>PCX writing and free screenshot-name search from m_misc.cpp.</summary>
public static class VmScreenshot1394Slice
{
    public enum PixelFormat { Paletted, Rgb, Bgra }

    public static void WritePcx(Stream output, ReadOnlySpan<byte> pixels,
        ReadOnlySpan<byte> rgbPalette, PixelFormat format, int width, int height, int pitch)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite) throw new ArgumentException("Stream must be writable.", nameof(output));
        if (!Enum.IsDefined(format)) throw new ArgumentOutOfRangeException(nameof(format));
        if (width is < 1 or > 65534) throw new ArgumentOutOfRangeException(nameof(width));
        if (height is < 1 or > 65536) throw new ArgumentOutOfRangeException(nameof(height));
        int channels = format == PixelFormat.Paletted ? 1 : format == PixelFormat.Rgb ? 3 : 4;
        int inputRowSize = checked(width * channels);
        if (pitch < inputRowSize) throw new ArgumentOutOfRangeException(nameof(pitch));
        long required = (long)(height - 1) * pitch + inputRowSize;
        if (pixels.Length < required) throw new ArgumentException("Pixel buffer is too short.", nameof(pixels));
        if (format == PixelFormat.Paletted && rgbPalette.Length < 768)
            throw new ArgumentException("Palette must contain 256 RGB triples.", nameof(rgbPalette));

        int planes = format == PixelFormat.Paletted ? 1 : 3;
        int scanline = width + (width & 1);
        Span<byte> header = stackalloc byte[128];
        header.Clear();
        header[0] = 10;
        header[1] = 5;
        header[2] = 1;
        header[3] = 8;
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], (ushort)(width - 1));
        BinaryPrimitives.WriteUInt16LittleEndian(header[10..], (ushort)(height - 1));
        BinaryPrimitives.WriteUInt16LittleEndian(header[12..], 75);
        BinaryPrimitives.WriteUInt16LittleEndian(header[14..], 75);
        header[65] = (byte)planes;
        BinaryPrimitives.WriteUInt16LittleEndian(header[66..], (ushort)scanline);
        BinaryPrimitives.WriteUInt16LittleEndian(header[68..], 1);
        output.Write(header);

        var row = new byte[scanline * planes];
        for (int y = 0; y < height; y++)
        {
            var source = pixels.Slice(y * pitch, inputRowSize);
            if (format == PixelFormat.Paletted)
            {
                source.CopyTo(row);
            }
            else
            {
                // Each color plane has its own even-byte stride, including odd widths.
                for (int x = 0; x < width; x++)
                {
                    int offset = x * channels;
                    row[x] = source[offset + (format == PixelFormat.Bgra ? 2 : 0)];
                    row[scanline + x] = source[offset + 1];
                    row[scanline * 2 + x] = source[offset + (format == PixelFormat.Bgra ? 0 : 2)];
                }
            }

            // Preserve native paletted row padding separately from the encoded pixels.
            int count = planes == 1 ? width : row.Length;
            int position = 0;
            while (position < count)
            {
                byte color = row[position++];
                int run = 1;
                while (position < count && row[position] == color)
                {
                    run++;
                    position++;
                }
                bool encoded = run > 1 || color >= 0xc0;
                while (run > 63)
                {
                    output.WriteByte(0xff);
                    output.WriteByte(color);
                    run -= 63;
                }
                if (encoded) output.WriteByte((byte)(0xc0 + run));
                output.WriteByte(color);
            }
            if (planes == 1 && (width & 1) != 0) output.WriteByte(0);
        }

        if (format == PixelFormat.Paletted)
        {
            output.WriteByte(12);
            output.Write(rgbPalette[..768]);
        }
    }

    public static bool FindFreeName(string prefix, string gameName, string extension,
        Func<DateTime?> localTime, Func<string, bool> exists, out string fullName)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(gameName);
        ArgumentNullException.ThrowIfNull(extension);
        ArgumentNullException.ThrowIfNull(localTime);
        ArgumentNullException.ThrowIfNull(exists);
        fullName = prefix;
        for (int index = 0; index <= 9999; index++)
        {
            DateTime? now = localTime();
            string suffix;
            if (now is null)
            {
                suffix = index.ToString("D4", CultureInfo.InvariantCulture);
            }
            else
            {
                suffix = now.Value.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                if (index != 0) suffix += "_" + index.ToString("D2", CultureInfo.InvariantCulture);
            }
            string candidate = prefix + "Screenshot_" + gameName + "_" + suffix + "." + extension;
            if (!exists(candidate))
            {
                fullName = candidate;
                return true;
            }
        }
        return false;
    }
}
