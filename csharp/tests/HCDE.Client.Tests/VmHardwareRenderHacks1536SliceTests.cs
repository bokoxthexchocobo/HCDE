using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Flat = HCDE.Client.VmHwFlat1470Slice;
using FlatRender = HCDE.Client.VmHwFlat1471Slice;
using Hacks = HCDE.Client.VmHardwareRenderHacks1535Slice;
using SectorDraw = HCDE.Client.VmHwSectorFlats1472Slice;

namespace HCDE.Client.Tests;

public class VmHardwareRenderHacks1536SliceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClosedHoleTraversesCycleAndMarksEveryRepairedEntry(bool ceiling)
    {
        var ownSector = MakeSector(1, 0, 24);
        var target = MakeSector(2, 4, 16);
        var root = new Hacks.Subsector(ownSector, ownSector, 0);
        var linked = new Hacks.Subsector(ownSector, ownSector, 0);
        var boundary = new Hacks.Subsector(target, target, 0);
        var toBoundary = Segment(root, boundary);
        root.Segments = [Segment(root, linked, hasLine: false), toBoundary];
        linked.Segments = [Segment(linked, root, hasLine: false)];
        // A matching untextured boundary is terminal even when its far subsector is open.
        boundary.Segments = [new(boundary, default, target, null)];
        var info = CreateInfo(10);
        var entries = ceiling ? info.MissingUpperTextures : info.MissingLowerTextures;
        var height = ceiling ? 16 : 4;
        entries.Add(new(root, toBoundary, height));
        entries.Add(new(linked, Segment(linked, boundary), height));
        var host = new Recorder(ownSector, target);
        var renderer = new Hacks(new(0, 0), host);
        Assert.Equal(11u, renderer.HandleMissingTextures(info, 10));
        Assert.All(entries, entry => Assert.Null(entry.Segment));
        Assert.Equal(new[] { linked, root }, info.HandledSubsectors);
        var node = (ceiling ? info.OtherCeilings : info.OtherFloors)[target.Geometry.Id];
        Assert.Same(root, node.Subsector);
        Assert.Same(linked, node.Next!.Subsector);
        Assert.Null(node.Next.Next);
        Assert.Equal(2, host.Allocations);
        Assert.Equal(11u, renderer.HandleMissingTextures(info, 11));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BridgeFallbackUsesFrontPlaneIgnoresExactMatchTextureAndLeavesEntryUnresolved(bool ceiling)
    {
        var front = MakeSector(1, 4, 20);
        var back = MakeSector(2, 0, 24);
        var source = new Hacks.Subsector(front, front, 0);
        var bridge = new Hacks.Subsector(back, back, 0);
        var outside = new Hacks.Subsector(front, front, 0);
        bridge.Segments = [Segment(bridge, outside) with { UpperTexture = 7, LowerTexture = 7 }];
        outside.Segments = [new(outside, default, front, null)];
        var info = CreateInfo(10);
        var entries = ceiling ? info.MissingUpperTextures : info.MissingLowerTextures;
        var candidate = Segment(source, bridge);
        entries.Add(new(source, candidate, ceiling ? 8 : 12));
        var host = new Recorder(front, back);
        var renderer = new Hacks(new(0, 0), host);
        Assert.Equal(22u, renderer.HandleMissingTextures(info, 20));
        Assert.Same(candidate, Assert.Single(entries).Segment);
        Assert.Empty(host.CheckedTextures);
        var plane = (ceiling ? info.OtherCeilings : info.OtherFloors)[front.Geometry.Id];
        Assert.Same(bridge, plane.Subsector);
        Assert.Equal(ceiling ? 20f : 4f, host.LastHeight);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HoleTraversalValidatesLocalTopologyBeforeWalkingAndRejectsTexturedOrSlopedEdges(bool ceiling)
    {
        var own = MakeSector(1, 0, 24);
        var neighbor = MakeSector(2, 4, 16);
        var root = new Hacks.Subsector(own, own, 0);
        var adjacent = new Hacks.Subsector(neighbor, neighbor, 0);
        var height = ceiling ? 16f : 4f;
        var host = new Recorder(own, neighbor);
        var renderer = new Hacks(new(0, 0), host);
        var info = CreateInfo(10);
        root.Segments = [Segment(root, adjacent), new(root, default, own, null)];
        Assert.False(Trace(1));
        Assert.Null(adjacent.ValidCount);

        root.Segments = [Segment(root, adjacent) with { UpperTexture = 7, LowerTexture = 9 }];
        Assert.False(Trace(2));
        Assert.Equal(ceiling ? 7 : 9, Assert.Single(host.CheckedTextures));

        var geometry = neighbor.Geometry;
        var sourceSurface = ceiling ? geometry.Ceiling : geometry.Floor;
        var sloped = sourceSurface with { Plane = sourceSurface.Plane with { Normal = new(.5, 0, 1) } };
        var slopedSector = neighbor with { Geometry = ceiling ? geometry with { Ceiling = sloped } : geometry with { Floor = sloped } };
        root.Segments = [Segment(root, adjacent) with { Back = slopedSector }];
        Assert.False(Trace(3));
        Assert.Empty(info.HandledSubsectors);

        bool Trace(uint count)
        {
            root.ValidCount = count;
            return ceiling ? renderer.DoOneSectorUpper(info, root, height, count)
                : renderer.DoOneSectorLower(info, root, height, count);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HoleAndBridgeApplyOppositeNeighborHeightRejection(bool ceiling)
    {
        var own = MakeSector(1, 0, 24);
        var neighbor = MakeSector(2, 8, 12);
        var root = new Hacks.Subsector(own, own, 0);
        var adjacent = new Hacks.Subsector(neighbor, neighbor, 0);
        root.Segments = [Segment(root, adjacent)];
        adjacent.Segments = [Segment(adjacent, root, hasLine: false)];
        var host = new Recorder(own, neighbor);
        var renderer = new Hacks(new(0, 0), host);
        var info = CreateInfo(10);
        root.ValidCount = 1;
        Assert.False(ceiling ? renderer.DoOneSectorUpper(info, root, 16, 1) : renderer.DoOneSectorLower(info, root, 4, 1));
        Assert.Empty(info.HandledSubsectors);
        root.ValidCount = 2;
        Assert.True(ceiling ? renderer.DoFakeCeilingBridge(info, root, 16, 2) : renderer.DoFakeBridge(info, root, 4, 2));
        Assert.Equal(new[] { adjacent, root }, info.HandledSubsectors);
    }

    [Fact]
    public void DeepCoverageUsesAnExplicitStackAndRetainsPostorder()
    {
        var sector = MakeSector(1, 0, 24);
        var chain = Enumerable.Range(0, 12000).Select(_ => new Hacks.Subsector(sector, sector, 0)).ToArray();
        for (var i = 0; i < chain.Length; i++)
            chain[i].Segments = [Segment(chain[i], chain[(i + 1) % chain.Length], hasLine: false)];
        chain[0].ValidCount = 1;
        var info = CreateInfo(10);
        var renderer = new Hacks(new(0, 0), new Recorder(sector));
        Assert.True(renderer.DoOneSectorUpper(info, chain[0], 24, 1));
        Assert.Equal(chain.Length, info.HandledSubsectors.Count);
        Assert.Same(chain[^1], info.HandledSubsectors[0]);
        Assert.Same(chain[0], info.HandledSubsectors[^1]);
    }

    private static Hacks.Segment Segment(Hacks.Subsector from, Hacks.Subsector to, bool hasLine = true)
        => new(from, new(1, 2), from.Sector, to.Sector)
        {
            HasLine = hasLine,
            PartnerSubsector = to
        };

    private static Draw.DrawInfo CreateInfo(float height) => new()
    {
        Viewpoint = new(new(new(0, 0, height), default, 0, 0, 1, 0, 1, 0), default, false)
    };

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

    private sealed class Recorder(params Hacks.Sector[] sectors) : Hacks.Host
    {
        public bool HasDynamicLights => false;
        public Flat.DynamicLights Lights => throw new InvalidOperationException("Lighting was disabled.");
        public List<int> CheckedTextures { get; } = [];
        public int Allocations { get; private set; }
        public float LastHeight { get; private set; }
        public Fake.Sector GetSector(int index) => sectors.Single(sector => sector.Geometry.Id == index).Geometry;
        public bool IsTextureValid(int texture) { CheckedTextures.Add(texture); return texture != 0; }
        public int AllocateVertices(ReadOnlySpan<Flat.Vertex> vertices)
        {
            LastHeight = vertices[0].Position.Y;
            return ++Allocations;
        }
        public void ProcessSector(Draw.DrawInfo info, Fake.Sector sector, SectorDraw.Pass plane, FlatRender.Hack hack)
            => throw new InvalidOperationException("The test only prepares plane geometry.");
    }
}
