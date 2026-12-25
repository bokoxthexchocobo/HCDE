using Mips = HCDE.Client.VmSwBgraMipmaps1480Slice;
using Texture = HCDE.Client.VmSwTexture1479Slice;

namespace HCDE.Client.Tests;

public class VmSwBgraMipmaps1480SliceTests
{
    [Fact]
    public void TransposeAndLevelSizingPreserveOddAndNonSquareDimensions()
    {
        Assert.Equal(new uint[] { 1, 4, 2, 5, 3, 6 }, Mips.TransposeBitmap([1, 2, 3, 4, 5, 6], 3, 2));
        Assert.Equal(3, Mips.MipmapLevels(5, 3));
        Assert.Equal(18, Mips.PixelCount(5, 3));
        Assert.Equal(9, Mips.PixelCount(1, 5) + Mips.PixelCount(1, 1));
        Assert.Equal(new uint[] { 0x12345678 }, Mips.Generate([0x12345678], 1, 1));
        Assert.Throws<ArgumentException>(() => Mips.Generate([1], 3, 2));
    }

    [Fact]
    public void OddWidthSamplesTheClampedFarTapAndFiltersAlphaInLinearSpace()
    {
        uint[] source = [0x00000000, 0x007f0000, 0xff0000ff];
        var result = Mips.Generate(source, 3, 1);
        Assert.Equal(new uint[] { 0x00000000, 0x007f0000, 0xff0000ff, 0xba0000ba }, result);
    }

    [Fact]
    public void TextureDefaultUsesWrappedSharpeningAndKeepsLinearValuesBetweenLevels()
    {
        var texture = new Texture(new BitmapSource());
        var frame = texture.UpdatePixels(Texture.Style.Bgra, 0);
        Assert.Equal(new uint[] { 0, 0, 0xffffffff, 0xffffffff, 0xb6b6b6b6, 0xffffffff, 0xe0e0e0e0 },
            frame.Bgra.ToArray());
        Assert.Equal(4, frame.Columns.Count);
    }

    [Fact]
    public void TwoDimensionalColorAndAlphaFixtureMatchesNativeFilter()
    {
        uint[] source =
        [
            0x00000000, 0x112f5317, 0x225ea62e, 0x338df945,
            0x44bc4c5c, 0x55eb9f73, 0x661af28a, 0x774945a1,
            0x887898b8, 0x99a7ebcf, 0xaad63ee6, 0xbb0591fd,
            0xcc34e414, 0xdd63372b, 0xee928a42, 0xffc1dd59
        ];
        var result = Mips.Generate(source, 4, 4);
        Assert.Equal(source, result[..16]);
        Assert.Equal(new uint[] { 0x69857498, 0x818badb5, 0xc2939f9a, 0xdca69bb9, 0xaa9398a9 }, result[16..]);
    }

    private sealed class BitmapSource : Texture.Source
    {
        public int TexelWidth => 4;
        public int TexelHeight => 1;
        public double DisplayWidth => 4;
        public double DisplayHeight => 1;
        public bool ShouldUpscale => false;
        public bool Masked => true;
        public Texture.TextureBuffer CreateTextureBuffer(Texture.BufferFlags flags) => new(4, 1, default);
        public ReadOnlyMemory<byte> GetIndexedPixels(Texture.Style style) => throw new NotSupportedException();
        public ReadOnlyMemory<uint> GetBgraBitmap() => new uint[] { 0, 0, 0xffffffff, 0xffffffff };
        public bool CheckModified(Texture.Style style) => false;
        public byte MapToPalette(uint pixel) => throw new NotSupportedException();
    }
}
