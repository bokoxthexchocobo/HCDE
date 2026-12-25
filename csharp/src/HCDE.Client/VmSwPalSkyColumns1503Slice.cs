namespace HCDE.Client;

/// <summary>Draws paletted sky columns with an optional second layer and edge fades.</summary>
public sealed class VmSwPalSkyColumns1503Slice(ReadOnlyMemory<VmPaletteEntry> palette, VmColorBlendTableSet tables)
{
    private const int FullHeight = 2 << 24;
    private const int FadeLength = 1 << 22;
    private const int FadeShift = 14;

    public readonly record struct Column(int Count, int Offset, int Pitch, int Fraction, int Step,
        bool FadeSky, VmPaletteEntry TopColor, VmPaletteEntry BottomColor);

    private readonly record struct Bands(int TopSolidEnd, int TopFadeEnd, int BottomFadeStart, int BottomFadeEnd)
    {
        public static Bands FromColumn(Column column)
        {
            var fraction = column.Fraction;
            if (column.Step == 0)
            {
                // A stationary sample keeps the same band and opacity for the full column.
                return new(fraction < 0 ? column.Count : 0,
                    fraction < FadeLength ? column.Count : 0,
                    fraction < FullHeight - FadeLength ? column.Count : 0,
                    fraction < FullHeight ? column.Count : 0);
            }

            return new(EndAt(0), EndAt(FadeLength), EndAt(FullHeight - FadeLength), EndAt(FullHeight));

            int EndAt(int boundary)
            {
                // Native band boundaries truncate toward zero before clipping to the destination.
                var row = (long)unchecked(boundary - fraction) / column.Step;
                return (int)Math.Clamp(row, 0, column.Count);
            }
        }
    }

    private ref struct Cursor(Column column, Span<byte> destination, ReadOnlySpan<byte> front, ReadOnlySpan<byte> back)
    {
        private readonly Span<byte> _destination = destination;
        private readonly ReadOnlySpan<byte> _front = front;
        private readonly ReadOnlySpan<byte> _back = back;
        private int _offset = column.Offset;
        public int Fraction { get; private set; } = column.Fraction;
        public int Row { get; private set; }

        public byte Sample()
        {
            // Keeping the shift in 32 bits repeats the texture every 24 fraction bits.
            var fraction = ((uint)Fraction << 8) >> 16;
            var index = (int)(unchecked(fraction * (uint)_front.Length) >> 16);
            var pixel = _front[index];
            if (pixel == 0 && !_back.IsEmpty)
                pixel = _back[Math.Min(index, _back.Length - 1)];
            return pixel;
        }

        public void Write(byte pixel)
        {
            _destination[_offset] = pixel;
            _offset += column.Pitch;
            Fraction = unchecked(Fraction + column.Step);
            Row++;
        }
    }

    public void DrawSingle(Column column, Span<byte> destination, ReadOnlySpan<byte> front)
        => Draw(column, destination, front, default);

    public void DrawDouble(Column column, Span<byte> destination, ReadOnlySpan<byte> front, ReadOnlySpan<byte> back)
    {
        if (column.Count > 0 && back.IsEmpty)
            throw new ArgumentException("A double sky requires a back column.", nameof(back));

        Draw(column, destination, front, back);
    }

    private void Draw(Column column, Span<byte> destination, ReadOnlySpan<byte> front, ReadOnlySpan<byte> back)
    {
        if (column.Count <= 0)
            return;
        ValidateColumn(column, destination.Length, front);

        var cursor = new Cursor(column, destination, front, back);
        if (!column.FadeSky)
        {
            DrawTextured(ref cursor, column.Count);
            return;
        }

        var bands = Bands.FromColumn(column);
        Fill(ref cursor, bands.TopSolidEnd, SolidColor(column.TopColor));
        DrawFade(ref cursor, bands.TopFadeEnd, column.TopColor, bottom: false);
        DrawTextured(ref cursor, bands.BottomFadeStart);
        DrawFade(ref cursor, bands.BottomFadeEnd, column.BottomColor, bottom: true);
        Fill(ref cursor, column.Count, SolidColor(column.BottomColor));
    }

    private static void ValidateColumn(Column column, int framebufferSize, ReadOnlySpan<byte> front)
    {
        if (front.IsEmpty)
            throw new ArgumentException("A sky requires a front column.", nameof(front));

        var lastOffset = column.Offset + (long)(column.Count - 1) * column.Pitch;
        if ((uint)column.Offset >= (uint)framebufferSize || (ulong)lastOffset >= (ulong)framebufferSize)
            throw new ArgumentOutOfRangeException(nameof(column), "The destination column exceeds the framebuffer.");
    }

    private static void Fill(ref Cursor cursor, int end, byte color)
    {
        while (cursor.Row < end)
            cursor.Write(color);
    }

    private static void DrawTextured(ref Cursor cursor, int end)
    {
        while (cursor.Row < end)
            cursor.Write(cursor.Sample());
    }

    private void DrawFade(ref Cursor cursor, int end, VmPaletteEntry solid, bool bottom)
    {
        var colors = palette.Span;
        while (cursor.Row < end)
        {
            var depth = bottom ? unchecked(FullHeight - cursor.Fraction) : cursor.Fraction;
            var alpha = Math.Clamp(depth >> FadeShift, 0, 256);
            var inverse = 256 - alpha;
            var foreground = colors[cursor.Sample()];
            var r = BlendChannel(foreground.R, solid.R, alpha, inverse);
            var g = BlendChannel(foreground.G, solid.G, alpha, inverse);
            var b = BlendChannel(foreground.B, solid.B, alpha, inverse);
            cursor.Write(tables.Rgb256k[(r << 12) | (g << 6) | b]);
        }
    }

    private byte SolidColor(VmPaletteEntry color)
    {
        var r = color.R >> 3;
        var g = color.G >> 3;
        var b = color.B >> 3;
        return tables.Rgb32k[(r << 10) | (g << 5) | b];
    }

    private static int BlendChannel(byte foreground, byte solid, int alpha, int inverse)
        => (foreground * alpha + solid * inverse) >> 10;
}
