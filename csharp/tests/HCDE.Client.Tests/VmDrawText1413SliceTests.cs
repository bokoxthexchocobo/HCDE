using System.Text;
using System.Text.Json;
using static HCDE.Client.VmDrawText1413Slice;

namespace HCDE.Client.Tests;

public class VmDrawText1413SliceTests
{
    private sealed class Capture
    {
        public List<long[]> Queries { get; } = [];
        public List<long[]> Translations { get; } = [];
        public List<long[]> Tags { get; } = [];
        public List<long[]> Colors { get; } = [];
        public List<long[]> Sets { get; } = [];
        public List<DrawCall> Draws { get; } = [];
        public Parameters Prototype { get; } = new();
        public bool Reject { get; set; }
        public Font Font { get; }
        public Host Host { get; }
        public Capture()
        {
            var pictures = new Dictionary<int, Texture>();
            Font = new(10, 1, (codepoint, color) =>
            {
                var width = codepoint % 5 + 3;
                var missing = codepoint is 32 or 63;
                Queries.Add([codepoint, color, width, missing ? -1 : codepoint]);
                if (missing) return new(null, width);
                if (!pictures.TryGetValue(codepoint, out var picture)) pictures.Add(codepoint, picture = new(codepoint, width + 2, 8, 1.25, 2));
                return new(picture, width);
            }, color =>
            {
                uint rgba = color == 1 ? 0x80c86432 : color == 2 ? 0x4032c864 : color == 12 ? 0xffffffff : 0xc0804020;
                Translations.Add([color, 100 + color, rgba]);
                return new(100 + color, rgba);
            });
            Host = new(16, (picture, x, y, first, args, p) =>
            {
                Tags.Add([first, args.ReadInt(), Bits(x), Bits(y)]);
                CopyParameters(Prototype, p); Stamp(picture, x, y, p);
                return !Reject;
            }, (picture, x, y, p) => { Sets.Add([picture.Id, Bits(x), Bits(y)]); Stamp(picture, x, y, p); }, Draws.Add);
        }
        public ByteText Text(byte[] bytes) => new(bytes, (remaining, normal, bold) =>
        {
            var code = remaining.Span[0];
            var color = code == '-' ? normal : code == '+' ? bold : code == 'A' ? 1 : code == 'B' ? 2 : UndefinedColor;
            Colors.Add([normal, bold, code, color]);
            return new(color, 1);
        });
    }
    private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);
    private static long[] Snapshot(Parameters p) => [p.TranslationId, p.Color, Bits(p.X), Bits(p.Y), Bits(p.DestWidth),
        Bits(p.DestHeight), Bits(p.Left), p.CellX, p.CellY, (int)p.Monospace, p.Spacing, p.MaxStringLength];
    private static void Stamp(Texture picture, double x, double y, Parameters p)
    {
        p.X = x; p.Y = y; p.DestWidth = picture.Width * p.ScaleX * p.PatchScaleX;
        p.DestHeight = picture.Height * p.ScaleY * p.PatchScaleY; p.Left = picture.Left;
    }
    private static void CopyParameters(Parameters source, Parameters dest)
    {
        dest.ScaleX = source.ScaleX; dest.ScaleY = source.ScaleY; dest.PatchScaleX = source.PatchScaleX; dest.PatchScaleY = source.PatchScaleY;
        dest.CellX = source.CellX; dest.CellY = source.CellY; dest.Monospace = source.Monospace; dest.Spacing = source.Spacing;
        dest.MaxStringLength = source.MaxStringLength; dest.TranslationId = source.TranslationId; dest.Color = source.Color;
    }

    [Fact]
    public void CharacterOverloadsAndBothTextEncodingsMatchTwentyOneNativeCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "draw-text1413-native.json")));
        var index = 0;
        foreach (var c in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var capture = new Capture { Reject = c.GetProperty("reject").GetBoolean() };
            var p = capture.Prototype;
            int I(string key) => c.GetProperty(key).GetInt32();
            p.ScaleX = I("sx"); p.ScaleY = I("sy"); p.PatchScaleX = c.GetProperty("px").GetDouble(); p.PatchScaleY = c.GetProperty("py").GetDouble();
            p.CellX = I("cellx"); p.CellY = I("celly"); p.Monospace = (Monospacing)I("mono"); p.Spacing = I("spacing");
            p.MaxStringLength = I("maximum"); p.TranslationId = I("translation"); p.Color = c.GetProperty("color").GetUInt32();
            var kind = c.GetProperty("kind").GetString();
            var args = new TagArguments(kind == "direct" ? [20, 30] : [10, 20, 30]);
            var font = c.GetProperty("font").GetBoolean() ? capture.Font : null;
            if (kind == "direct") DrawChar(capture.Host, font, I("normal"), 10.25, 20.5, I("character"), 10, args);
            else if (kind == "vm") DrawCharVm(capture.Host, font, I("normal"), 10.25, 20.5, I("character"), args);
            else
            {
                TextInput text = kind == "wide" ? new WideText(c.GetProperty("wide").EnumerateArray().Select(v => v.GetUInt32()).ToArray()) :
                    capture.Text(c.GetProperty("bytes").EnumerateArray().Select(v => v.GetByte()).ToArray());
                DrawTextCommon(capture.Host, capture.Font, I("normal"), 10.25, 20.5, text, p);
            }
            var actual = JsonSerializer.Serialize(new { queries = capture.Queries, translations = capture.Translations, tags = capture.Tags,
                draws = capture.Draws.Select(d => new long[] { d.Picture.Id }.Concat(Snapshot(d.Parameters)).ToArray()).ToArray(),
                colors = capture.Colors, sets = capture.Sets, consumed = kind is "direct" or "vm" ? args.Position : 0,
                final = kind is "text" or "wide" ? Snapshot(p) : null });
            var expected = JsonSerializer.Serialize(fixture.RootElement.GetProperty("expected")[index]);
            Assert.True(expected == actual, $"Native text case {index}: expected {expected}; actual {actual}");
            index++;
        }
        Assert.Equal(21, index);
    }

    [Fact]
    public void LengthLimitCountsBytesForMixedUtf8AndUnitsForWideText()
    {
        var bytes = new Capture();
        DrawTextCommon(bytes.Host, bytes.Font, 1, 0, 0, bytes.Text([0xe2, 0x82, 0xac, 65, 0]), new() { MaxStringLength = 1 });
        Assert.Equal(8364, Assert.Single(bytes.Queries)[0]);
        var wide = new Capture();
        DrawTextCommon(wide.Host, wide.Font, 1, 0, 0, new WideText(new uint[] { 0x1f600, 65, 0 }), new() { MaxStringLength = 1 });
        Assert.Equal(0x1f600, Assert.Single(wide.Queries)[0]);
    }

    [Fact]
    public void PaletteTranslationSurvivesColorEscapeWhileRgbAndLookupColorChange()
    {
        var capture = new Capture(); var p = new Parameters { TranslationId = 900, Color = 0x804080c0 };
        DrawTextCommon(capture.Host, capture.Font, NativePalette, 0, 0, capture.Text([65, 28, 66, 65, 0]), p);
        Assert.Equal(new[] { 900, 900 }, capture.Draws.Select(d => d.Parameters.TranslationId));
        Assert.Equal(0x804080c0u, capture.Draws[0].Parameters.Color);
        Assert.Equal(0x800c644bu, capture.Draws[1].Parameters.Color);
        Assert.Equal(new long[] { -1, 2 }, capture.Queries.Select(q => q[1]));
    }

    [Fact]
    public void NewlineResetsCenterOffsetAndScaledLineHeightIsRetained()
    {
        var capture = new Capture(); var p = new Parameters { ScaleY = 2, PatchScaleY = 0.75, Spacing = 5, Monospace = Monospacing.CellCenter };
        DrawTextCommon(capture.Host, capture.Font, 1, 10.25, 20.5, capture.Text([65, 10, 66, 0]), p);
        Assert.Equal(16, p.CellY);
        Assert.Equal(12.25, capture.Draws[0].Parameters.X); Assert.Equal(10.25, capture.Draws[1].Parameters.X);
        Assert.Equal(20.5, capture.Draws[0].Parameters.Y); Assert.Equal(36.5, capture.Draws[1].Parameters.Y);
        Assert.Equal(1.5, capture.Draws[0].Parameters.Left); Assert.Equal(2, capture.Draws[1].Parameters.Left);
        Assert.NotSame(p, capture.Draws[0].Parameters); Assert.NotSame(capture.Draws[0].Parameters, capture.Draws[1].Parameters);
    }

    [Fact]
    public void CharacterAlphaMultipliesButTextAlphaUsesOriginalParameter()
    {
        var character = new Capture(); character.Prototype.Color = 0x804080c0;
        DrawChar(character.Host, character.Font, 1, 0, 0, 65, 10, new(new[] { 20 }));
        Assert.Equal(64u, Assert.Single(character.Draws).Parameters.Color >> 24);
        var text = new Capture();
        DrawTextCommon(text.Host, text.Font, 1, 0, 0, text.Text([65, 0]), new() { Color = 0x804080c0 });
        Assert.Equal(128u, Assert.Single(text.Draws).Parameters.Color >> 24);
    }

    [Fact]
    public void MissingFontsOrPicturesDoNotConsumeVmTagsAndRejectedTagsDoNotDraw()
    {
        var capture = new Capture(); var tags = new TagArguments([]);
        DrawCharVm(capture.Host, null, 1, 0, 0, 65, tags);
        DrawCharVm(capture.Host, capture.Font, 1, 0, 0, 32, tags);
        Assert.Equal(0, tags.Position); Assert.Empty(capture.Tags); Assert.Empty(capture.Draws);
        Assert.Throws<InvalidOperationException>(() => DrawCharVm(capture.Host, capture.Font, 1, 0, 0, 65, tags));
        capture.Reject = true;
        DrawCharVm(capture.Host, capture.Font, 1, 0, 0, 65, new(new[] { 10, 20 }));
        Assert.Empty(capture.Draws); Assert.Empty(capture.Translations);
    }

    [Fact]
    public void HexFontGlyphResourcesCanSupplyActualTextDraws()
    {
        var map = new uint[65536]; map[65] = 1;
        var source = new byte[18]; source[1] = 16; source[2] = 128;
        var data = new VmHexFont1412Slice.Data(source, map, 65, 66, new uint[18], new uint[18]);
        var hex = VmHexFont1412Slice.CreateHexLumpFont(data, "text", 7, image => new(image), _ => { });
        var image = hex.Characters[0].OriginalPicture!.Image;
        var picture = new Texture(65, image.Width, image.Height, image.LeftOffset, image.TopOffset);
        var font = new Font(hex.FontHeight, hex.GlobalKerning, (c, _) => c == 65 ? new(picture, hex.Characters[0].XMove) : new(null, hex.SpaceWidth),
            _ => new(0, 0xffffffff));
        var draws = new List<DrawCall>(); var pixels = new List<byte[]>();
        var host = new Host(16, (_, _, _, _, _, _) => throw new InvalidOperationException(), Stamp,
            d => { draws.Add(d); pixels.Add(image.CreatePalettedPixels()); });
        DrawTextCommon(host, font, 12, 0, 0, new ByteText(Encoding.UTF8.GetBytes("A A\0"), (_, _, _) => throw new InvalidOperationException()), new());
        Assert.Equal(new double[] { 0, 18 }, draws.Select(d => d.Parameters.X));
        Assert.All(pixels, p => Assert.Equal(2, p[0]));
    }

    [Fact]
    public void InvalidColorConsumptionAndRequiredCalleeFailuresSurfaceErrors()
    {
        var capture = new Capture();
        Assert.Throws<InvalidOperationException>(() => DrawTextCommon(capture.Host, capture.Font, 1, 0, 0,
            new ByteText(new byte[] { 28, 0 }, (_, _, _) => new(1, 10)), new()));
        Assert.Throws<InvalidOperationException>(() => DrawTextCommon(capture.Host, capture.Font, 1, 0, 0,
            new ByteText(new byte[] { 28, 0 }, (_, _, _) => new(1, -1)), new()));
        var failed = capture.Host with { AddTexture = _ => throw new InvalidOperationException("draw failed") };
        Assert.Throws<InvalidOperationException>(() => DrawTextCommon(failed, capture.Font, 1, 0, 0, capture.Text([65, 0]), new()));
        Assert.Throws<ArgumentNullException>(() => DrawTextCommon(capture.Host, null!, 1, 0, 0, capture.Text([65, 0]), new()));
    }
}
