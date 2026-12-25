using Draw = HCDE.Client.VmSwPalSubtractColumns1504Slice;
using Wall = HCDE.Client.VmSwPalWallColumns1502Slice;

namespace HCDE.Client.Tests;

public class VmSwPalSubtractColumns1504SliceTests
{
    [Fact]
    public void PackedWallModesUseOppositeOperandsAndLeaveTransparentPixelsAlone()
    {
        var (drawer, _, tables) = Setup();
        tables.Rgb32k[7424] = 44;
        tables.Rgb32k[0] = 45;
        uint[] sourceBlend = [0, 0x10000200];
        uint[] destinationBlend = [0, 0, 0x02000100];
        var column = new Wall.Column(2, 0, 2, 0, 1, 0, 0, 0);
        byte[] output = [2, 9, 2];
        drawer.DrawWall(Draw.Operation.Subtract, Wall.BlendMethod.Packed, column, output, [1, 0],
            [0, 1], [], sourceBlend, destinationBlend);
        Assert.Equal(new byte[] { 44, 9, 2 }, output);
        output[0] = 2;
        drawer.DrawWall(Draw.Operation.ReverseSubtract, Wall.BlendMethod.Packed, column, output, [1, 0],
            [0, 1], [], sourceBlend, destinationBlend);
        Assert.Equal(new byte[] { 45, 9, 2 }, output);
    }

    [Fact]
    public void PaletteWallSubtractUsesLitForegroundAndNativeRgbOperandOrder()
    {
        var (drawer, palette, tables) = Setup();
        palette[1] = new(100, 0, 0);
        palette[2] = new(20, 0, 0);
        palette[3] = new(50, 80, 0);
        palette[4] = new(119, 0, 0);
        tables.Rgb256k[(119 >> 2) << 12] = 4;
        tables.Rgb256k[20 << 6] = 74;
        tables.Rgb256k[17 << 12] = 75;
        Wall.Light[] lights = [new(0xff0000, 1, 0, 0, 0)];
        var column = new Wall.Column(1, 0, 1, 0, 0, 0, 0, 0);
        byte[] output = [3];
        drawer.DrawWall(Draw.Operation.Subtract, Wall.BlendMethod.PaletteRgb, column, output,
            [1], [0, 2], lights, [], []);
        Assert.Equal(74, output[0]);
        output[0] = 3;
        drawer.DrawWall(Draw.Operation.ReverseSubtract, Wall.BlendMethod.PaletteRgb, column, output,
            [1], [0, 2], lights, [], []);
        Assert.Equal(75, output[0]);
    }

    [Fact]
    public void PackedFillUsesPreparedSourceWithoutAddingWallCarryBits()
    {
        var (drawer, _, tables) = Setup();
        tables.Rgb32k[7168] = 11;
        tables.Rgb32k[25600] = 12;
        var column = new Draw.FillColumn(1, 0, 1, 0x50100200, 0, 0);
        byte[] output = [1];
        uint[] destinationBlend = [0, 0x02000100];
        drawer.Fill(Draw.Operation.Subtract, Wall.BlendMethod.Packed, column, output, destinationBlend);
        Assert.Equal(11, output[0]);
        output[0] = 1;
        drawer.Fill(Draw.Operation.ReverseSubtract, Wall.BlendMethod.Packed, column, output, destinationBlend);
        Assert.Equal(12, output[0]);
    }

    [Fact]
    public void RgbFillAppliesBothAlphaWeightsAndNativeGreenBlueLayout()
    {
        var (drawer, palette, tables) = Setup();
        palette[1] = new(20, 120, 40);
        tables.Rgb256k[(27 << 6) | 5] = 88;
        tables.Rgb256k[5 << 12] = 89;
        var column = new Draw.FillColumn(2, 1, 2, 0x502814, 32768, 65536);
        byte[] output = [9, 1, 9, 1];
        drawer.Fill(Draw.Operation.Subtract, Wall.BlendMethod.PaletteRgb, column, output, []);
        Assert.Equal(new byte[] { 9, 88, 9, 88 }, output);
        output[1] = output[3] = 1;
        drawer.Fill(Draw.Operation.ReverseSubtract, Wall.BlendMethod.PaletteRgb, column, output, []);
        Assert.Equal(new byte[] { 9, 89, 9, 89 }, output);
    }

    private static (Draw Drawer, VmPaletteEntry[] Palette, VmColorBlendTableSet Tables) Setup()
    {
        var colors = new VmPaletteEntry[256];
        var tables = new VmColorBlendTableSet(new byte[32768], new byte[262144], new uint[0, 0], new uint[0, 0], []);
        return (new Draw(colors, tables), colors, tables);
    }
}
