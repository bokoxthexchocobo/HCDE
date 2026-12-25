using Draw = HCDE.Client.VmSwPalAdditiveSpans1514Slice;
using Blend = HCDE.Client.VmSwPalWallColumns1502Slice.BlendMethod;

namespace HCDE.Client.Tests;

public class VmSwPalAdditiveSpans1514SliceTests
{
    [Fact]
    public void PackedAddSaturatesAndProcessesSourceIndexZero()
    {
        var (draw, _, tables) = Setup();
        tables.Rgb32k[32767] = 77;
        byte[] destination = [9, 2, 2, 9];
        draw.Draw(new(1, 2, uint.MaxValue, uint.MaxValue, 1, 1, 3, 5, 0, 0),
            destination, new byte[15], [1], [], Blend.Packed, default,
            [0, 0x40000000], [0, 0, 0x00100400]);
        Assert.Equal(new byte[] { 9, 77, 77, 9 }, destination);
    }

    [Fact]
    public void RgbAddUsesWeightedPaletteChannelsForTheWholeSpan()
    {
        var (draw, colors, tables) = Setup();
        colors[1] = new(120, 80, 40);
        colors[2] = new(40, 20, 80);
        tables.Rgb256k[(25 << 12) | (15 << 6) | 25] = 61;
        byte[] output = [2, 2];
        draw.Draw(new(0, 1, 0, 0, 1u << 26, 0, 64, 64, 0, 0),
            output, new byte[4096], [1], [], Blend.PaletteRgb, new(32768, 65536), [], []);
        Assert.Equal(new byte[] { 61, 61 }, output);
    }

    [Fact]
    public void PackedAddUsesDynamicallyLitPaletteEntryBeforeBlendLookup()
    {
        var (draw, colors, tables) = Setup();
        colors[1] = new(100, 0, 0);
        colors[2] = new(20, 0, 0);
        tables.Rgb256k[(119 >> 2) << 12] = 5;
        tables.Rgb32k[8448] = 42;
        byte[] output = [3];
        draw.Draw(new(0, 0, 0, 0, 0, 0, 1, 1, 0, 0), output, [1], [0, 2],
            [new(0xff0000, 1, 0, 0, 0)], Blend.Packed, default, [0, 0, 0, 0, 0, 0x10000000],
            [0, 0, 0, 0x100]);
        Assert.Equal(42, output[0]);
    }

    [Fact]
    public void SolidFillUsesInclusiveBoundsAndAllowsEmptyRanges()
    {
        byte[] output = [1, 2, 3, 4, 5];
        Draw.Fill(output, 1, 3, 9);
        Draw.Fill(output, 5, 4, 7);
        Assert.Equal(new byte[] { 1, 9, 9, 9, 5 }, output);
    }

    private static (Draw Drawer, VmPaletteEntry[] Palette, VmColorBlendTableSet Tables) Setup()
    {
        var colors = new VmPaletteEntry[256];
        var tables = new VmColorBlendTableSet(new byte[32768], new byte[262144], new uint[0, 0], new uint[0, 0], []);
        return (new Draw(colors, tables), colors, tables);
    }
}
