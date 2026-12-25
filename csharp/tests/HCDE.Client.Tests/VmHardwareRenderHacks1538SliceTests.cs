using HCDE.MapLoader;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Flat = HCDE.Client.VmHwFlat1470Slice;
using FlatRender = HCDE.Client.VmHwFlat1471Slice;
using Hacks = HCDE.Client.VmHardwareRenderHacks1535Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using SectorDraw = HCDE.Client.VmHwSectorFlats1472Slice;
using Sub = HCDE.Client.VmHardwareSubsector1523Slice;

namespace HCDE.Client.Tests;

public class VmHardwareRenderHacks1538SliceTests
{
    [Fact]
    public void AnchorsHonorDegenerateHackFlagsRealBoundaryAndEffectivePlaneLight()
    {
        var front = MakeSector(1, 32, 64);
        var original = front.Geometry;
        var back = new Hacks.Sector(original with
        {
            Id = 2,
            Light = 120,
            Floor = original.Floor with { Light = 8 },
            Ceiling = original.Ceiling with { Light = 8 }
        });
        var candidate = new Hacks.Subsector(front, front, 0);
        var neighbor = new Hacks.Subsector(back, back, 0);
        candidate.Segments = [Edge(candidate, neighbor, hasLine: true)];
        Assert.False(Hacks.CheckAnchorFloor(candidate));
        Assert.False(Hacks.CheckAnchorCeiling(candidate));

        back = new(back.Geometry with { Ceiling = back.Geometry.Ceiling with { Flags = 1 } });
        neighbor = new(back, back, 0);
        candidate.Segments = [Edge(candidate, neighbor, hasLine: true)];
        Assert.False(Hacks.CheckAnchorFloor(candidate));
        Assert.True(Hacks.CheckAnchorCeiling(candidate));
        candidate.Segments = [new(candidate, default, front, null)];
        Assert.True(Hacks.CheckAnchorFloor(candidate));
        var degenerate = new Hacks.Subsector(front, front, 0) { Degenerate = true, Segments = candidate.Segments };
        var flagged = new Hacks.Subsector(front, front, 0) { Degenerate = true, HackFlags = 3 };
        Assert.False(Hacks.CheckAnchorFloor(degenerate));
        Assert.True(Hacks.CheckAnchorFloor(flagged));
    }

    [Theory]
    [InlineData(12, true)]
    [InlineData(40, false)]
    public void HackedSubsectorsRepairBothPlanesAndOnlyDrawLowerMinisegsBelowFloor(float viewZ, bool drawMinisegs)
    {
        var anchorSector = MakeSector(1, 32, 64);
        var regionSector = MakeSector(2, 0, 96);
        var anchor = new Hacks.Subsector(anchorSector, anchorSector, 0) { Index = 0, HackFlags = 3 };
        var region = new Hacks.Subsector(regionSector, regionSector, 0) { Index = 1 };
        var outward = Edge(anchor, region);
        var inward = Edge(region, anchor);
        anchor.Segments = [outward];
        region.Segments = [inward];
        var info = CreateInfo(viewZ, rendered: [true, true]);
        Hacks.AddHackedSubsector(info, anchor, VmMapLoaderLoadLevelPreamble.MapTypeHexen);
        Assert.Empty(info.SubsectorHacks);
        Hacks.AddHackedSubsector(info, anchor, VmMapLoaderLoadLevelPreamble.MapTypeDoom);
        Hacks.AddHackedSubsector(info, anchor, VmMapLoaderLoadLevelPreamble.MapTypeDoom);
        var host = new Recorder(region, anchorSector, regionSector);
        var renderer = new Hacks(new(0, 0), host);
        var lines = new Lines.State();
        Assert.Equal(32u, renderer.HandleHackedSubsectors(info, lines, 30, host));
        Assert.Same(region, Assert.Single(info.OtherFloors).Value.Subsector);
        Assert.Same(region, Assert.Single(info.OtherCeilings).Value.Subsector);
        Assert.Equal(new[] { 32f, 64f }, host.AllocatedHeights);
        Assert.Equal(drawMinisegs ? 2 : 0, lines.RenderedLines);
        Assert.Equal(drawMinisegs ? new[] { inward, outward } : [], host.Minisegs);
        Assert.Empty(info.SubsectorHacks);
        Assert.Equal(32u, region.ValidCount);
    }

    [Fact]
    public void ConflictingAnchorRejectsTheConnectedRepair()
    {
        var a = MakeSector(1, 32, 64);
        var b = MakeSector(2, 0, 96);
        var anchor = new Hacks.Subsector(a, a, 0) { Index = 0, HackFlags = 3 };
        var region = new Hacks.Subsector(b, b, 0) { Index = 1 };
        var conflict = new Hacks.Subsector(b, b, 0) { Index = 2, HackFlags = 3 };
        anchor.Segments = [Edge(anchor, region)];
        region.Segments = [Edge(region, anchor), Edge(region, conflict)];
        var info = CreateInfo(8, rendered: [true, true, true]);
        Assert.False(Hacks.CollectSubsectorsFloor(info, anchor, a, 1, new(region)));
        Assert.Equal(1u, region.ValidCount);
        Assert.Null(conflict.ValidCount);
        info.HandledSubsectors.Clear();
        Assert.False(Hacks.CollectSubsectorsCeiling(info, anchor, a, 2));
        Assert.Empty(info.OtherFloors);
        Assert.Empty(info.OtherCeilings);
    }

    [Fact]
    public void DegenerateLinksRemainTraversableButUnprocessedSubsectorsStopTheSearch()
    {
        var a = MakeSector(1, 32, 64);
        var b = MakeSector(2, 0, 96);
        var root = new Hacks.Subsector(a, a, 0) { Index = 0, HackFlags = 3 };
        var degenerate = new Hacks.Subsector(b, b, 0) { Index = 1, Degenerate = true };
        var hidden = new Hacks.Subsector(b, b, 0) { Index = 2 };
        var far = new Hacks.Subsector(b, b, 0) { Index = 3 };
        root.Segments = [Edge(root, degenerate)];
        degenerate.Segments = [Edge(degenerate, root), Edge(degenerate, hidden), Edge(degenerate, far)];
        hidden.Segments = [Edge(hidden, far)];
        far.Segments = [Edge(far, degenerate)];
        var info = CreateInfo(8, rendered: [true, false, false, true]);
        var floor = new Hacks.FloorCollection(far);
        Assert.True(Hacks.CollectSubsectorsFloor(info, root, a, 1, floor));
        Assert.True(floor.InView);
        Assert.Same(far, Assert.Single(info.HandledSubsectors));
        Assert.Equal(1u, degenerate.ValidCount);
        Assert.Equal(1u, hidden.ValidCount);
        Assert.DoesNotContain(hidden.Segments[0], floor.LowerSegments);
    }

    private static Draw.DrawInfo CreateInfo(float z, IReadOnlyList<bool> rendered) => new()
    {
        Viewpoint = new(new(new(0, 0, z), default, 0, 0, 1, 0, 1, 0), default, false),
        Subsectors = rendered.Select(value => value ? (byte)Sub.RenderFlags.Processed : (byte)0).ToArray()
    };

    private static Hacks.Segment Edge(Hacks.Subsector first, Hacks.Subsector second, bool hasLine = false)
        => new(first, new(1, 1), first.Sector, second.Sector) { HasLine = hasLine, PartnerSubsector = second };

    private static Hacks.Sector MakeSector(int id, float floor, float ceiling)
    {
        var sample = VmHardwareSubsector1523SliceTests.CreateSub().Sector!.Geometry;
        return new(sample with
        {
            Id = id,
            Floor = sample.Floor with { Plane = new(new(0, 0, 1), -floor), TextureZ = floor },
            Ceiling = sample.Ceiling with { Plane = new(new(0, 0, -1), ceiling), TextureZ = ceiling }
        });
    }

    private sealed class Recorder(Hacks.Subsector viewSubsector, params Hacks.Sector[] sectors)
        : Hacks.Host, Hacks.SubsectorRepairHost
    {
        public List<Hacks.Segment> Minisegs { get; } = [];
        public List<float> AllocatedHeights { get; } = [];
        public bool HasDynamicLights => false;
        public Flat.DynamicLights Lights => throw new InvalidOperationException("Lighting was disabled.");
        public Fake.Sector GetSector(int index) => sectors.Single(sector => sector.Geometry.Id == index).Geometry;
        public bool IsTextureValid(int texture) => texture != 0;
        public int AllocateVertices(ReadOnlySpan<Flat.Vertex> vertices)
        {
            AllocatedHeights.Add(vertices[0].Position.Y);
            return AllocatedHeights.Count;
        }
        public void ProcessSector(Draw.DrawInfo info, Fake.Sector sector, SectorDraw.Pass plane, FlatRender.Hack hack)
            => throw new InvalidOperationException("The test only prepares plane geometry.");
        public Hacks.Subsector FindRenderSubsector(Projection.Point position) => viewSubsector;
        public void ProcessLowerMiniseg(Draw.DrawInfo info, Hacks.Segment segment, Hacks.Sector front, Hacks.Sector back)
        {
            Assert.Same(segment.Subsector.RenderSector, front);
            Assert.Same(segment.PartnerSubsector!.RenderSector, back);
            Minisegs.Add(segment);
        }
    }
}
