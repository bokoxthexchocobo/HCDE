using Texture = HCDE.Client.VmSwTexture1479Slice;

namespace HCDE.Client.Tests;

public class VmSwTexture1479SliceTests
{
    [Fact]
    public void ConstructorProbesPhysicalDimensionsAndUsesAsymmetricBitRounding()
    {
        var source = new Source { Width = 6, Height = 5, TexelWidth = 3, TexelHeight = 2, ShouldUpscale = true };
        var texture = new Texture(source);
        Assert.Equal((6, 5, 2, 2, 3, (ushort)3),
            (texture.Width, texture.Height, texture.PhysicalScale, texture.WidthBits, texture.HeightBits, texture.WidthMask));
        Assert.Equal((1.5, 0.5), (texture.ScaleX, texture.ScaleY));
        Assert.Equal(Texture.BufferFlags.Upscale | Texture.BufferFlags.ProcessData | Texture.BufferFlags.CheckOnly,
            Assert.Single(source.BufferRequests));
        var one = new Texture(new Source { Width = 1, Height = 1, TexelWidth = 1, TexelHeight = 1 });
        Assert.Equal((0, 0, (ushort)0), (one.WidthBits, one.HeightBits, one.WidthMask));
    }

    [Fact]
    public void UpscaledPixelsTransposeAndMaskedSpansUseEachFormatsTransparencyRule()
    {
        var source = new Source
        {
            Width = 2, Height = 3, TexelWidth = 1, TexelHeight = 1, ShouldUpscale = true, Masked = true,
            ColorPixels = [0xff000001, 0x00000002, 0xff000000, 0xff000004, 0xff000005, 0xff000006]
        };
        var texture = new Texture(source);
        var paletted = texture.UpdatePixels(Texture.Style.Paletted, 0);
        Assert.Equal(new byte[] { 1, 0, 5, 2, 4, 6 }, paletted.Indexed.ToArray());
        Assert.Equal(new Texture.ColumnSpan[] { new(0, 1), new(2, 1), new(0, 0) }, paletted.Columns[0]);
        Assert.Equal(new Texture.ColumnSpan[] { new(0, 3), new(0, 0) }, paletted.Columns[1]);

        var bgra = texture.UpdatePixels(Texture.Style.Bgra, 0);
        Assert.Equal(new uint[] { 0xff000001, 0xff000000, 0xff000005, 0x00000002, 0xff000004, 0xff000006, 99 },
            bgra.Bgra.ToArray());
        Assert.Equal(new Texture.ColumnSpan[] { new(0, 3), new(0, 0) }, bgra.Columns[0]);
        Assert.Equal(new Texture.ColumnSpan[] { new(1, 2), new(0, 0) }, bgra.Columns[1]);
        Assert.Equal(1, source.MipmapCalls);

        source.Modified = true;
        source.ColorPixels = [0xffff0000, 0xff00ff00, 0xff0000ff, 0xff000000, 0, 0];
        Assert.Equal(new byte[] { 76, 36, 0, 142, 0, 0 },
            texture.UpdatePixels(Texture.Style.Luminance, 1).Indexed.ToArray());
    }

    [Fact]
    public void UpdatePublishesOncePerFrameAndKeepsSpansAcrossPixelChanges()
    {
        var source = new Source
        {
            Width = 2, Height = 2, TexelWidth = 2, TexelHeight = 2, IndexedPixels = [0, 1, 1, 1],
            ColorPixels = [0xff000001, 0xff000002, 0xff000003, 0xff000004]
        };
        var texture = new Texture(source);
        var first = texture.UpdatePixels(Texture.Style.Paletted, 4);
        source.Modified = true;
        source.IndexedPixels = [8, 8, 8, 8];
        Assert.Same(first, texture.UpdatePixels(Texture.Style.Paletted, 4));
        var second = texture.UpdatePixels(Texture.Style.Paletted, 5);
        Assert.Equal(new byte[] { 8, 8, 8, 8 }, second.Indexed.ToArray());
        Assert.Same(first.Columns, second.Columns);
        Assert.Same(second.Columns[0], second.Columns[1]);
        Assert.Equal(2, source.IndexedCalls);

        Assert.Equal(new uint[] { 0xff000001, 0xff000003, 0xff000002, 0xff000004, 99 },
            texture.UpdatePixels(Texture.Style.Bgra, 5).Bgra.ToArray());
        Assert.Equal(1, source.BitmapCalls);
    }

    [Fact]
    public void TruncatedIndexedPixelsCannotPoisonTheNextUpdate()
    {
        var source = new Source { Width = 2, Height = 2, TexelWidth = 2, IndexedPixels = [1], Masked = true };
        var texture = new Texture(source);
        Assert.Throws<InvalidDataException>(() => texture.UpdatePixels(Texture.Style.Paletted, 0));
        source.IndexedPixels = [1, 0, 0, 1];
        Assert.Equal(source.IndexedPixels, texture.UpdatePixels(Texture.Style.Paletted, 0).Indexed.ToArray());
        Assert.Equal(2, source.IndexedCalls);
    }

    private sealed class Source : Texture.Source
    {
        public int Width { get; init; }
        public int Height { get; init; }
        public int TexelWidth { get; init; }
        public int TexelHeight { get; init; }
        public double DisplayWidth => 2;
        public double DisplayHeight => 4;
        public bool ShouldUpscale { get; init; }
        public bool Masked { get; init; }
        public bool Modified { get; set; }
        public byte[] IndexedPixels { get; set; } = [];
        public uint[] ColorPixels { get; set; } = [];
        public List<Texture.BufferFlags> BufferRequests { get; } = [];
        public int IndexedCalls { get; private set; }
        public int BitmapCalls { get; private set; }
        public int MipmapCalls { get; private set; }
        public Texture.TextureBuffer CreateTextureBuffer(Texture.BufferFlags flags)
        {
            BufferRequests.Add(flags);
            return new(Width, Height, ColorPixels);
        }
        public bool CheckModified(Texture.Style style) => Modified;
        public byte MapToPalette(uint pixel) => (byte)pixel;
        public ReadOnlyMemory<byte> GetIndexedPixels(Texture.Style style) { IndexedCalls++; return IndexedPixels; }
        public ReadOnlyMemory<uint> GetBgraBitmap() { BitmapCalls++; return ColorPixels; }
        public ReadOnlyMemory<uint> AddBgraMipmaps(uint[] basePixels, int width, int height)
        {
            MipmapCalls++;
            return basePixels.Append(99u).ToArray();
        }
    }
}
