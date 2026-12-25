using Draw = HCDE.Client.VmSwPalWallColumns1502Slice;

namespace HCDE.Client.Tests;

public class VmSwPalWallColumns1502SliceTests
{
    [Fact]
    public void NormalAndMaskedUseUnsignedSamplingAndRespectFramebufferPitch()
    {
        var (drawer, _, _) = Setup();
        var column = new Draw.Column(3, 1, 2, 4, unchecked((uint)-2), 1, 0, 0);
        byte[] pixels = [1, 0, 2];
        byte[] colormap = [12, 13, 14];
        byte[] dest = [9, 9, 9, 9, 9, 9];
        drawer.Draw(Draw.Mode.Normal, Draw.BlendMethod.Packed, column, dest, pixels, colormap, [], [], []);
        Assert.Equal(new byte[] { 9, 14, 9, 12, 9, 13 }, dest);
        dest[3] = 9;
        drawer.Draw(Draw.Mode.Masked, Draw.BlendMethod.Packed, column, dest, pixels, colormap, [], [], []);
        Assert.Equal(new byte[] { 9, 14, 9, 9, 9, 13 }, dest);
    }

    [Fact]
    public void PackedAddClampSaturatesCarryWherePlainAddWraps()
    {
        var (drawer, _, tables) = Setup();
        tables.Rgb32k[0] = 7;
        tables.Rgb32k[32767] = 31;
        var sourceBlend = new uint[256];
        var destinationBlend = new uint[256];
        sourceBlend[1] = 0x40000000;
        destinationBlend[2] = 0x00100400;
        var column = new Draw.Column(2, 0, 1, 0, 1, 0, 0, 0);
        byte[] destination = [2, 2];
        drawer.Draw(Draw.Mode.Add, Draw.BlendMethod.Packed, column, destination,
            [1, 0], [0, 1], [], sourceBlend, destinationBlend);
        Assert.Equal(new byte[] { 7, 2 }, destination);
        destination[0] = 2;
        drawer.Draw(Draw.Mode.AddClamp, Draw.BlendMethod.Packed, column, destination,
            [1, 0], [0, 1], [], sourceBlend, destinationBlend);
        Assert.Equal(new byte[] { 31, 2 }, destination);
    }

    [Fact]
    public void PaletteAddIgnoresDynamicLightAndClampUsesLitMaterial()
    {
        var (drawer, palette, tables) = Setup();
        palette[1] = new(100, 0, 0);
        palette[2] = new(20, 0, 0);
        palette[3] = new(70, 0, 0);
        palette[4] = new(119, 0, 0);
        tables.Rgb256k[(119 >> 2) << 12] = 4;
        tables.Rgb256k[(90 >> 2) << 12] = 10;
        tables.Rgb256k[(189 >> 2) << 12] = 11;
        Draw.Light[] lights = [new(0xff0000, 1, 0, 0, 0)];
        var column = new Draw.Column(1, 0, 1, 0, 0, 0, 0, 0);
        byte[] destination = [3];
        drawer.Draw(Draw.Mode.Add, Draw.BlendMethod.PaletteRgb, column, destination,
            [1], [0, 2], lights, [], []);
        Assert.Equal(10, destination[0]);
        destination[0] = 3;
        drawer.Draw(Draw.Mode.AddClamp, Draw.BlendMethod.PaletteRgb, column, destination,
            [1], [0, 2], lights, [], []);
        Assert.Equal(11, destination[0]);
        drawer.Draw(Draw.Mode.Normal, Draw.BlendMethod.Packed, column, destination,
            [1], [0, 2], lights, [], []);
        Assert.Equal(4, destination[0]);
    }

    [Fact]
    public void MaskedLightingUsesAccumulatedDepthAfterTransparentPixel()
    {
        if (!System.Runtime.Intrinsics.X86.Sse.IsSupported)
            return;
        var (drawer, palette, tables) = Setup();
        palette[1] = new(255, 0, 0);
        palette[2] = new(1, 0, 0);
        tables.Rgb256k[63 << 12] = 7;
        Draw.Light[] lights = [new(0xff0000, 1, 0, 5, 1)];
        byte[] destination = [9, 9];
        drawer.Draw(Draw.Mode.Masked, Draw.BlendMethod.Packed, new(2, 0, 1, 0, 1, 0, -1000, 1005),
            destination, [0, 1], [0, 2], lights, [], []);
        Assert.Equal(new byte[] { 9, 7 }, destination);
    }

    private static (Draw Drawer, VmPaletteEntry[] Palette, VmColorBlendTableSet Tables) Setup()
    {
        var palette = new VmPaletteEntry[256];
        var tables = new VmColorBlendTableSet(new byte[32768], new byte[262144], new uint[0, 0], new uint[0, 0], []);
        return (new Draw(palette, tables), palette, tables);
    }
}
