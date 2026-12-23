using static HCDE.MapLoader.VmPortalCoverage1401Slice;

namespace HCDE.MapLoader.Tests;

public class VmPortalCoverage1401SliceTests
{
    [Fact]
    public void Build_HandlesTranslatedAndReversedPartitions()
    {
        var root = new Partition(17 * 65536, -11 * 65536, 0, -128 * 65536,
            new Subsector(8), new Subsector(9));
        Assert.Equal(new[] { 8 }, BuildPortalCoverage(root, Square(0, 0, 4), 0, 0));
        Assert.Equal(new[] { 9 }, BuildPortalCoverage(root, Square(40, 0, 4), 0, 0));
        Assert.Equal(new[] { 8, 9 }, BuildPortalCoverage(root, Square(17, -11, 32), 0, 0));
        Assert.True(GetIntersection(new(0, -65536), new(40 * 65536, -65536), root, out var hit));
        Assert.Equal(new Vertex(17 * 65536, -65536), hit);
        Assert.Equal(65536, PartitionDistance(new(18 * 65536, 0), root));
    }

    [Fact]
    public void Build_MatchesExtractedNativeReferenceAcross968Polygons()
    {
        var rows = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "portal-coverage1401-native.txt"));
        Assert.Equal(968, rows.Length);
        foreach (var row in rows)
        {
            var values = row.Split(' ');
            var x = double.Parse(values[1], System.Globalization.CultureInfo.InvariantCulture);
            var y = double.Parse(values[2], System.Globalization.CultureInfo.InvariantCulture);
            var radius = double.Parse(values[3], System.Globalization.CultureInfo.InvariantCulture);
            var expected = values.Skip(4).Select(int.Parse).ToArray();
            var root = values[0] == "0" ? Quadrants() : new Partition(0, 0, 79 * 65536, 83 * 65536,
                Horizontal(new Subsector(0), new Subsector(1)), Horizontal(new Subsector(2), new Subsector(3)));
            Assert.Equal(expected, BuildPortalCoverage(root, Square(x, y, radius),
                0.00000762939453125, -0.00000762939453125));
        }
    }

    private static Partition Horizontal(Tree front, Tree back) => new(0, 0, 128 * 65536, 0, front, back);
    private static Tree Quadrants() => new Partition(0, 0, 0, 128 * 65536,
        Horizontal(new Subsector(0), new Subsector(1)), Horizontal(new Subsector(2), new Subsector(3)));
    private static (double X, double Y)[] Square(double x, double y, double radius) =>
        [(x - radius, y - radius), (x + radius, y - radius), (x + radius, y + radius), (x - radius, y + radius)];

    [Theory]
    [InlineData(0, 0, 32, new[] { 0, 1, 2, 3 })]
    [InlineData(40, 40, 8, new[] { 1 })]
    [InlineData(-40, -40, 8, new[] { 2 })]
    [InlineData(40, 0, 8, new[] { 0, 1 })]
    public void Build_TraversesClippedPolygonsInNativeFrontBackOrder(double x, double y, double radius, int[] expected)
    {
        Assert.Equal(expected, BuildPortalCoverage(Quadrants(), Square(x, y, radius), 0, 0));
    }

    [Fact]
    public void Build_AppliesDisplacementBeforeFixedConversion()
    {
        Assert.Equal(new[] { 3 }, BuildPortalCoverage(Quadrants(), Square(40, 40, 8), -80, 0));
        Assert.Equal(new[] { 7 }, BuildPortalCoverage(new Subsector(7), Square(0, 0, 1), 0, 0));
    }

    [Fact]
    public void Intersection_HandlesParallelOutsideEndpointsAndHalfUpRounding()
    {
        var node = Horizontal(new Subsector(0), new Subsector(1));
        Assert.False(GetIntersection(new(0, 1), new(9, 1), node, out _));
        Assert.False(GetIntersection(new(0, 1), new(9, 2), node, out _));
        Assert.True(GetIntersection(new(0, -1), new(1, 1), node, out var positive));
        Assert.Equal(new Vertex(1, 0), positive);
        Assert.True(GetIntersection(new(-1, -1), new(0, 1), node, out var negative));
        Assert.Equal(new Vertex(0, 0), negative);
        Assert.True(GetIntersection(new(5, 0), new(5, 10), node, out var endpoint));
        Assert.Equal(new Vertex(5, 0), endpoint);
    }

    [Fact]
    public void Collect_NearPartitionUsesOriginalPolygonCenter()
    {
        var node = Horizontal(new Subsector(0), new Subsector(1));
        Assert.Equal(6, PartitionDistance(new(0, 6), node));
        var result = new List<int>();
        CollectNode(node, new Vertex[] { new(0, -6), new(65536, -6), new(65536, 6), new(0, 6) },
            new Vertex(0, 65536), result);
        Assert.Equal(new[] { 1 }, result);
    }

    [Fact]
    public void PointOnSide_PreservesShiftedFixedPointDeadBand()
    {
        var node = new Partition(0, 0, 65536, 0, new Subsector(0), new Subsector(1));
        Assert.Equal(0, PointOnSide(new(0, 65535), node));
        Assert.Equal(1, PointOnSide(new(0, 65536), node));
        Assert.Equal(0, PointOnSide(new(0, -65536), node));
    }

    [Fact]
    public void Collect_PreservesRepeatedLeafIndicesAndHasNoSharedScratchState()
    {
        var root = Horizontal(new Subsector(7), new Subsector(7));
        Parallel.For(0, 64, _ => Assert.Equal(new[] { 7, 7 }, BuildPortalCoverage(root, Square(0, 0, 32), 0, 0)));
    }

    [Fact]
    public void Build_RejectsInvalidGeometryExplicitly()
    {
        Assert.Throws<ArgumentException>(() => BuildPortalCoverage(new Subsector(0), [], 0, 0));
        Assert.Throws<ArgumentException>(() => new Partition(0, 0, 0, 0, new Subsector(0), new Subsector(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => BuildPortalCoverage(Quadrants(), Square(0, 0, 1), double.NaN, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => BuildPortalCoverage(Quadrants(), Square(0, 0, 1), 32768, 0));
    }
}
