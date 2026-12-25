using Fuzz = HCDE.Client.VmSwPalFuzz1509Slice;

namespace HCDE.Client.Tests;

public class VmSwPalFuzz1509SliceTests
{
    [Theory]
    [InlineData(200, 12, 13, 11)]
    [InlineData(100, 12, 11, 13)]
    public void ScaledFuzzUsesHeightAdjustedXPhaseAndFixedPointStep(int height, byte first, byte second, byte third)
    {
        var map = ColorMaps();
        byte[] screen = [10, 10, 10, 10, 10, 10, 10, 10];
        Fuzz.DrawScaled(new(0, 2, 1, 0, 3, height, 2), screen, [1, 2, 3], [0, 1], map);
        Assert.Equal(new byte[] { 10, 10, 10, first, 10, second, 10, third }, screen);
    }

    [Fact]
    public void UnscaledFuzzClipsToViewAndWrapsThePatternFromSharedPosition()
    {
        byte[] screen = [10, 10, 10, 10, 10, 10];
        Fuzz.DrawUnscaled(new(0, 1, 0, -2, 8, 4, 2), screen, [1, 2, 3], ColorMaps());
        Assert.Equal(new byte[] { 10, 13, 11, 12, 13, 10 }, screen);
    }

    [Fact]
    public void ClassicFuzzReadsAdjacentPixelsInFramebufferOrderAndUsesShadeSix()
    {
        byte[] screen = [10, 20, 30, 40, 50];
        Fuzz.DrawClassic(new(0, 1, 0, 0, 3, 3, 0), screen, [-1, 1], ColorMaps());
        Assert.Equal(new byte[] { 10, 16, 46, 52, 50 }, screen);
    }

    [Fact]
    public void FogBoundaryRemapsAnInclusiveRangeWithoutTouchingAdjacentPixels()
    {
        byte[] screen = [1, 2, 3, 4, 5, 6];
        Fuzz.DrawFogBoundary(screen, 1, 1, 3, ColorMaps().AsSpan(2 * 256, 256));
        Assert.Equal(new byte[] { 1, 2, 5, 6, 7, 6 }, screen);
    }

    private static byte[] ColorMaps()
    {
        var map = new byte[7 * 256];
        for (var row = 0; row < 7; row++)
        for (var color = 0; color < 256; color++)
            map[row * 256 + color] = unchecked((byte)(color + row));
        return map;
    }
}
