using System.Numerics;
using Draw = HCDE.Client.VmSwTruecolorPostSpans1518Slice;
using Lighting = HCDE.Client.VmSwPalOpaqueSpans1510Slice;

namespace HCDE.Client.Tests;

public class VmSwTruecolorPostSpans1518SliceTests
{
    [Fact]
    public void FillLightsPaletteColorAndHonorsInclusiveSpanBounds()
    {
        uint[] pixels = [1, 2, 3, 4];
        Draw.Fill(pixels, 1, 2, new(128, 64, 32), 128u << 8);
        Assert.Equal(new uint[] { 1, 0xff402010, 0xff402010, 4 }, pixels);
    }

    [Fact]
    public void SimpleFogMultipliesChannelsAndSetsAlpha()
    {
        uint[] pixels = [1, 0x22804020, 3];
        Draw.DrawFogBoundary(pixels, 1, 1, 128u << 8, new(true, 255, default, default));
        Assert.Equal(new uint[] { 1, 0xff402010, 3 }, pixels);
    }

    [Fact]
    public void ComplexFogDesaturatesThenFadesThenTints()
    {
        uint[] pixels = [0x22804020, 0x22804020];
        Draw.DrawFogBoundary(pixels, 0, 1, 128u << 8, new(false, 256, new(20, 40, 60), new(128, 256, 0)));
        Assert.Equal(new uint[] { 0xff183b00, 0xff183b00 }, pixels);
    }

    [Fact]
    public void TiltedSimpleLightsLimitCombinedContributionAndPreserveAlpha()
    {
        var light = new Lighting.TiltedLight(0xffffff, new(1, 0, 1), -0.01f);
        var result = Draw.AddTiltedLights(0xff646464, 0x22c8140a, [light, light],
            new(0, 0, 1), -Vector3.UnitX);
        Assert.Equal(0x22ff786eu, result);
    }

    [Fact]
    public void TiltedPointLightBehindThePlaneDoesNotContribute()
    {
        var light = new Lighting.TiltedLight(0xffffff, new(1, 0, 1), 0.01f);
        var result = Draw.AddTiltedLights(0xff646464, 0x22c8140a, [light], new(0, 0, 1), -Vector3.UnitX);
        Assert.Equal(0x22c8140au, result);
    }
}
