using Buffer = HCDE.Client.VmSwVoxelCoverage1492Slice;

namespace HCDE.Client.Tests;

public class VmSwVoxelCoverage1492SliceTests
{
    [Fact]
    public void SpansMergeAcrossTouchingAndOverlappingRangesWithoutAffectingOtherColumns()
    {
        var coverage = new Buffer.CoverageBuffer(2);
        coverage.InsertSpan(0, 10, 14);
        coverage.InsertSpan(0, 20, 25);
        coverage.InsertSpan(0, 0, 5);
        coverage.InsertSpan(1, 10, 14);
        coverage.InsertSpan(0, 4, 21);
        coverage.InsertSpan(0, 8, 9);
        coverage.InsertSpan(0, 30, 31);
        Assert.Equal(new Buffer.Span[] { new(0, 25), new(30, 31) }, coverage.GetSpans(0));
        Assert.Equal(new Buffer.Span[] { new(10, 14) }, coverage.GetSpans(1));
    }

    [Fact]
    public void SpanStorageGrowsAndReusesNodesAfterMergeAndClear()
    {
        var coverage = new Buffer.CoverageBuffer(1);
        for (var index = 39; index >= 0; index--)
            coverage.InsertSpan(0, index * 2, index * 2 + 1);
        Assert.Equal(40, coverage.GetSpans(0).Count());
        coverage.InsertSpan(0, 1, 78);
        Assert.Equal(new Buffer.Span[] { new(0, 79) }, coverage.GetSpans(0));
        coverage.InsertSpan(0, 100, 101);
        Assert.Equal(new Buffer.Span[] { new(0, 79), new(100, 101) }, coverage.GetSpans(0));
        coverage.Clear();
        Assert.Empty(coverage.GetSpans(0));
        coverage.InsertSpan(0, -5, 0);
        Assert.Equal(new Buffer.Span[] { new(-5, 0) }, coverage.GetSpans(0));
    }

    [Fact]
    public void OffscreenBufferClearsCoverageAndTracksActualColorAllocation()
    {
        var buffer = new Buffer();
        buffer.CheckOffscreenBuffer(5, 3, spansOnly: true);
        var coverage = Assert.IsType<Buffer.CoverageBuffer>(buffer.Coverage);
        Assert.Null(buffer.ColorBuffer);
        coverage.InsertSpan(2, 1, 3);

        buffer.CheckOffscreenBuffer(5, 3, spansOnly: false);
        var color = Assert.IsType<byte[]>(buffer.ColorBuffer);
        Assert.Equal(60, color.Length);
        Assert.Same(coverage, buffer.Coverage);
        Assert.Empty(coverage.GetSpans(2));
        buffer.CheckOffscreenBuffer(5, 3, spansOnly: false);
        Assert.Same(color, buffer.ColorBuffer);

        buffer.CheckOffscreenBuffer(5, 7, spansOnly: true);
        Assert.Same(color, buffer.ColorBuffer);
        buffer.CheckOffscreenBuffer(5, 7, spansOnly: false);
        Assert.Equal(140, buffer.ColorBuffer!.Length);
        buffer.CheckOffscreenBuffer(6, 7, spansOnly: true);
        Assert.NotSame(coverage, buffer.Coverage);
        Assert.Null(buffer.ColorBuffer);

        buffer.Deinitialize();
        Assert.Null(buffer.Coverage);
        Assert.Null(buffer.ColorBuffer);
        Assert.Equal((0, 0), (buffer.Width, buffer.Height));
    }
}
