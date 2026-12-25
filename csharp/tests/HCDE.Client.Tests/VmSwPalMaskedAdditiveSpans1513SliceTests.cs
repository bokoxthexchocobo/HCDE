using Draw = HCDE.Client.VmSwPalMaskedAdditiveSpans1513Slice;
using Blend = HCDE.Client.VmSwPalWallColumns1502Slice.BlendMethod;

namespace HCDE.Client.Tests;

public class VmSwPalMaskedAdditiveSpans1513SliceTests
{
    [Theory]
    [InlineData(64, 64)]
    [InlineData(3, 5)]
    public void PackedAdditionSaturatesAfterWrappingAndSkipsSourceZero(int width, int height)
    {
        var (draw, _, tables) = Setup();
        var texture = new byte[width * height];
        texture[0] = 1;
        tables.Rgb32k[32767] = 77;
        byte[] output = [9, 2, 2, 9];
        draw.Draw(new(1, 2, uint.MaxValue, uint.MaxValue, 1, 1, width, height, 0, 0),
            output, texture, [255, 1], [], Blend.Packed, default,
            [0, 0x40000000], [0, 0, 0x00100400]);
        Assert.Equal(new byte[] { 9, 2, 77, 9 }, output);
    }

    [Fact]
    public void RgbAdditionAppliesBothWeightsAndLeavesMaskedDestinationUnchanged()
    {
        var (draw, colors, tables) = Setup();
        colors[1] = new(120, 80, 40);
        colors[2] = new(40, 20, 80);
        tables.Rgb256k[(25 << 12) | (15 << 6) | 25] = 61;
        byte[] output = [2, 2];
        draw.Draw(new(0, 1, 0, 0, 1u << 31, 0, 2, 1, 0, 0), output,
            [0, 1], [255, 1], [], Blend.PaletteRgb, new(32768, 65536), [], []);
        Assert.Equal(new byte[] { 2, 61 }, output);
    }

    [Fact]
    public void MaskedAddUsesLightingAtTheCurrentTexelRatherThanLastVisibleTexel()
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
