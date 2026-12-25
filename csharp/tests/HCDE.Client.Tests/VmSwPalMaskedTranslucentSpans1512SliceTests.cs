using Draw = HCDE.Client.VmSwPalMaskedTranslucentSpans1512Slice;
using Blend = HCDE.Client.VmSwPalWallColumns1502Slice.BlendMethod;

namespace HCDE.Client.Tests;

public class VmSwPalMaskedTranslucentSpans1512SliceTests
{
    [Theory]
    [InlineData(64, 64)]
    [InlineData(3, 5)]
    public void PackedSpanSkipsZeroBeforeColormapAndWrapsToAVisibleTexel(int width, int height)
    {
        var (draw, _, tables) = Setup();
        var texture = new byte[width * height];
        texture[0] = 1;
        tables.Rgb32k[8448] = 47;
        byte[] destination = [9, 1, 1, 9];
        draw.Draw(new(1, 2, uint.MaxValue, uint.MaxValue, 1, 1, width, height, 0, 0), destination,
            texture, [255, 2], [], Blend.Packed, default, [0, 0, 0x10000000], [0, 0x100]);
        Assert.Equal(new byte[] { 9, 1, 47, 9 }, destination);
    }

    [Fact]
    public void RgbSpanCombinesWeightedForegroundAndBackgroundOnlyOnUnmaskedTexels()
    {
        var (draw, colors, tables) = Setup();
        colors[1] = new(120, 80, 40);
        colors[2] = new(40, 20, 80);
        tables.Rgb256k[(15 << 12) | (8 << 6) | 17] = 73;
        byte[] destination = [2, 2];
        draw.Draw(new(0, 1, 0, 0, 1u << 31, 0, 2, 1, 0, 0), destination,
            [0, 1], [255, 1], [], Blend.PaletteRgb, new(16384, 49152), [], []);
        Assert.Equal(new byte[] { 2, 73 }, destination);
    }

    [Fact]
    public void MaskedTranslucencyAdvancesLightPositionAcrossTransparentPixels()
    {
        if (!System.Runtime.Intrinsics.X86.Sse.IsSupported)
            return;
        var (draw, colors, tables) = Setup();
        colors[1] = new(100, 0, 0);
        colors[2] = new(20, 0, 0);
        colors[5] = new(120, 0, 0);
        tables.Rgb256k[(119 >> 2) << 12] = 5;
        tables.Rgb256k[15 << 12] = 63;
        byte[] output = [9, 9];
        draw.Draw(new(0, 1, 0, 0, 1u << 31, 0, 2, 1, 0, 999), output, [0, 1], [0, 2],
            [new(0xff0000, 1000, 1, 0, 1)], Blend.PaletteRgb, new(32768, 0), [], []);
        Assert.Equal(new byte[] { 9, 63 }, output);
    }

    private static (Draw Drawer, VmPaletteEntry[] Palette, VmColorBlendTableSet Tables) Setup()
    {
        var colors = new VmPaletteEntry[256];
        var tables = new VmColorBlendTableSet(new byte[32768], new byte[262144], new uint[0, 0], new uint[0, 0], []);
        return (new Draw(colors, tables), colors, tables);
    }
}
