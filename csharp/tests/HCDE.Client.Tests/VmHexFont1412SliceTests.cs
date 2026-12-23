using System.Buffers.Binary;
using System.Text.Json;
using static HCDE.Client.VmHexFont1412Slice;

namespace HCDE.Client.Tests;

public class VmHexFont1412SliceTests
{
    private sealed record ImageSnapshot(int[] Metadata, string Pixels, int[] Copy, string Rgba);
    private sealed record CharacterSnapshot(int Move, ImageSnapshot? Image);
    private sealed record FontSnapshot(string Name, int[] Metadata, int Registrations, int[] Translations, CharacterSnapshot[] Chars);
    private static string Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes).ToLowerInvariant();
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "hex-font1412-native.json")));

    private static Data Read(JsonElement root, JsonElement input)
    {
        var map = new uint[65536];
        foreach (var entry in input.GetProperty("map").EnumerateArray()) map[entry[0].GetInt32()] = entry[1].GetUInt32();
        return new(input.GetProperty("glyphs").EnumerateArray().Select(v => v.GetByte()).ToArray(), map,
            input.GetProperty("first").GetInt32(), input.GetProperty("last").GetInt32(),
            root.GetProperty("consolePalette").EnumerateArray().Select(v => v.GetUInt32()).ToArray(),
            root.GetProperty("smallPalette").EnumerateArray().Select(v => v.GetUInt32()).ToArray());
    }

    private static ImageSnapshot RenderImage(ConsoleGlyph image, Data data)
    {
        BitmapCopy? captured = null;
        var result = image.CopyPixels(data, copy => captured = copy, 1, 7);
        Assert.Equal(0, result); Assert.NotNull(captured);
        var copy = captured;
        var rgba = new byte[copy.Width * copy.Height * 4];
        for (var y = 0; y < copy.Height; y++)
            for (var x = 0; x < copy.Width; x++)
                BinaryPrimitives.WriteUInt32LittleEndian(rgba.AsSpan((y * copy.Width + x) * 4, 4),
                    copy.Palette.Span[copy.Pixels.Span[x * copy.XPitch + y * copy.YPitch]]);
        return new([image.SourceWidth, image.Width, image.Height, image.LeftOffset, image.TopOffset],
            Hex(image.CreatePalettedPixels(1, 7)), [copy.X, copy.Y, copy.Width, copy.Height, copy.XPitch, copy.YPitch, copy.Rotation], Hex(rgba));
    }

    private static FontSnapshot RenderFont(ConsoleFont font, Data data, List<Texture> registered)
    {
        font.LoadTranslations(16);
        var expectedOrder = font.Characters.Where(c => c.OriginalPicture is not null).Select(c => c.OriginalPicture).ToArray();
        Assert.Equal(expectedOrder.Length, registered.Count);
        for (var i = 0; i < registered.Count; i++) Assert.Same(expectedOrder[i], registered[i]);
        return new(font.Name, [font.FirstChar, font.LastChar, font.FontHeight, font.SpaceWidth, font.GlobalKerning], registered.Count,
            font.Translations, font.Characters.Select(c => new CharacterSnapshot(c.XMove,
                c.OriginalPicture is null ? null : RenderImage(c.OriginalPicture.Image, data))).ToArray());
    }

    [Fact]
    public void GlyphsFontsCopiesTranslationsAndLookupMatchThreeNativeCases()
    {
        using var fixture = Fixture(); var index = 0;
        foreach (var input in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var data = Read(fixture.RootElement, input);
            var registered = new List<Texture>();
            var console = CreateHexLumpFont(data, "fixture", 9, image => new(image), registered.Add);
            var consoleResult = RenderFont(console, data, registered);
            registered.Clear();
            var small = CreateHexLumpFont2(data, "fixture", 9, image => new(image), registered.Add);
            var smallResult = RenderFont(small, data, registered);
            var lookup = Enumerable.Range(data.First, data.Last - data.First + 1).Select(cp =>
            {
                var glyph = GetHexChar(data, cp);
                return glyph is null ? null : Hex(glyph.Value.Span[..(glyph.Value.Span[0] + 1)]);
            }).ToArray();
            var actual = JsonSerializer.Serialize(new { console = consoleResult, small = smallResult, lookup },
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            var expected = JsonSerializer.Serialize(fixture.RootElement.GetProperty("expected")[index]);
            Assert.True(expected == actual, $"Native HEX font case {index}: expected {expected}; actual {actual}");
            index++;
        }
        Assert.Equal(3, index);
    }

    [Fact]
    public void ConsoleShadowIsOverwrittenByLaterForegroundAndLastRowDoesNotOverflow()
    {
        var source = new byte[16]; source[0] = 128; source[1] = 64; source[15] = 1;
        var image = new ConsoleGlyph(source, 1, 9, 16);
        var pixels = image.CreatePalettedPixels();
        Assert.Equal(2, pixels[0]);
        Assert.Equal(3, pixels[1 * 16 + 1]);
        Assert.Equal(1, pixels[2 * 16 + 2]);
        Assert.Equal(17, pixels[7 * 16 + 15]);
        Assert.All(pixels.AsSpan(8 * 16, 16).ToArray(), v => Assert.Equal(0, v));
    }

    [Fact]
    public void SmallGlyphDrawsEightBorderLayersBeforeBrightCenter()
    {
        var source = new byte[16]; source[0] = 128;
        var pixels = new SmallGlyph(source, 1, 10, 18).CreatePalettedPixels();
        for (var x = 0; x < 3; x++)
            for (var y = 0; y < 3; y++) Assert.Equal(x == 1 && y == 1 ? 14 : 1, pixels[x * 18 + y]);
        Assert.Equal(9, pixels.Count(v => v != 0));
    }

    [Fact]
    public void TextureConstructionPreservesGapsSizesOrderAndSharedGlyphStorage()
    {
        using var fixture = Fixture(); var input = fixture.RootElement.GetProperty("cases")[0];
        var original = Read(fixture.RootElement, input);
        var bytes = original.Glyphs.ToArray();
        var data = new Data(bytes, original.Map, original.First, original.Last, original.ConsolePalette, original.SmallPalette);
        var calls = new List<string>(); var registrations = new List<Texture>();
        Texture Make(ConsoleGlyph glyph) { calls.Add($"make:{glyph.SourceWidth}"); return new(glyph); }
        void Register(Texture texture) { calls.Add($"add:{texture.Image.SourceWidth}"); registrations.Add(texture); }
        var font = CreateHexLumpFont(data, "console", 7, Make, Register);
        Assert.Equal(new[] { "make:1", "add:1", "make:2", "add:2", "make:1", "add:1" }, calls);
        Assert.Equal(new[] { 9, 9, 18, 9, 9 }, font.Characters.Select(c => c.XMove));
        Assert.Null(font.Characters[1].OriginalPicture); Assert.Null(font.Characters[3].OriginalPicture);
        Assert.Equal(7, font.Lump);
        var glyph = GetHexChar(data, 65)!.Value;
        Assert.Equal(16, glyph.Span[0]);
        var image = font.Characters[0].OriginalPicture!.Image;
        bytes[(int)data.Map.Span[65] + 1] = 0;
        Assert.Equal(0, glyph.Span[1]);
        Assert.Equal(0, image.CreatePalettedPixels()[0]);
        Assert.Null(GetHexChar(data, 66));
    }

    private sealed class ProbeGlyph(byte[] source) : ConsoleGlyph(source, 1, 9, 16)
    {
        public (int Conversion, int Frame)? Seen { get; private set; }
        public override byte[] CreatePalettedPixels(int conversion = 0, int frame = 0)
        {
            Seen = (conversion, frame);
            return base.CreatePalettedPixels(conversion, frame);
        }
    }

    [Fact]
    public void BitmapCopyUsesColumnMajorPitchNormalConversionAndDefaultFrame()
    {
        using var fixture = Fixture(); var data = Read(fixture.RootElement, fixture.RootElement.GetProperty("cases")[0]);
        var glyph = new ProbeGlyph(new byte[16]);
        BitmapCopy? copy = null;
        glyph.CopyPixels(data, value => copy = value, 1, 23);
        Assert.Equal((0, 0), glyph.Seen);
        Assert.NotNull(copy);
        Assert.Equal(16, copy.XPitch); Assert.Equal(1, copy.YPitch);
        Assert.Equal(data.ConsolePalette, copy.Palette);
        var small = new SmallGlyph(new byte[16], 1, 10, 18);
        small.CopyPixels(data, value => copy = value, 1, 23);
        Assert.Equal(data.SmallPalette, copy.Palette); Assert.Equal(18, copy.XPitch);
    }

    [Fact]
    public void TranslationRangesUseSharedEncodingAndLeaveUntranslatedZero()
    {
        using var fixture = Fixture(); var data = Read(fixture.RootElement, fixture.RootElement.GetProperty("cases")[0]);
        var font = CreateHexLumpFont(data, "console", 7, image => new(image), _ => { });
        var small = CreateHexLumpFont2(data, "small", 7, image => new(image), _ => { });
        font.LoadTranslations(16); small.LoadTranslations(16);
        Assert.Equal((1 << 30) | (1 << 16) | (2 << 8) | 240, font.Translations[0]);
        Assert.Equal((1 << 30) | (15 << 8) | 255, small.Translations[0]);
        Assert.Equal(0, font.Translations[12]); Assert.Equal(0, small.Translations[12]);
        font.LoadTranslations(0); Assert.Empty(font.Translations);
    }

    [Fact]
    public void MissingResourcesBadDimensionsAndDependencyFailuresSurfaceErrors()
    {
        using var fixture = Fixture(); var data = Read(fixture.RootElement, fixture.RootElement.GetProperty("cases")[0]);
        var missing = new Data(ReadOnlyMemory<byte>.Empty, new uint[65536], int.MaxValue, int.MinValue, new uint[18], new uint[18]);
        Assert.Throws<InvalidOperationException>(() => CreateHexLumpFont(missing, "missing", 0, image => new(image), _ => { }));
        Assert.Throws<InvalidOperationException>(() => GetHexChar(missing, 65));
        Assert.Throws<ArgumentOutOfRangeException>(() => GetHexChar(data, 65536));
        Assert.Throws<ArgumentOutOfRangeException>(() => GetHexChar(data, -1));
        Assert.Throws<ArgumentException>(() => new ConsoleGlyph(new byte[1], 1, 9, 16).CreatePalettedPixels());
        Assert.Throws<ArgumentException>(() => new SmallGlyph(new byte[16], 1, 9, 18).CreatePalettedPixels());
        Assert.Throws<InvalidOperationException>(() => CreateHexLumpFont(data, "failed", 0, _ => null!, _ => { }));
        Assert.Throws<InvalidOperationException>(() => CreateHexLumpFont2(data, "failed", 0, image => new(image), _ => throw new InvalidOperationException("registration failed")));
        Assert.Throws<InvalidOperationException>(() => new ConsoleGlyph(new byte[16], 1, 9, 16).CopyPixels(data, _ => throw new InvalidOperationException("bitmap failed")));
    }
}
