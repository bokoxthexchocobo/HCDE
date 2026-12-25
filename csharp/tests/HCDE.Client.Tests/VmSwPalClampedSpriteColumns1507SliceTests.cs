using Sprite = HCDE.Client.VmSwPalClampedSpriteColumns1507Slice;
using Blend = HCDE.Client.VmSwPalWallColumns1502Slice.BlendMethod;

namespace HCDE.Client.Tests;

public class VmSwPalClampedSpriteColumns1507SliceTests
{
    [Theory]
    [InlineData(Sprite.Mode.Add, 1)]
    [InlineData(Sprite.Mode.TranslatedAdd, 0)]
    public void PackedAddClampsEachChannelAfterColormapAndOptionalTranslation(Sprite.Mode mode, byte texel)
    {
        var (draw, _, tables) = Setup();
        tables.Rgb32k[32767] = 47;
        byte[] output = [5, 1, 5];
        draw.Draw(mode, Blend.Packed, new(1, 1, 2, 0, 0), output,
            [texel], [0, 1], [1], [0, 0x40000000], [0, 0x00100400]);
        Assert.Equal(new byte[] { 5, 47, 5 }, output);
    }

    [Theory]
    [InlineData(Sprite.Mode.Add, 1)]
    [InlineData(Sprite.Mode.TranslatedAdd, 0)]
    public void RgbAddUsesWeightsAndSaturatesPaletteCoordinates(Sprite.Mode mode, byte texel)
    {
        var (draw, palette, tables) = Setup();
        palette[1] = new(200, 80, 0);
        palette[2] = new(190, 40, 20);
        tables.Rgb256k[(63 << 12) | (20 << 6) | 5] = 20;
        byte[] output = [2];
        draw.Draw(mode, Blend.PaletteRgb, new(1, 0, 1, 0, 0, 32768, 65536), output,
            [texel], [0, 1], [1], [], []);
        Assert.Equal(20, output[0]);
    }

    [Fact]
    public void SubtractClampsNegativesAndDoesNotTreatSpriteIndexZeroAsTransparent()
    {
        var (draw, palette, tables) = Setup();
        palette[1] = new(120, 20, 120);
        palette[2] = new(40, 100, 40);
        tables.Rgb32k[7424] = 26;
        tables.Rgb256k[(5 << 12) | 5] = 27;
        byte[] output = [2];
        draw.Draw(Sprite.Mode.Subtract, Blend.Packed, new(1, 0, 1, 0, 0), output,
            [0], [1], [], [0, 0x10000200], [0, 0, 0x02000100]);
        Assert.Equal(26, output[0]);
        output[0] = 2;
        draw.Draw(Sprite.Mode.Subtract, Blend.PaletteRgb, new(1, 0, 1, 0, 0, 32768, 65536), output,
            [0], [1], [], [], []);
        Assert.Equal(27, output[0]);
    }

    [Fact]
    public void ShadedAddKeepsFullDestinationWeightAndQuantizesZeroCoverage()
    {
        var (draw, palette, tables) = Setup();
        palette[2] = new(200, 32, 0);
        palette[3] = new(128, 128, 64);
        tables.Rgb256k[(50 << 12) | (8 << 6)] = 30;
        tables.Rgb256k[(63 << 12) | (24 << 6) | 8] = 31;
        byte[] output = [2, 2];
        draw.Draw(Sprite.Mode.ShadedAdd, Blend.Packed, new(2, 0, 1, 0, 1 << 16, SolidColor: 3),
            output, [0, 1], [0, 32], [], [], []);
        Assert.Equal(new byte[] { 30, 31 }, output);
    }

    private static (Sprite Drawer, VmPaletteEntry[] Palette, VmColorBlendTableSet Tables) Setup()
    {
        var colors = new VmPaletteEntry[256];
        var tables = new VmColorBlendTableSet(new byte[32768], new byte[262144], new uint[0, 0], new uint[0, 0], []);
        return (new Sprite(colors, tables), colors, tables);
    }
}
