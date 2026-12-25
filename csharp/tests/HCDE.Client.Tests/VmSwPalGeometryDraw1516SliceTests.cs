using System.Numerics;
using Draw = HCDE.Client.VmSwPalGeometryDraw1516Slice;

namespace HCDE.Client.Tests;

public class VmSwPalGeometryDraw1516SliceTests
{
    [Fact]
    public void ParticleColumnUsesClampedStyleAndMidpointVerticalAlphaSamples()
    {
        var colors = new VmPaletteEntry[256];
        var rgb = new byte[262144];
        rgb[63 << 12] = 30;
        rgb[31 << 12] = 31;
        var renderer = new Draw(colors, new(rgb32k: [], rgb256k: rgb, new uint[0, 0], new uint[0, 0], []));
        var textures = new uint[3 * 64 * 64];
        var offset = (2 * 64 + 1) * 64;
        textures[offset + 16] = 128;
        textures[offset + 48] = 64;
        byte[] output = [9, 0, 9, 0, 9];
        renderer.DrawParticle(new(1, 2, 2, 99, 0xff0000, 256, 1u << 16), output, textures);
        Assert.Equal(new byte[] { 9, 30, 9, 31, 9 }, output);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    public void VoxelBlockFillsRequestedWidthUsingSignedVerticalSampling(int width)
    {
        var output = Enumerable.Repeat((byte)9, 16).ToArray();
        Draw.DrawVoxelBlocks([new(1, 0, width, 2, 1 << 16, -(1 << 16), new byte[] { 1, 2 })],
            output, 8, [0, 11, 12]);
        Assert.Equal(9, output[0]);
        Assert.Equal(9, output[8]);
        Assert.All(output[1..(1 + width)], pixel => Assert.Equal(12, pixel));
        Assert.All(output[9..(9 + width)], pixel => Assert.Equal(11, pixel));
        Assert.Equal(9, output[1 + width]);
        Assert.Equal(9, output[9 + width]);
    }

    [Fact]
    public void VoxelBlocksApplyTheirOwnTextureOffsetsAndDrawInSubmissionOrder()
    {
        byte[] output = [9, 9, 9, 9];
        Draw.DrawVoxelBlocks([
            new(0, 0, 3, 1, 0, 0, new byte[] { 1 }),
            new(1, 0, 2, 1, 1 << 16, 0, new byte[] { 1, 2 })
        ], output, 4, [0, 11, 12]);
        Assert.Equal(new byte[] { 11, 12, 12, 9 }, output);
    }

    [Fact]
    public void WallDrawPreparesLightAndSplitsNonPowerOfTwoTextureAtVerticalWraps()
    {
        var host = new Recorder();
        var wall = new Draw.Wall(0, 1, new short[] { 1 }, new short[] { 7 }, Vector2.Zero, new(3, 4),
            1.5f, new(0, new(0.75f, 0.75f, 1), default, new(0, 0.25f, 0)), 2, 0.5f, 3, 8, true,
            2, 3, 16, new byte[] { 1, 2, 3, 4, 5, 6 });
        Draw.DrawWallColumns(wall, host);
        Assert.Equal((0, 1, new Vector3(0.8f, -0.6f, 0)), Assert.Single(host.Lights));
        Assert.Equal(new[] { 1, 4, 1 }, host.Columns.Select(column => column.Count));
        Assert.Equal(new[] { 1, 2, 6 }, host.Columns.Select(column => column.Y));
        Assert.Equal(new uint[] { 147456, 0, 0 }, host.Columns.Select(column => column.V));
        Assert.All(host.Columns, column =>
        {
            Assert.Equal(new byte[] { 4, 5, 6 }, column.Texture.ToArray());
            Assert.Equal(8, column.Light);
            Assert.Equal(3, column.Shade);
        });
    }

    [Fact]
    public void WallSkipsEmptyColumnsAndKeepsLightGradientAligned()
    {
        var host = new Recorder();
        var wall = new Draw.Wall(0, 2, new short[] { 0, 1 }, new short[] { 0, 3 }, default, default, 1.5f,
            new(0, new(0, 0, 1), default, default), 2, 0.5f, 3, null, false,
            1, 1, 16, new byte[] { 17 });
        Draw.DrawWallColumns(wall, host);
        var column = Assert.Single(host.Columns);
        Assert.Equal((1, 1, 2, 2.5f), (column.X, column.Y, column.Count, column.Light));
        Assert.Equal(1, host.Clears);
    }

    private sealed class Recorder : Draw.WallHost
    {
        public List<Draw.Column> Columns { get; } = [];
        public List<(int X, int Y, Vector3 Normal)> Lights { get; } = [];
        public int Clears { get; private set; }
        public void SetLights(int x, int y, Vector3 normal) => Lights.Add((x, y, normal));
        public void ClearLights() => Clears++;
        public void DrawColumn(Draw.Column column) => Columns.Add(column);
    }
}
