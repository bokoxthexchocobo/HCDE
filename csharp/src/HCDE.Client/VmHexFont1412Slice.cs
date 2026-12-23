namespace HCDE.Client;

/// <summary>HEX glyph rasterization, font construction and lookup from common/fonts/hexfont.cpp.</summary>
public static class VmHexFont1412Slice
{
    public sealed class Data(ReadOnlyMemory<byte> glyphs, ReadOnlyMemory<uint> map, int first, int last,
        ReadOnlyMemory<uint> consolePalette, ReadOnlyMemory<uint> smallPalette)
    {
        public ReadOnlyMemory<byte> Glyphs { get; } = glyphs;
        public ReadOnlyMemory<uint> Map { get; } = map;
        public int First { get; } = first;
        public int Last { get; } = last;
        public ReadOnlyMemory<uint> ConsolePalette { get; } = consolePalette;
        public ReadOnlyMemory<uint> SmallPalette { get; } = smallPalette;
        internal void RequireLoaded()
        {
            if (First < 0 || Last < First || Last >= 65536 || Map.Length != 65536 ||
                ConsolePalette.Length < 18 || SmallPalette.Length < 18)
                throw new InvalidOperationException("Loaded HEX glyph range, map and palettes are required.");
        }
    }

    public sealed record BitmapCopy(ReadOnlyMemory<byte> Pixels, int Width, int Height, int XPitch, int YPitch,
        int X, int Y, int Rotation, ReadOnlyMemory<uint> Palette);

    public class ConsoleGlyph
    {
        protected readonly ReadOnlyMemory<byte> Source;
        public int SourceWidth { get; }
        public int Width { get; }
        public int Height { get; }
        public int LeftOffset => 0;
        public int TopOffset => 0;
        public ConsoleGlyph(ReadOnlyMemory<byte> source, int sourceWidth, int width, int height)
        {
            if (sourceWidth < 0 || width < 0 || height < 0) throw new ArgumentOutOfRangeException(nameof(width));
            Source = source; SourceWidth = sourceWidth; Width = width; Height = height;
        }
        protected void ValidateRaster(int rows, int extraWidth)
        {
            if (Source.Length < checked(SourceWidth * rows) || SourceWidth > 0 && Width < checked(SourceWidth * 8 + extraWidth))
                throw new ArgumentException("Glyph source or destination dimensions are too small.");
        }
        public virtual byte[] CreatePalettedPixels(int conversion = 0, int frame = 0)
        {
            ValidateRaster(Height, Height > 1 ? 1 : 0);
            var pixels = new byte[checked(Width * Height)];
            var source = Source.Span;
            var sourceIndex = 0;
            for (var y = 0; y < Height; y++)
                for (var x = 0; x < SourceWidth; x++)
                {
                    var value = source[sourceIndex++];
                    var start = 8 * x * Height + y;
                    for (var bit = 0; bit < 8; bit++)
                        if ((value & (128 >> bit)) != 0)
                        {
                            pixels[start + bit * Height] = unchecked((byte)(y + 2));
                            if (y != Height - 1) pixels[start + bit * Height + Height + 1] = 1;
                        }
                }
            return pixels;
        }
        public virtual int CopyPixels(Data data, Action<BitmapCopy> copy, int conversion = 0, int frame = 0)
        {
            ArgumentNullException.ThrowIfNull(copy);
            if (conversion == 1) conversion = 0;
            var pixels = CreatePalettedPixels(conversion);
            copy(new(pixels, Width, Height, Height, 1, 0, 0, 0, data.ConsolePalette));
            return 0;
        }
    }

    public sealed class SmallGlyph(ReadOnlyMemory<byte> source, int sourceWidth, int width, int height)
        : ConsoleGlyph(source, sourceWidth, width, height)
    {
        public override byte[] CreatePalettedPixels(int conversion = 0, int frame = 0)
        {
            var rows = Math.Max(0, Height - 2);
            ValidateRaster(rows, 2);
            var pixels = new byte[checked(Width * Height)];
            void DrawLayer(int ix, int iy, byte color)
            {
                var source = Source.Span;
                var sourceIndex = 0;
                for (var y = 0; y < Height - 2; y++)
                    for (var x = 0; x < SourceWidth; x++)
                    {
                        var value = source[sourceIndex++];
                        var start = (ix + 8 * x) * Height + iy + y;
                        for (var bit = 0; bit < 8; bit++)
                            if ((value & (128 >> bit)) != 0) pixels[start + bit * Height] = color;
                    }
            }
            for (var x = 0; x < 3; x++)
                for (var y = 0; y < 3; y++)
                    if (x != 1 || y != 1) DrawLayer(x, y, 1);
            DrawLayer(1, 1, 14);
            return pixels;
        }
        public override int CopyPixels(Data data, Action<BitmapCopy> copy, int conversion = 0, int frame = 0)
        {
            ArgumentNullException.ThrowIfNull(copy);
            if (conversion == 1) conversion = 0;
            var pixels = CreatePalettedPixels(conversion);
            copy(new(pixels, Width, Height, Height, 1, 0, 0, 0, data.SmallPalette));
            return 0;
        }
    }

    public sealed record Texture(ConsoleGlyph Image);
    public sealed record Character(Texture? OriginalPicture, int XMove);
    public class ConsoleFont
    {
        protected readonly Data SourceData;
        public string Name { get; }
        public int Lump { get; }
        public int FirstChar => SourceData.First;
        public int LastChar => SourceData.Last;
        public int FontHeight { get; }
        public int SpaceWidth => 9;
        public int GlobalKerning { get; }
        public Character[] Characters { get; }
        public int[] Translations { get; protected set; } = [];
        public ConsoleFont(Data data, string name, int lump, Func<ConsoleGlyph, Texture> makeTexture, Action<Texture> addTexture)
            : this(data, name, lump, false, makeTexture, addTexture) { }
        protected ConsoleFont(Data data, string name, int lump, bool small, Func<ConsoleGlyph, Texture> makeTexture, Action<Texture> addTexture)
        {
            ArgumentNullException.ThrowIfNull(data);
            ArgumentNullException.ThrowIfNull(name);
            ArgumentNullException.ThrowIfNull(makeTexture);
            ArgumentNullException.ThrowIfNull(addTexture);
            if (lump < 0) throw new ArgumentOutOfRangeException(nameof(lump));
            data.RequireLoaded();
            SourceData = data; Name = name; Lump = lump; FontHeight = small ? 18 : 16; GlobalKerning = small ? -1 : 0;
            Characters = new Character[LastChar - FirstChar + 1];
            for (var codepoint = FirstChar; codepoint <= LastChar; codepoint++)
            {
                var offset = checked((int)data.Map.Span[codepoint]);
                if (offset > 0)
                {
                    var size = data.Glyphs.Span[offset] / 16;
                    var source = data.Glyphs[(offset + 1)..];
                    ConsoleGlyph image = small ? new SmallGlyph(source, size, 2 + size * 8, 18) : new ConsoleGlyph(source, size, size * 9, 16);
                    var texture = makeTexture(image) ?? throw new InvalidOperationException("Texture factory returned no texture.");
                    Characters[codepoint - FirstChar] = new(texture, size * 9);
                    addTexture(texture);
                }
                else Characters[codepoint - FirstChar] = new(null, 9);
            }
        }
        protected void MakeTranslations(ReadOnlyMemory<uint> palette, int colorCount, bool small)
        {
            if (colorCount < 0) throw new ArgumentOutOfRangeException(nameof(colorCount));
            var min = (int)(palette.Span[1] >> 16 & 255);
            var max = (int)(palette.Span[17] >> 16 & 255);
            Translations = new int[colorCount];
            for (var i = 0; i < colorCount; i++)
                Translations[i] = i == VmVFontLuminosity1061Slice.UntranslatedTableIndex ? 0 :
                    VmVFontParseInit1062Slice.PatchLuminosityTranslationIndex((1 << 30) | (min << 8) | max,
                        (i * 2 + (small ? 0 : 1)) & 0x3fff);
        }
        public virtual void LoadTranslations(int colorCount) => MakeTranslations(SourceData.ConsolePalette, colorCount, false);
    }
    public sealed class SmallFont(Data data, string name, int lump, Func<ConsoleGlyph, Texture> makeTexture, Action<Texture> addTexture)
        : ConsoleFont(data, name, lump, true, makeTexture, addTexture)
    {
        public override void LoadTranslations(int colorCount) => MakeTranslations(SourceData.SmallPalette, colorCount, true);
    }

    public static ConsoleFont CreateHexLumpFont(Data data, string name, int lump, Func<ConsoleGlyph, Texture> makeTexture, Action<Texture> addTexture)
    {
        data.RequireLoaded();
        return new(data, name, lump, makeTexture, addTexture);
    }
    public static SmallFont CreateHexLumpFont2(Data data, string name, int lump, Func<ConsoleGlyph, Texture> makeTexture, Action<Texture> addTexture)
    {
        data.RequireLoaded();
        return new(data, name, lump, makeTexture, addTexture);
    }
    public static ReadOnlyMemory<byte>? GetHexChar(Data data, int codepoint)
    {
        data.RequireLoaded();
        if ((uint)codepoint >= 65536) throw new ArgumentOutOfRangeException(nameof(codepoint));
        var offset = checked((int)data.Map.Span[codepoint]);
        if (offset == 0) return null;
        return data.Glyphs[offset..];
    }
}
