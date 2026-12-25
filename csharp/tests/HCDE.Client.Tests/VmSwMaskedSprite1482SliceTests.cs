using Sprite = HCDE.Client.VmSwMaskedSprite1482Slice;
using Style = HCDE.Client.VmSwSpriteStyle1481Slice;
using Texture = HCDE.Client.VmSwTexture1479Slice;

namespace HCDE.Client.Tests;

public class VmSwMaskedSprite1482SliceTests
{
    private static readonly Style.Style Normal = new(Style.Operation.Add, Style.Alpha.Source,
        Style.Alpha.InverseSource, Style.Flags.None);

    [Fact]
    public void Paletted2DColumnsRespectTransparentSpansAndFixedPointBounds()
    {
        var host = new RecordingHost();
        var sprite = new Sprite(host, new Style(host));
        var texture = new Texture(new Pixels(2, 4) { Masked = true, Indexed = [0, 1, 1, 0, 2, 2, 0, 0] });
        sprite.DrawMasked2D(0, 2, 0, 4, new(texture, 4, false), Normal);

        Assert.Equal(new[] { (0, 1, 2, 98304u), (1, 0, 2, 32768u) },
            host.Columns.Select(column => (column.X, column.Y, column.Count, column.FractionY)));
        Assert.All(host.Columns, column =>
        {
            Assert.Equal(65536u, column.StepY);
            Assert.Equal(Style.Drawer.Draw, column.Drawer);
            Assert.Empty(column.Bgra.ToArray());
        });
        Assert.Equal(new byte[] { 0, 1, 1, 0 }, host.Columns[0].Indexed.ToArray());
    }

    [Fact]
    public void ProjectedSpriteOffsetsClippedLightingAndCarriesNegativeVerticalStep()
    {
        var host = new RecordingHost();
        var sprite = new Sprite(host, new Style(host));
        var texture = new Texture(new Pixels(2, 4) { Indexed = [1, 1, 1, 1, 2, 2, 2, 2] });
        sprite.DrawMasked(1, 1, true, true, new(0, 4, 1, 1, 0, 1), 1, 3,
            new(x => 10 + x, 2, 100, true, false), new(texture, 4, false), [0, 1, 1, 0], [5, 5, 5, 5], Normal);

        Assert.Equal(new[] { (13f, 100, true), (15f, 100, true) }, host.Lights);
        Assert.Equal(new[] { (1, 1, 4), (2, 1, 4) }, host.Columns.Select(column => (column.X, column.Y, column.Count)));
        Assert.All(host.Columns, column => Assert.Equal(unchecked((uint)-65536), column.StepY));
        Assert.Equal(2, host.Columns[0].Indexed.Span[0]);
    }

    [Fact]
    public void BgraColumnsUseMipPixelsButKeepBaseTransparencyAndNormalizedSteps()
    {
        var host = new RecordingHost { Bgra = true, Mipmaps = true, LodBias = 2.1, MinificationFilter = true };
        var sprite = new Sprite(host, new Style(host));
        var texture = new Texture(new Pixels(4, 4) { Colors = Enumerable.Repeat(0xff123456u, 16).ToArray() });
        sprite.DrawMasked2D(0, 2, 0, 2, new(texture, 4, true), Normal);
        Assert.Equal(2, host.Columns.Count);
        Assert.All(host.Columns, column =>
        {
            Assert.Equal(2, column.TextureHeight);
            Assert.Equal(2, column.Count);
            Assert.Equal(1u << 29, column.StepY);
            Assert.Equal(1u << 28, column.FractionY);
            Assert.Equal(new uint[] { 0xff123456, 0xff123456 }, column.Bgra.ToArray());
            Assert.Equal(2, column.NextBgra.Length);
        });
    }

    [Fact]
    public void ProjectedSpriteUsesPerspectiveDepthWithoutOverridingFixedLighting()
    {
        var host = new RecordingHost { HasFixedLight = true };
        var sprite = new Sprite(host, new Style(host));
        var texture = new Texture(new Pixels(2, 4) { Indexed = [1, 1, 1, 1, 2, 2, 2, 2] });
        sprite.DrawMasked(2, 1, false, false, new(0, 4, 1, 2, 0, 1), 0, 4,
            new(_ => 0, 0, 100, false, false), new(texture, 4, false), [0, 0, 0, 0], [8, 8, 8, 8], Normal);
        Assert.Empty(host.Lights);
        Assert.Equal(new[] { 0, 0, 1, 1 }, host.Columns.Select(column => column.Y));
        Assert.Equal(new[] { 65536u, 74898u, 87381u, 104858u }, host.Columns.Select(column => column.StepY));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EqualClipBoundsKeepTheNativeFormatSpecificDispatch(bool bgra)
    {
        var host = new RecordingHost { Bgra = bgra };
        var sprite = new Sprite(host, new Style(host));
        var texture = new Texture(new Pixels(1, 2) { Indexed = [1, 1], Colors = [0xffffffff, 0xffffffff] });
        sprite.DrawMasked(2, 1, false, false, new(0, 1, 1, 1, 0, 1), 0, 1,
            new(_ => 0, 0, 0, false, true), new(texture, 2, false), [1], [1], Normal);

        if (bgra)
            Assert.Equal(0, Assert.Single(host.Columns).Count);
        else
            Assert.Empty(host.Columns);
    }

    internal sealed class Pixels(int width, int height) : Texture.Source
    {
        public int TexelWidth => width;
        public int TexelHeight => height;
        public double DisplayWidth => width;
        public double DisplayHeight => height;
        public bool ShouldUpscale => false;
        public bool Masked { get; init; }
        public byte[] Indexed { get; init; } = [];
        public uint[] Colors { get; init; } = [];
        public Texture.TextureBuffer CreateTextureBuffer(Texture.BufferFlags flags) => new(width, height, default);
        public ReadOnlyMemory<byte> GetIndexedPixels(Texture.Style style) => Indexed;
        public ReadOnlyMemory<uint> GetBgraBitmap() => Colors;
        public bool CheckModified(Texture.Style style) => false;
        public byte MapToPalette(uint pixel) => throw new NotSupportedException();
    }

    internal sealed class RecordingHost : Sprite.Host, Style.Host
    {
        public int Width => 8;
        public int Height => 8;
        public int CurrentUpdate => 0;
        public float CenterY => 2;
        public float InverseZScale => 1;
        public double ViewZ => 0;
        public bool Bgra { get; init; }
        public bool HasFixedLight { get; init; }
        public bool HasFixedColormap => false;
        public bool Mipmaps { get; init; }
        public bool MagnificationFilter => false;
        public bool MinificationFilter { get; init; }
        public double LodBias { get; init; }
        public bool DrawTranslucency => true;
        public float TransSouls => 1;
        public int FixedLightLevel => -1;
        public int FixedLightShade => 0;
        public ReadOnlyMemory<byte>? FixedColormap => null;
        public ReadOnlyMemory<byte> IdentityColormap => default;
        public List<Sprite.Column> Columns { get; } = [];
        public List<(float Position, int Level, bool Foggy)> Lights { get; } = [];
        public void SetColumnLight(float position, int level, bool foggy) => Lights.Add((position, level, foggy));
        public void DrawColumn(Sprite.Column column) => Columns.Add(column);
        public Style.Style CheckFuzz(Style.Style style) => style;
        public Style.Translation? FindTranslation(int translation) => null;
        public ReadOnlyMemory<byte> GetShadeColormap(int index) => default;
        public byte PickFixedColor(int red6, int green6, int blue6) => 0;
        public void SetLight(Style.Light light) { }
        public void SetLight(int visibility, int shade) { }
        public void SetBaseColormap(ReadOnlyMemory<byte> colormap) { }
    }
}
