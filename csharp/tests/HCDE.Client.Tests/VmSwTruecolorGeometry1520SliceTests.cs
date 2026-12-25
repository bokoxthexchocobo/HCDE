using System.Numerics;
using Draw = HCDE.Client.VmSwTruecolorGeometry1520Slice;
using Wall = HCDE.Client.VmSwWallTexcoords1485Slice;

namespace HCDE.Client.Tests;

public class VmSwTruecolorGeometry1520SliceTests
{
    [Fact]
    public void ParticleSamplesSelectedTextureColumnAndBlendsAtMidpoints()
    {
        var texture = new uint[3 * 64 * 64];
        texture[(2 * 64 + 1) * 64 + 16] = 128;
        texture[(2 * 64 + 1) * 64 + 48] = 64;
        uint[] output = [9, 0xff000080, 9, 0xff000080, 9];
        Draw.DrawParticle(new(1, 2, 2, 9, 0xff0000, 256, 1u << 16), output, texture);
        Assert.Equal(new uint[] { 9, 0xffff0000, 9, 0xff7f0040, 9 }, output);
    }

    [Fact]
    public void VoxelBlocksNormalizeVerticalCoordinatesAndDispatchEachColumn()
    {
        var columns = new List<Draw.VoxelColumn>();
        Draw.DrawVoxelBlocks([new(3, 4, 2, 5, 1 << 16, -(1 << 16), new byte[] { 1, 2, 3, 4 })], columns.Add);
        Assert.Equal(new[] { 3, 4 }, columns.Select(column => column.X));
        Assert.All(columns, column =>
        {
            Assert.Equal(4, column.Y);
            Assert.Equal(5, column.Count);
            Assert.Equal(1 << 28, column.V);
            Assert.Equal(-(1 << 28), column.VStep);
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, column.Source.ToArray());
        });
    }

    [Fact]
    public void MagnificationFilterWrapsTheLeftNeighborAndUsesHalfTexelWeight()
    {
        var host = new Recorder();
        Draw.DrawWallColumns(MakeWall(new(0, new(0, 0.25f, 1), default, default)) with
        {
            MagnificationFilter = true
        }, host);
        var result = Assert.Single(host.Columns);
        Assert.Equal(new uint[] { 12, 13, 14, 15 }, result.Source.ToArray());
        Assert.Equal(new uint[] { 0, 1, 2, 3 }, result.Source2.ToArray());
        Assert.Equal(8, result.FractionX);
        Assert.Equal(1u << 30, result.V);
        Assert.Equal(1, host.Clears);
    }

    [Fact]
    public void MinifiedColumnSelectsPackedMipAndKeepsFixedLightAndNormal()
    {
        var host = new Recorder();
        Draw.DrawWallColumns(MakeWall(new(0.5f, new(0.75f, 0, 1), new(0.25f, 0, 0), default)) with
        {
            Mipmapped = true, LodBias = 3, FixedLight = 7, DynamicLights = true
        }, host);
        var result = Assert.Single(host.Columns);
        Assert.Equal(new uint[] { 18, 19 }, result.Source.ToArray());
        Assert.True(result.Source2.IsEmpty);
        Assert.Equal(7, result.Light);
        Assert.Equal((0, 1, new Vector3(0.8f, -0.6f, 0)), Assert.Single(host.Lights));
    }

    private static Draw.Wall MakeWall(Wall.Coordinates coordinates) =>
        new(0, 1, new short[] { 1 }, new short[] { 3 }, Vector2.Zero, new(3, 4), 1.5f,
            coordinates, 2, 1, 3, null, false, 4, 4, Enumerable.Range(0, 21).Select(x => (uint)x).ToArray(),
            false, 0, false, false);

    private sealed class Recorder : Draw.WallHost
    {
        public List<Draw.WallColumn> Columns { get; } = [];
        public List<(int X, int Y, Vector3 Normal)> Lights { get; } = [];
        public int Clears { get; private set; }
        public void SetLights(int x, int y, Vector3 normal) => Lights.Add((x, y, normal));
        public void ClearLights() => Clears++;
        public void DrawColumn(Draw.WallColumn column) => Columns.Add(column);
    }
}
