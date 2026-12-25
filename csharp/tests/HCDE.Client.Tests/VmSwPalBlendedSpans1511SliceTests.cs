using Draw = HCDE.Client.VmSwPalBlendedSpans1511Slice;
using Blend = HCDE.Client.VmSwPalWallColumns1502Slice.BlendMethod;

namespace HCDE.Client.Tests;

public class VmSwPalBlendedSpans1511SliceTests
{
    [Theory]
    [InlineData(64, 64)]
    [InlineData(3, 5)]
    public void MaskedSpanLeavesZeroUntouchedAndSamplesWrappedColumnMajorTexels(int width, int height)
    {
        var (drawer, _, _) = Setup();
        var texture = new byte[width * height];
        texture[0] = 1;
        byte[] output = [2, 2, 2, 2];
        drawer.DrawMasked(new(1, 2, uint.MaxValue, uint.MaxValue, 1, 1, width, height, 0, 0),
            output, texture, [99, 8], []);
        Assert.Equal(new byte[] { 2, 2, 8, 2 }, output);
    }

    [Fact]
    public void MaskedSpanAdvancesLightPositionWhenSkippingTransparentTexels()
    {
        if (!System.Runtime.Intrinsics.X86.Sse.IsSupported)
            return;
        var (drawer, colors, tables) = Setup();
        colors[1] = new(100, 0, 0);
        colors[2] = new(20, 0, 0);
        tables.Rgb256k[(119 >> 2) << 12] = 55;
        byte[] output = [9, 9];
        drawer.DrawMasked(new(0, 1, 0, 0, 1u << 31, 0, 2, 1, 0, 999), output, [0, 1],
            [0, 2], [new(0xff0000, 1000, 1, 0, 1)]);
        Assert.Equal(new byte[] { 9, 55 }, output);
    }

    [Fact]
    public void PackedTranslucentSpanBlendsZeroTexelAfterColormapLookup()
    {
        var (drawer, _, tables) = Setup();
        tables.Rgb32k[8448] = 47;
        byte[] output = [1];
        drawer.DrawTranslucent(new(0, 0, 0, 0, 0, 0, 1, 1, 0, 0), output,
            [0], [2], [], Blend.Packed, default, [0, 0, 0x10000000], [0, 0x100]);
        Assert.Equal(47, output[0]);
    }

    [Fact]
    public void RgbTranslucentSpanWeightsBothPaletteColors()
    {
        var (drawer, colors, tables) = Setup();
        colors[1] = new(120, 80, 40);
        colors[2] = new(40, 20, 80);
        tables.Rgb256k[(15 << 12) | (8 << 6) | 17] = 73;
        byte[] output = [2, 2];
        drawer.DrawTranslucent(new(0, 1, 0, 0, 1, 1, 64, 64, 0, 0),
            output, new byte[4096], [1], [], Blend.PaletteRgb, new(16384, 49152), [], []);
        Assert.Equal(new byte[] { 73, 73 }, output);
    }

    private static (Draw Drawer, VmPaletteEntry[] Palette, VmColorBlendTableSet Tables) Setup()
    {
        var colors = new VmPaletteEntry[256];
        var tables = new VmColorBlendTableSet(new byte[32768], new byte[262144], new uint[0, 0], new uint[0, 0], []);
        return (new Draw(colors, tables), colors, tables);
    }
}
