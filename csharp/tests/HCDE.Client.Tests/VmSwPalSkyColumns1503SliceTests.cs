using Draw = HCDE.Client.VmSwPalSkyColumns1503Slice;

namespace HCDE.Client.Tests;

public class VmSwPalSkyColumns1503SliceTests
{
    [Fact]
    public void SingleSkyKeepsZeroAndWrapsAt24FractionBits()
    {
        var (drawer, _, _) = Setup();
        byte[] destination = [9, 9, 9, 9, 9, 9];
        var column = new Draw.Column(3, 1, 2, -(1 << 22), 1 << 22, false, default, default);
        drawer.DrawSingle(column, destination, [0, 2, 3, 4]);
        Assert.Equal(new byte[] { 9, 4, 9, 0, 9, 2 }, destination);
    }

    [Fact]
    public void DoubleSkySamplesShorterBackColumnOnlyForTransparentFrontPixels()
    {
        var (drawer, _, _) = Setup();
        byte[] destination = new byte[4];
        var column = new Draw.Column(4, 0, 1, 0, 1 << 22, false, default, default);
        drawer.DrawDouble(column, destination, [0, 12, 0, 0], [20, 21]);
        Assert.Equal(new byte[] { 20, 12, 21, 21 }, destination);
    }

    [Fact]
    public void SingleSkyUsesDistinctSolidAndFadeQuantizationAndPreservesTexturedCenter()
    {
        var (drawer, palette, tables) = Setup();
        palette[2] = new(128, 0, 0);
        var top = new VmPaletteEntry(0, 0, 128);
        var bottom = new VmPaletteEntry(0, 128, 0);
        tables.Rgb32k[16] = 30;
        tables.Rgb32k[16 << 5] = 31;
        tables.Rgb256k[32] = 40;
        tables.Rgb256k[(16 << 12) | 16] = 41;
        tables.Rgb256k[32 << 12] = 42;
        tables.Rgb256k[(16 << 12) | (16 << 6)] = 43;
        var destination = new byte[19];
        var column = new Draw.Column(destination.Length, 0, 1, -(1 << 21), 1 << 21, true, top, bottom);
        drawer.DrawSingle(column, destination, [2]);
        Assert.Equal(new byte[] { 30, 40, 41 }, destination[..3]);
        Assert.All(destination[3..15], pixel => Assert.Equal(2, pixel));
        Assert.Equal(new byte[] { 42, 43, 31, 31 }, destination[15..]);
    }

    [Fact]
    public void DoubleSkyFadesUsingBackPaletteColorForAStationaryTransparentSample()
    {
        var (drawer, palette, tables) = Setup();
        palette[3] = new(128, 0, 0);
        tables.Rgb256k[(16 << 12) | 16] = 55;
        var destination = new byte[3];
        drawer.DrawDouble(new(3, 0, 1, 1 << 21, 0, true, new(0, 0, 128), default),
            destination, [0], [3]);
        Assert.Equal(new byte[] { 55, 55, 55 }, destination);
    }

    private static (Draw Drawer, VmPaletteEntry[] Palette, VmColorBlendTableSet Tables) Setup()
    {
        var colors = new VmPaletteEntry[256];
        var tables = new VmColorBlendTableSet(new byte[32768], new byte[262144], new uint[0, 0], new uint[0, 0], []);
        return (new Draw(colors, tables), colors, tables);
    }
}
