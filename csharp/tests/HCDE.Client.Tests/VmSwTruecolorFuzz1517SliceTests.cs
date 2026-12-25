using Draw = HCDE.Client.VmSwTruecolorFuzz1517Slice;

namespace HCDE.Client.Tests;

public class VmSwTruecolorFuzz1517SliceTests
{
    private const uint Pixel = 0x22804020;

    [Theory]
    [InlineData(200, 0xff402010u, 0xff201008u)]
    [InlineData(100, 0xff402010u, 0xff804020u)]
    public void ScaledFuzzUsesViewHeightAndXPhaseWithOpaqueOutput(int height, uint first, uint second)
    {
        uint[] output = [Pixel, Pixel, Pixel, Pixel, Pixel, Pixel];
        Draw.DrawScaled(new(0, 2, 1, 0, 2, height, 2), output, [0, 16, 24], [0, 1]);
        Assert.Equal(new[] { Pixel, Pixel, Pixel, first, Pixel, second }, output);
    }

    [Fact]
    public void UnscaledFuzzClipsRowsAndWrapsShadeOffsetsFromTheSuppliedPhase()
    {
        uint[] output = [Pixel, Pixel, Pixel, Pixel, Pixel, Pixel];
        Draw.DrawUnscaled(new(0, 1, 0, -4, 9, 4, 2), output, [0, 16, 24]);
        Assert.Equal(new[] { Pixel, 0xff201008u, 0xff804020u, 0xff402010u, 0xff201008u, Pixel }, output);
    }

    [Fact]
    public void ClassicFuzzUsesLiveNeighborReadsAndThreeQuarterBrightness()
    {
        uint[] output = [0x00101010, 0x00202020, 0x00303030, 0x00404040, 0x00505050];
        Draw.DrawClassic(new(0, 1, 0, 0, 3, 3, 0), output, [-1, 1]);
        Assert.Equal(new uint[] { 0x00101010, 0xff0c0c0c, 0xff303030, 0xff242424, 0x00505050 }, output);
    }

    [Fact]
    public void EmptyClippedRangeRequiresNoPatternOrFramebuffer()
    {
        Draw.DrawScaled(new(0, 1, 0, 5, 8, 4, 0), [], [], []);
        Draw.DrawUnscaled(new(0, 1, 0, 5, 8, 4, 0), [], []);
        Draw.DrawClassic(new(0, 1, 0, 5, 8, 4, 0), [], []);
    }
}
