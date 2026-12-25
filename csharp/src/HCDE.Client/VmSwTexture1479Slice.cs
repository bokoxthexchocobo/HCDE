using System.Numerics;

namespace HCDE.Client;

/// <summary>Loads and publishes software texture pixels and column transparency spans.</summary>
public sealed class VmSwTexture1479Slice
{
    public enum Style { Paletted, Luminance, Bgra }
    [Flags]
    public enum BufferFlags { Upscale = 2, CheckOnly = 8, ProcessData = 16 }

    public readonly record struct TextureBuffer(int Width, int Height, ReadOnlyMemory<uint> Pixels);
    public readonly record struct ColumnSpan(int TopOffset, int Length);
    public sealed record Frame(ReadOnlyMemory<byte> Indexed, ReadOnlyMemory<uint> Bgra,
        IReadOnlyList<IReadOnlyList<ColumnSpan>> Columns);

    public interface Source
    {
        int TexelWidth { get; }
        int TexelHeight { get; }
        double DisplayWidth { get; }
        double DisplayHeight { get; }
        bool ShouldUpscale { get; }
        bool Masked { get; }
        TextureBuffer CreateTextureBuffer(BufferFlags flags);
        ReadOnlyMemory<byte> GetIndexedPixels(Style style);
        ReadOnlyMemory<uint> GetBgraBitmap();
        bool CheckModified(Style style);
        byte MapToPalette(uint pixel);
        ReadOnlyMemory<uint> AddBgraMipmaps(uint[] basePixels, int width, int height);
    }

    private static readonly object LoadGate = new();
    private readonly Source _source;
    private readonly Frame?[] _frames = new Frame?[3];
    private readonly int[] _lastUpdate = [-1, -1, -1];
    private ReadOnlyMemory<byte> _indexed;
    private ReadOnlyMemory<uint> _bgra;

    public VmSwTexture1479Slice(Source source)
    {
        _source = source;
        Flags = BufferFlags.ProcessData;
        if (source.ShouldUpscale)
            Flags |= BufferFlags.Upscale;
        var buffer = source.CreateTextureBuffer(Flags | BufferFlags.CheckOnly);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(buffer.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(buffer.Height);
        Width = buffer.Width;
        Height = buffer.Height;
        PhysicalScale = source.TexelWidth > 0 ? Width / source.TexelWidth : Width;
        ScaleX = source.TexelWidth / source.DisplayWidth;
        ScaleY = source.TexelHeight / source.DisplayHeight;
        WidthBits = BitOperations.Log2((uint)Width);
        WidthMask = (ushort)((1 << WidthBits) - 1);
        HeightBits = Height == 1 ? 0 : BitOperations.Log2((uint)Height - 1) + 1;
    }

    public BufferFlags Flags { get; }
    public int Width { get; }
    public int Height { get; }
    public int PhysicalScale { get; }
    public double ScaleX { get; }
    public double ScaleY { get; }
    public int WidthBits { get; }
    public int HeightBits { get; }
    public ushort WidthMask { get; }

    public Frame UpdatePixels(Style style, int currentUpdate)
    {
        var index = (int)style;
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, (int)Style.Bgra);
        lock (LoadGate)
        {
            var previous = _frames[index];
            if (previous is not null && _lastUpdate[index] == currentUpdate)
                return previous;

            Frame frame;
            if (style == Style.Bgra)
            {
                var pixels = GetBgraPixels();
                var columns = previous?.Columns ?? BuildSpans(pixels.Span, static color => (color & 0xff000000) == 0);
                frame = new(default, pixels, columns);
            }
            else
            {
                var pixels = GetIndexedPixels(style);
                var columns = previous?.Columns ?? BuildSpans(pixels.Span, static color => color == 0);
                frame = new(pixels, default, columns);
            }
            _frames[index] = frame;
            _lastUpdate[index] = currentUpdate;
            return frame;
        }
    }

    private ReadOnlyMemory<byte> GetIndexedPixels(Style style)
    {
        if (!_indexed.IsEmpty && !_source.CheckModified(style))
            return _indexed;
        if (PhysicalScale == 1)
        {
            var basePixels = _source.GetIndexedPixels(style);
            RequireBasePixels(basePixels.Length);
            _indexed = basePixels;
            return _indexed;
        }

        var source = _source.CreateTextureBuffer(Flags).Pixels.Span;
        RequireBasePixels(source.Length);
        var pixels = new byte[checked(Width * Height)];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var color = source[x + y * Width];
                pixels[y + x * Height] = style == Style.Paletted ? _source.MapToPalette(color) : Luminance(color);
            }
        }
        _indexed = pixels;
        return pixels;
    }

    private ReadOnlyMemory<uint> GetBgraPixels()
    {
        if (!_bgra.IsEmpty && !_source.CheckModified(Style.Bgra))
            return _bgra;

        var source = PhysicalScale == 1
            ? _source.GetBgraBitmap()
            : _source.CreateTextureBuffer(Flags).Pixels;
        RequireBasePixels(source.Length);
        var pixels = new uint[checked(Width * Height)];
        for (var x = 0; x < Width; x++)
        {
            for (var y = 0; y < Height; y++)
                pixels[y + x * Height] = source.Span[x + y * Width];
        }
        var mipmaps = _source.AddBgraMipmaps(pixels, Width, Height);
        RequireBasePixels(mipmaps.Length);
        _bgra = mipmaps;
        return _bgra;
    }

    private IReadOnlyList<IReadOnlyList<ColumnSpan>> BuildSpans<T>(ReadOnlySpan<T> pixels, Func<T, bool> transparent)
    {
        var columns = new IReadOnlyList<ColumnSpan>[Width];
        var terminator = new ColumnSpan(0, 0);
        if (!_source.Masked)
        {
            var spans = Array.AsReadOnly(new[] { new ColumnSpan(0, Height), terminator });
            Array.Fill(columns, spans);
        }
        else
        {
            for (var x = 0; x < Width; x++)
            {
                var spans = new List<ColumnSpan>();
                var start = -1;
                for (var y = 0; y < Height; y++)
                {
                    if (transparent(pixels[x * Height + y]))
                    {
                        if (start >= 0)
                            spans.Add(new(start, y - start));
                        start = -1;
                    }
                    else if (start < 0)
                        start = y;
                }
                if (start >= 0)
                    spans.Add(new(start, Height - start));
                spans.Add(terminator);
                columns[x] = spans.AsReadOnly();
            }
        }
        return Array.AsReadOnly(columns);
    }

    private void RequireBasePixels(int count)
    {
        if (count < checked(Width * Height))
            throw new InvalidDataException("Texture pixel data is shorter than its physical dimensions.");
    }

    private static byte Luminance(uint color)
    {
        var r = (color >> 16) & 255;
        var g = (color >> 8) & 255;
        var b = color & 255;
        return (byte)((r * 77 + g * 143 + b * 37) >> 8);
    }
}
