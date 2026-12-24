using Builder = HCDE.Client.VmIndexedSectorVertices1467Slice;

namespace HCDE.Client.Tests;

public class VmIndexedSectorVertices1467SliceTests
{
    private static readonly Builder.Point[] Triangle = [new(0, 0), new(64, 0), new(64, 64)];
    private static readonly Builder.Topology Topology = new(Triangle, [0, 1, 2]);
    private static Builder.PlaneState Floor() => new(new(new(0, 0, 1), -16), 16);
    private static Builder.PlaneState Ceiling() => new(new(new(0, 0, -1), 64), 64);

    [Fact]
    public void IndexedPlanesOffsetDoorFloorsAndRebaseSharedTopology()
    {
        var builder = new Builder(2);
        var sector = new Builder.Sector(Floor(), Ceiling(),
            new([new(0, 0), new(64, 0), new(64, 64), new(0, 64)], [0, 1, 2, 0, 2, 3]))
        {
            TransparentDoor = true
        };
        Assert.Equal(0, builder.AppendPlane(sector, Builder.Side.Floor));
        Assert.Equal(6, builder.AppendPlane(sector, Builder.Side.Ceiling));
        Assert.Equal(new uint[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 }, builder.Indices);
        Assert.Equal(new[] { 16d, 16d }, sector.Floor.PipelineHeights);
        Assert.Equal((4, 4, 6), (sector.Ceiling.VertexStart, sector.Ceiling.VertexCount, sector.IndexCount));
        Assert.Equal((64f, 15f, 64f, 1f, -1f, -1f), (builder.Vertices[2].X, builder.Vertices[2].Z,
            builder.Vertices[2].Y, builder.Vertices[2].U, builder.Vertices[2].V, builder.Vertices[2].LightIndex));
        Assert.Equal(64, builder.Vertices[6].Z);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void InvalidSharedTopologyCannotAppendAnOutOfRangeIndex(int invalid)
    {
        var builder = new Builder(1);
        builder.AppendPlane(new(Floor(), Ceiling(), Topology), Builder.Side.Floor);
        var sector = new Builder.Sector(Floor(), Ceiling(), new(Triangle, [0, 1, invalid]));
        Assert.Throws<ArgumentException>(() => builder.AppendPlane(sector, Builder.Side.Floor));
        Assert.Equal(3, builder.Vertices.Count);
        Assert.Equal(new uint[] { 0, 1, 2 }, builder.Indices);
    }

    [Fact]
    public void LightmapsUseUnsharedSubsectorVerticesAndTheirOwnTriangleFans()
    {
        var builder = new Builder(1);
        var lightmap = new Builder.Lightmap(7, [new(.1f, .2f), new(.3f, .4f), new(.5f, .6f), new(.7f, .8f)]);
        var sector = new Builder.Sector(Floor(), Ceiling(), Topology)
        {
            HasLightmaps = true,
            Subsectors =
            [
                new([.. Triangle, new(0, 64)], new Dictionary<(Builder.Side, int), Builder.Lightmap>
                {
                    [(Builder.Side.Floor, 0)] = lightmap
                }),
                new(Triangle, new Dictionary<(Builder.Side, int), Builder.Lightmap>())
            ]
        };
        builder.AppendPlane(sector, Builder.Side.Floor);
        Assert.Equal(9, sector.IndexCount);
        Assert.Equal(7, sector.Floor.VertexCount);
        Assert.Equal(new uint[] { 0, 1, 2, 0, 2, 3, 4, 5, 6 }, builder.Indices);
        Assert.Equal((.7f, .8f, 7f), (builder.Vertices[3].LightU, builder.Vertices[3].LightV, builder.Vertices[3].LightIndex));
        Assert.Equal(-1, builder.Vertices[4].LightIndex);
    }

    [Fact]
    public void HeightTransfersAndAttachedFloorsReceiveIndependentIndexStarts()
    {
        var builder = new Builder(1);
        var dependent = new Builder.Sector(Floor(), Ceiling(), Topology) { TransparentDoor = true, HasLightmaps = true };
        var targets = new List<Builder.Sector>();
        var model = new Builder.Sector(Floor(), Ceiling(), Topology)
        {
            HeightDependents = [dependent], AttachedFloorSectors = targets
        };
        var ignored = new Builder.FloorPlane(model, Builder.Side.Floor);
        var top = new Builder.FloorPlane(model, Builder.Side.Floor);
        var bottom = new Builder.FloorPlane(model, Builder.Side.Floor);
        var attached = new Builder.Sector(Floor(), Ceiling(), Topology)
        {
            Floors = [new(model, ignored, ignored, true, Inside: true), new(model, top, bottom, true)],
            HasLightmaps = true,
            Subsectors = [new(Triangle, new Dictionary<(Builder.Side, int), Builder.Lightmap>
            {
                [(Builder.Side.Floor, 2)] = new(9, [new(0, 0), new(.25f, 0), new(.25f, .5f)])
            })]
        };
        targets.Add(attached);
        builder.AppendPlane(model, Builder.Side.Floor);
        Assert.Equal(3, dependent.GetFakeIndexStart(Builder.Side.Floor));
        Assert.Equal(16, builder.Vertices[3].Z);
        Assert.Equal(-1, builder.Vertices[3].LightIndex);
        Assert.Equal(6, top.IndexStart);
        Assert.Equal(6, bottom.IndexStart);
        Assert.Equal(-1, ignored.IndexStart);
        Assert.Equal(9, builder.Vertices[6].LightIndex);
        Assert.Equal(9, model.Floor.VertexCount);
    }
}
