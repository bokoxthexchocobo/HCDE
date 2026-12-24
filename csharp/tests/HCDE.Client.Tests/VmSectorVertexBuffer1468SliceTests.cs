using Buffer = HCDE.Client.VmSectorVertexBuffer1468Slice;
using Builder = HCDE.Client.VmIndexedSectorVertices1467Slice;
using Vertex = HCDE.Client.VmWallDecal1465Slice.FlatVertex;

namespace HCDE.Client.Tests;

public class VmSectorVertexBuffer1468SliceTests
{
    private sealed class Host : Buffer.Host
    {
        public int PipelinePosition { get; set; }
        public List<(int Start, Vertex[] Vertices)> Uploads { get; } = [];
        public uint[] Indices { get; private set; } = [];
        public List<Builder.Point[]> Holes { get; } = [];
        public IReadOnlyList<int> TriangulateHole(IReadOnlyList<Builder.Point> polygon)
        {
            Holes.Add(polygon.ToArray());
            return [0, 1, 3, 1, 2, 3, 0, 3, 4];
        }
        public void UploadVertices(int startVertex, ReadOnlySpan<Vertex> vertices) =>
            Uploads.Add((startVertex, vertices.ToArray()));
        public void UploadStaticIndices(ReadOnlySpan<uint> indices) => Indices = indices.ToArray();
    }

    private static readonly Buffer.MapVertex A = new(0, new(0, 0));
    private static readonly Buffer.MapVertex B = new(1, new(64, 0));
    private static readonly Buffer.MapVertex C = new(2, new(64, 64));
    private static readonly Buffer.MapVertex D = new(3, new(32, 32));
    private static readonly Buffer.MapVertex E = new(4, new(0, 64));
    private static Buffer.Section Triangle() => new([new([A, B, C])]);
    private static Builder.Sector NewSector() => new(new(new(new(0, 0, 1), -16), 16),
        new(new(new(0, 0, -1), 64), 64), new([], []));

    [Fact]
    public void TopologyTracksSectionRangesAndDelegatesConcaveHoles()
    {
        var host = new Host();
        var builder = new Buffer(new(1), host);
        var first = new Buffer.Section([new([A, B]), new([A, B, C]), new([A, C, E])]);
        var second = new Buffer.Section([new([A, B, C, D, E], Hole: true)]);
        var mesh = builder.BuildTopology([first, second]);

        Assert.Equal((0, 6), (first.IndexStart, first.IndexCount));
        Assert.Equal((6, 9), (second.IndexStart, second.IndexCount));
        Assert.Equal(new[] { A.Position, B.Position, C.Position, E.Position, D.Position }, mesh.Vertices);
        Assert.Equal(new[] { 0, 1, 2, 0, 2, 3, 0, 1, 4, 1, 2, 4, 0, 4, 3 }, mesh.Indices);
        Assert.Equal(new[] { A.Position, B.Position, C.Position, D.Position, E.Position }, Assert.Single(host.Holes));
    }

    [Fact]
    public void ConflictingPositionsForOneVertexIdAreRejected()
    {
        var buffer = new Buffer(new(1), new Host());
        var conflicting = A with { Position = new(128, 128) };
        Assert.Throws<ArgumentException>(() => buffer.BuildTopology(
            [new([new([A, B, C]), new([conflicting, C, E])])]));
    }

    [Fact]
    public void StaticUploadPreservesReservedVerticesAndSameModelFloorBindings()
    {
        var host = new Host();
        var buffer = new Buffer(new(1), host);
        var source = NewSector();
        var floors = new List<Builder.Floor3D>();
        var sector = new Builder.Sector(source.Floor, source.Ceiling, source.Topology) { Floors = floors };
        var top = new Builder.FloorPlane(sector, Builder.Side.Ceiling);
        var bottom = new Builder.FloorPlane(sector, Builder.Side.Floor);
        floors.Add(new(sector, top, bottom, true));
        var reserved = Enumerable.Repeat(new Vertex(1, 2, 3, 4, 5), Buffer.ReservedVertexCount).ToArray();
        buffer.CreateVbo([new(sector, [Triangle()])], reserved);

        Assert.Equal(26, buffer.StaticVertexCount);
        Assert.Equal(0, Assert.Single(host.Uploads).Start);
        Assert.Equal(reserved, host.Uploads[0].Vertices[..20]);
        Assert.Equal(new uint[] { 20, 21, 22, 23, 24, 25 }, host.Indices);
        Assert.Equal(sector.Ceiling.IndexStart, top.IndexStart);
        Assert.Equal(top.IndexStart, bottom.IndexStart);
    }

    [Fact]
    public void PlaneUpdatesTouchOnlyChangedRangesForTheCurrentPipelineAndItsDependencies()
    {
        var host = new Host { PipelinePosition = 1 };
        var buffer = new Buffer(new(2), host);
        var height = NewSector();
        var model = NewSector();
        var source = NewSector();
        var floor = new Builder.Floor3D(model, new(model, Builder.Side.Ceiling), new(model, Builder.Side.Floor), true);
        var sector = new Builder.Sector(source.Floor, source.Ceiling, source.Topology)
        {
            TransparentDoor = true,
            Floors = [floor]
        };
        var input = new Buffer.SectorInput(sector, [Triangle()], height);
        buffer.CreateVbo([input, new(height, [Triangle()]), new(model, [Triangle()])], new Vertex[20]);
        host.Uploads.Clear();
        buffer.CheckUpdate(input);
        Assert.Empty(host.Uploads);

        sector.Floor.SetGeometry(new(new(0, 0, 1), -32), 32);
        height.Ceiling.SetGeometry(new(new(0, 0, -1), 70), 70);
        model.Floor.SetGeometry(new(new(0, 0, 1), -24), 24);
        buffer.CheckUpdate(input);
        Assert.Equal(new[] { sector.Floor.VertexStart, height.Ceiling.VertexStart, model.Floor.VertexStart },
            host.Uploads.Select(upload => upload.Start));
        Assert.Equal(new[] { 31f, 70f, 24f }, host.Uploads.Select(upload => upload.Vertices[0].Z));
        Assert.Equal(new[] { 16d, 32d }, sector.Floor.PipelineHeights);
        host.Uploads.Clear();
        buffer.CheckUpdate(input);
        Assert.Empty(host.Uploads);
        host.PipelinePosition = 0;
        buffer.CheckUpdate(input);
        Assert.Equal(3, host.Uploads.Count);
    }
}
