using Draw = HCDE.Client.VmSwPalSpriteColumns1505Slice;
using Wall = HCDE.Client.VmSwPalWallColumns1502Slice;
using Solid = HCDE.Client.VmSwPalSubtractColumns1504Slice.FillColumn;

namespace HCDE.Client.Tests;

public class VmSwPalSpriteColumns1505SliceTests
{
    [Fact]
    public void NormalColumnUsesSignedFixedPointSteppingAndMapsZero()
    {
        var (drawer, _, _) = Setup();
        byte[] output = [8, 8, 8, 8, 8, 8];
        drawer.DrawColumn(new(3, 1, 2, 2 << 16, -(1 << 16), 0, 0),
            output, [0, 1, 2], [15, 16, 17]);
        Assert.Equal(new byte[] { 8, 17, 8, 16, 8, 15 }, output);
    }

    [Fact]
    public void DynamicLightIsLimitedByExistingLightAndModulatedByMaterial()
    {
        var (drawer, palette, tables) = Setup();
        palette[1] = new(128, 64, 32);
        palette[2] = new(4, 8, 12);
        tables.Rgb256k[(9 << 12) | (6 << 6) | 5] = 71;
        byte[] output = [0];
        drawer.DrawColumn(new(1, 0, 1, 0, 0, 64 << 8, 0xff8080), output, [1], [0, 2]);
        Assert.Equal(71, output[0]);
        drawer.DrawColumn(new(1, 0, 1, 0, 0, 0, 0xff8080), output, [1], [0, 2]);
        Assert.Equal(2, output[0]);
    }

    [Fact]
    public void SolidFillWritesOnlyRequestedPixels()
    {
        byte[] output = [8, 8, 8, 8, 8, 8];
        Draw.FillColumn(3, 1, 2, 21, output);
        Draw.FillColumn(0, 99, 2, 22, output);
        Assert.Equal(new byte[] { 8, 21, 8, 21, 8, 21 }, output);
    }

    [Fact]
    public void PackedAddFillSaturatesOnlyWhenClampingIsSelected()
    {
        var (drawer, _, tables) = Setup();
        tables.Rgb32k[0] = 3;
        tables.Rgb32k[32767] = 77;
        var column = new Solid(1, 0, 1, 0x40000000, 0, 0);
        byte[] output = [1];
        uint[] blend = [0, 0x00100400];
        drawer.FillAddColumn(column, Wall.BlendMethod.Packed, false, output, blend);
        Assert.Equal(3, output[0]);
        output[0] = 1;
        drawer.FillAddColumn(column, Wall.BlendMethod.Packed, true, output, blend);
        Assert.Equal(77, output[0]);
    }

    [Fact]
    public void BothRgbFillModesUseFixedPointWeightsAndNativeGreenBlueOrder()
    {
        var (drawer, palette, tables) = Setup();
        palette[1] = new(20, 120, 40);
        tables.Rgb256k[(15 << 12) | (32 << 6) | 15] = 66;
        var column = new Solid(1, 0, 1, 0x502814, 32768, 65536);
        byte[] output = [1];
        drawer.FillAddColumn(column, Wall.BlendMethod.PaletteRgb, false, output, []);
        Assert.Equal(66, output[0]);
        output[0] = 1;
        drawer.FillAddColumn(column, Wall.BlendMethod.PaletteRgb, true, output, []);
        Assert.Equal(66, output[0]);
    }

    private static (Draw Drawer, VmPaletteEntry[] Palette, VmColorBlendTableSet Tables) Setup()
    {
        var colors = new VmPaletteEntry[256];
        var tables = new VmColorBlendTableSet(new byte[32768], new byte[262144], new uint[0, 0], new uint[0, 0], []);
        return (new Draw(colors, tables), colors, tables);
    }
}
