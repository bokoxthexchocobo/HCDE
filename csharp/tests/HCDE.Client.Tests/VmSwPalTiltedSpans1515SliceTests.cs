using System.Numerics;
using Draw = HCDE.Client.VmSwPalTiltedSpans1515Slice;
using Lighting = HCDE.Client.VmSwPalOpaqueSpans1510Slice;

namespace HCDE.Client.Tests;

public class VmSwPalTiltedSpans1515SliceTests
{
    [Fact]
    public void FullBlockAndSinglePixelTailUseNativeCoordinateOffsetRules()
    {
        var (drawer, _, _) = Setup();
        var projection = new Draw.Projection(Vector3.UnitZ, new(1 << 28, 0, 0), default, 1, 0, 1 << 30, 0);
        byte[] output = new byte[18];
        drawer.Draw(new(1, 17, 0, 2, 0, false, 0, 0), projection, output,
            [0, 1, 2, 3], [10, 11, 12, 13], [], [], default);
        Assert.Equal(0, output[0]);
        Assert.Equal(new byte[] { 11, 11, 11, 11, 12, 12, 12, 12, 13, 13, 13, 13, 10, 10, 10, 10, 10 },
            output[1..]);
    }

    [Fact]
    public void PlaneLightingInterpolatesInclusiveRowsAndAppliesTheVisibilityCap()
    {
        Span<byte> rows = stackalloc byte[4];
        Draw.CalculateLighting(rows, 1, 4, 10 << 16);
        Assert.Equal(new byte[] { 9, 8, 7, 6 }, rows.ToArray());
        Draw.CalculateLighting(rows, 100, 900, 30 << 16);
        Assert.Equal(new byte[] { 6, 6, 6, 6 }, rows.ToArray());
    }

    [Fact]
    public void RemainderBlockUsesInterpolatedPlaneColormapForEachPixel()
    {
        var (drawer, _, _) = Setup();
        var projection = new Draw.Projection(new(1, 0, 1), default, default, 0, 0, 0, 0);
        var maps = new byte[32 * 256];
        for (var row = 0; row < 32; row++)
            maps[row * 256 + 1] = (byte)row;
        byte[] result = new byte[3];
        drawer.Draw(new(0, 2, 0, 0, 0, true, 8 << 16, 1), projection, result,
            [1], [], maps, [], default);
        Assert.Equal(new byte[] { 7, 6, 5 }, result);
    }

    [Fact]
    public void TiltedSpanPassesTheScreenLightPositionToTheLightingPort()
    {
        var (drawer, palette, tables) = Setup();
        palette[1] = new(100, 0, 0);
        palette[2] = new(20, 0, 0);
        tables.Rgb256k[(119 >> 2) << 12] = 99;
        var projection = new Draw.Projection(Vector3.UnitZ, default, default, 0, 0, 0, 0);
        byte[] result = new byte[1];
        drawer.Draw(new(0, 0, 0, 0, 0, false, 0, 0), projection, result, [1], [0, 2], [],
            [new(0xff0000, new(1, 0, 1), -0.01f)], new(new(0, 0, 1), default, Vector3.UnitX));
        Assert.Equal(99, result[0]);
    }

    private static (Draw Drawer, VmPaletteEntry[] Palette, VmColorBlendTableSet Tables) Setup()
    {
        var colors = new VmPaletteEntry[256];
        var tables = new VmColorBlendTableSet(new byte[32768], new byte[262144], new uint[0, 0], new uint[0, 0], []);
        return (new Draw(new Lighting(colors, tables)), colors, tables);
    }
}
