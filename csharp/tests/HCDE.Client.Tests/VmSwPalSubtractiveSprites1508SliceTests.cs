using Sprite = HCDE.Client.VmSwPalSubtractiveSprites1508Slice;
using Blend = HCDE.Client.VmSwPalWallColumns1502Slice.BlendMethod;

namespace HCDE.Client.Tests;

public class VmSwPalSubtractiveSprites1508SliceTests
{
    [Theory]
    [InlineData(Sprite.Mode.TranslatedSubtract, 0, 7424)]
    [InlineData(Sprite.Mode.ReverseSubtract, 1, 0)]
    [InlineData(Sprite.Mode.TranslatedReverseSubtract, 0, 0)]
    public void PackedSpriteModesApplyRemapThenClampInTheSpecifiedDirection(Sprite.Mode mode, byte texel, int expectedIndex)
    {
        var (drawer, _, tables) = Setup();
        tables.Rgb32k[7424] = 55;
        tables.Rgb32k[0] = 4;
        byte[] destination = [9, 2, 9];
        drawer.Draw(mode, Blend.Packed, new(1, 1, 2, 0, 0), destination,
            [texel], [0, 3], [1], [0, 0, 0, 0x10000200], [0, 0, 0x02000100]);
        Assert.Equal(new byte[] { 9, tables.Rgb32k[expectedIndex], 9 }, destination);
    }

    [Theory]
    [InlineData(Sprite.Mode.TranslatedSubtract, 0, 51)]
    [InlineData(Sprite.Mode.ReverseSubtract, 1, 52)]
    [InlineData(Sprite.Mode.TranslatedReverseSubtract, 0, 52)]
    public void RgbSpriteModesApplyBothAlphaWeightsBeforeSubtracting(Sprite.Mode mode, byte texel, byte expected)
    {
        var (drawer, palette, tables) = Setup();
        palette[3] = new(120, 20, 120);
        palette[2] = new(40, 100, 40);
        tables.Rgb256k[(5 << 12) | 5] = 51;
        tables.Rgb256k[22 << 6] = 52;
        byte[] destination = [2, 9, 2];
        drawer.Draw(mode, Blend.PaletteRgb, new(2, 0, 2, 1 << 16, -(1 << 16), 32768, 65536),
            destination, [texel, texel], [0, 3], [1], [], []);
        Assert.Equal(new byte[] { expected, 9, expected }, destination);
    }

    private static (Sprite Drawer, VmPaletteEntry[] Palette, VmColorBlendTableSet Tables) Setup()
    {
        var colors = new VmPaletteEntry[256];
        var tables = new VmColorBlendTableSet(new byte[32768], new byte[262144], new uint[0, 0], new uint[0, 0], []);
        return (new Sprite(colors, tables), colors, tables);
    }
}
