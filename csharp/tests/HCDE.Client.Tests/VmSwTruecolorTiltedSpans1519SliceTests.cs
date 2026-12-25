using System.Numerics;
using Draw = HCDE.Client.VmSwTruecolorTiltedSpans1519Slice;
using Lighting = HCDE.Client.VmSwPalOpaqueSpans1510Slice;
using Projection = HCDE.Client.VmSwPalTiltedSpans1515Slice.Projection;
using Shade = HCDE.Client.VmSwTruecolorPostSpans1518Slice;

namespace HCDE.Client.Tests;

public class VmSwTruecolorTiltedSpans1519SliceTests
{
    private static readonly Shade.Fog Simple = new(true, 0, default, default);

    [Fact]
    public void FullBlockAndTailUseOffsetsAndWrapColumnMajorSource()
    {
        var projection = new Projection(Vector3.UnitZ, new(1 << 28, 0, 0), default, 1, 0, 1 << 30, 0);
        uint[] output = new uint[18];
        Draw.Draw(new(1, 17, 0, 2, 0, 0, false, 0, 0, Simple), projection,
            output, [1, 2, 3, 4], [], default);
        Assert.Equal(0u, output[0]);
        Assert.Equal(new uint[] { 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 1, 1, 1, 1, 2 }
            .Select(color => color | 0xff000000u), output[1..]);
    }

    [Fact]
    public void PlaneShadeInterpolatesFromTheEndBeyondTheLastPixel()
    {
        var projection = new Projection(new(1, 0, 1), default, default, 0, 0, 0, 0);
        uint[] output = new uint[2];
        Draw.Draw(new(0, 1, 0, 0, 0, 0, true, 9 << 16, 1, Simple), projection,
            output, [0x22800000], [], default);
        Assert.Equal(new uint[] { 0xff600000, 0xff640000 }, output);
    }

    [Fact]
    public void ComplexShadePreservesTextureAlphaAndUsesFogConstants()
    {
        var projection = new Projection(Vector3.UnitZ, default, default, 0, 0, 0, 0);
        var fog = new Shade.Fog(false, 256, new(20, 40, 60), new(128, 256, 0));
        uint[] output = new uint[1];
        Draw.Draw(new(0, 0, 0, 0, 0, 128 << 8, false, 0, 0, fog), projection,
            output, [0x22804020], [], default);
        Assert.Equal(0x22183b00u, output[0]);
    }

    [Fact]
    public void DynamicLightReceivesOriginalTextureAndPerPixelViewPosition()
    {
        var projection = new Projection(Vector3.UnitZ, default, default, 0, 0, 0, 0);
        var geometry = new HCDE.Client.VmSwPalTiltedSpans1515Slice.LightGeometry(
            new(0, 0, 1), new(999, 0, 0), Vector3.UnitX);
        Lighting.TiltedLight[] lights = [new(0xff0000, new(1000, 0, 1), -2)];
        uint[] output = new uint[2];
        Draw.Draw(new(0, 1, 0, 0, 0, 128 << 8, false, 0, 0, Simple), projection,
            output, [0xff640000], lights, geometry);
        Assert.Equal(0xff320000u, output[0]);
        if (System.Runtime.Intrinsics.X86.Sse.IsSupported)
            Assert.Equal(0xff940000u, output[1]);
    }
}
