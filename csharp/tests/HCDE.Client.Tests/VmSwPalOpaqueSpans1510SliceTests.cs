using System.Numerics;
using Draw = HCDE.Client.VmSwPalOpaqueSpans1510Slice;

namespace HCDE.Client.Tests;

public class VmSwPalOpaqueSpans1510SliceTests
{
    [Theory]
    [InlineData(64, 64)]
    [InlineData(3, 5)]
    public void SpanSamplesColumnMajorTextureAndWrapsBothAxes(int width, int height)
    {
        var (draw, _, _) = Setup();
        var texture = new byte[width * height];
        texture[(width - 1) * height + height - 1] = 1;
        texture[0] = 2;
        byte[] destination = [9, 9, 9, 9];
        draw.DrawSpan(new(1, 2, uint.MaxValue, uint.MaxValue, 1, 1, width, height, 0, 0),
            destination, texture, [0, 41, 42], []);
        Assert.Equal(new byte[] { 9, 41, 42, 9 }, destination);
    }

    [Fact]
    public void SpanLightingUsesMaterialColorAndViewPositionStep()
    {
        if (!System.Runtime.Intrinsics.X86.Sse.IsSupported)
            return;
        var (draw, palette, tables) = Setup();
        palette[1] = new(100, 0, 0);
        palette[2] = new(20, 0, 0);
        tables.Rgb256k[(119 >> 2) << 12] = 55;
        byte[] destination = [9, 9];
        draw.DrawSpan(new(0, 1, 0, 0, 0, 0, 1, 1, 0, 999), destination, [1], [0, 2],
            [new(0xff0000, 1000, 1, 0, 1)]);
        Assert.Equal(new byte[] { 2, 55 }, destination);
    }

    [Fact]
    public void TiltedLightingTransformsPositionAndDistinguishesPointAndSimpleLight()
    {
        var (draw, palette, tables) = Setup();
        palette[1] = new(100, 0, 0);
        palette[2] = new(20, 0, 0);
        var coordinate = new Vector3(4, 0, 2);
        var light = new Vector3(3, 0, 0.5f);
        var radius = System.Runtime.Intrinsics.X86.Sse.IsSupported ? 1f : 0.01f;
        tables.Rgb256k[(119 >> 2) << 12] = 64;
        Assert.Equal(64, draw.AddLightsTilted([new(0xff0000, light, -radius)], coordinate, -Vector3.UnitX, 2, 1));
        Assert.Equal(2, draw.AddLightsTilted([new(0xff0000, light, radius)], coordinate, -Vector3.UnitX, 2, 1));
    }

    [Fact]
    public void TiltedLightOutsideRadiusKeepsTheExistingPaletteIndex()
    {
        var (draw, _, _) = Setup();
        var light = new Draw.TiltedLight(0xffffff, new(1000, 0, 1), -16);
        Assert.Equal(19, draw.AddLightsTilted([light], new(0, 0, 1), Vector3.UnitX, 19, 1));
    }

    private static (Draw Drawer, VmPaletteEntry[] Palette, VmColorBlendTableSet Tables) Setup()
    {
        var colors = new VmPaletteEntry[256];
        var tables = new VmColorBlendTableSet(new byte[32768], new byte[262144], new uint[0, 0], new uint[0, 0], []);
        return (new Draw(colors, tables), colors, tables);
    }
}
