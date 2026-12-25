using Sprite = HCDE.Client.VmSwPalTranslatedColumns1506Slice;
using Wall = HCDE.Client.VmSwPalWallColumns1502Slice;

namespace HCDE.Client.Tests;

public class VmSwPalTranslatedColumns1506SliceTests
{
    [Fact]
    public void TranslatedColumnAppliesRemapBeforeColormapWithReverseTextureStepping()
    {
        var (drawer, _, _) = Setup();
        byte[] output = [9, 9, 9, 9, 9, 9];
        drawer.DrawColumn(Sprite.Mode.Translated, Wall.BlendMethod.Packed,
            new(3, 1, 2, 2 << 16, -(1 << 16)), output, [0, 1, 2], [10, 11, 12], [1, 2, 0], [], []);
        Assert.Equal(new byte[] { 9, 10, 9, 12, 9, 11 }, output);
    }

    [Theory]
    [InlineData(Sprite.Mode.Additive, 1)]
    [InlineData(Sprite.Mode.TranslatedAdditive, 0)]
    public void AdditivePackedModesUseLitSourceAndBackground(Sprite.Mode mode, byte material)
    {
        var (drawer, _, tables) = Setup();
        tables.Rgb32k[8448] = 77;
        uint[] sourceBlend = [0, 0, 0x10000000];
        uint[] destinationBlend = [0, 0x100, 0];
        byte[] output = [1];
        drawer.DrawColumn(mode, Wall.BlendMethod.Packed, new(1, 0, 1, 0, 0), output,
            [material], [0, 2], [1], sourceBlend, destinationBlend);
        Assert.Equal(77, output[0]);
    }

    [Theory]
    [InlineData(Sprite.Mode.Additive, 1)]
    [InlineData(Sprite.Mode.TranslatedAdditive, 0)]
    public void AdditiveRgbModesUseExplicitAlphaWeightsAndClampHighChannels(Sprite.Mode mode, byte material)
    {
        var (drawer, colors, tables) = Setup();
        colors[1] = new(240, 20, 20);
        colors[2] = new(160, 100, 0);
        tables.Rgb256k[(63 << 12) | (27 << 6) | 2] = 81;
        byte[] output = [2];
        drawer.DrawColumn(mode, Wall.BlendMethod.PaletteRgb, new(1, 0, 1, 0, 0, 32768, 65536),
            output, [material], [0, 1], [1], [], []);
        Assert.Equal(81, output[0]);
    }

    [Fact]
    public void ShadedPackedUsesColormapAsOpacityAndPreservesZeroCoverage()
    {
        var (drawer, _, tables) = Setup();
        tables.Col2Rgb8[16, 3] = 0x10000000;
        tables.Col2Rgb8[48, 2] = 0x100;
        tables.Rgb32k[8448] = 85;
        byte[] output = [2, 2];
        drawer.DrawColumn(Sprite.Mode.Shaded, Wall.BlendMethod.Packed, new(2, 0, 1, 0, 1 << 16, SolidColor: 3),
            output, [0, 1], [0, 16], [], [], []);
        Assert.Equal(new byte[] { 2, 85 }, output);
    }

    [Fact]
    public void ShadedRgbMixesSolidColorAndDestinationUsingCoverage()
    {
        var (drawer, colors, tables) = Setup();
        colors[2] = new(0, 128, 0);
        colors[3] = new(128, 0, 0);
        tables.Rgb256k[(8 << 12) | (24 << 6)] = 91;
        byte[] output = [2];
        drawer.DrawColumn(Sprite.Mode.Shaded, Wall.BlendMethod.PaletteRgb, new(1, 0, 1, 0, 0, SolidColor: 3),
            output, [1], [0, 16], [], [], []);
        Assert.Equal(91, output[0]);
    }

    private static (Sprite Drawer, VmPaletteEntry[] Palette, VmColorBlendTableSet Tables) Setup()
    {
        var colors = new VmPaletteEntry[256];
        var tables = new VmColorBlendTableSet(new byte[32768], new byte[262144], new uint[65, 256], new uint[0, 0], []);
        return (new Sprite(colors, tables), colors, tables);
    }
}
