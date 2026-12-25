using System.Numerics;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Flat = HCDE.Client.VmHwFlat1470Slice;
using FlatRender = HCDE.Client.VmHwFlat1471Slice;
using Hacks = HCDE.Client.VmHardwareRenderHacks1535Slice;
using SectorDraw = HCDE.Client.VmHwSectorFlats1472Slice;

namespace HCDE.Client.Tests;

public class VmHardwareRenderHacks1537SliceTests
{
    private const int SkyFlat = 99;

    [Fact]
    public void StencilAndProjectedQuadsKeepStripOrderAndWorldAlignedUvs()
    {
        var wall = new Hacks.FloodWall(new(2, 4), new(6, 8), 2, 4);
        var stencil = new Flat.Vertex[4];
        var projected = new Flat.Vertex[4];
        Hacks.CreateFloodStencilPoly(wall, stencil);
        Hacks.CreateFloodPoly(wall, default, 4, projected);
        Assert.Equal(new[] { new Vector3(2, 2, 4), new(2, 4, 4), new(6, 2, 8), new(6, 4, 8) },
            stencil.Select(vertex => vertex.Position));
        Assert.All(stencil, vertex => Assert.Equal(Vector2.Zero, vertex.Uv));
        Assert.Equal(new[] { new Vector3(4, 4, 8), new(2, 4, 4), new(12, 4, 16), new(6, 4, 8) },
            projected.Select(vertex => vertex.Position));
        Assert.Equal(new Vector2(12 / 64f, -16 / 64f), projected[2].Uv);
    }

    [Fact]
    public void UpperGapReversesLinedefForBackSideAndSamplesAtSegmentStart()
    {
        var front = MakeSector(1, -8, 6);
        var back = MakeSector(2, -4, 10);
        back = back with { Geometry = back.Geometry with
        {
            Ceiling = back.Geometry.Ceiling with { Plane = new(new(1, 0, -1), 10) }
        } };
        var info = CreateInfo();
        var host = new Recorder();
        var renderer = new Hacks(new(SkyFlat, 0), host);
        var segment = MakeSegment(front, back, new(new(0, 1), new(10, 1))) with { FrontSide = false };
        renderer.PrepareUpperGap(info, segment, SkyFlat);
        var vertices = Assert.Single(host.Blocks);
        Assert.Equal(8, vertices.Length);
        Assert.Equal(new Vector3(10, 6, 1), vertices[0].Position);
        Assert.Equal(new Vector3(10, 12, 1), vertices[1].Position);
        Assert.Equal(new Vector3(0, 6, 1), vertices[2].Position);
        Assert.All(vertices[4..], vertex => Assert.Equal(12f, vertex.Position.Y));
        Assert.Same(segment, info.FloodCeilings[2].Segment);
        Assert.Equal(100, info.FloodCeilings[2].VertexIndex);
    }

    [Fact]
    public void LowerGapUsesResolvedTextureHeightForCullingAndRegistersNewestFirst()
    {
        var front = MakeSector(1, -4, 8);
        var back = MakeSector(2, -8, 12);
        var info = CreateInfo();
        var host = new Recorder();
        var renderer = new Hacks(new(SkyFlat, 0), host);
        var candidate = MakeSegment(front, back);
        var misleading = back with { Geometry = back.Geometry with { Floor = back.Geometry.Floor with { TextureZ = 2 } } };
        renderer.PrepareLowerGap(info, candidate with { Back = misleading }, SkyFlat);
        Assert.Empty(host.Blocks);
        renderer.PrepareLowerGap(info, candidate, SkyFlat);
        renderer.PrepareLowerGap(info, candidate, SkyFlat);
        Assert.Equal(new Vector3(0, -8, 1), host.Blocks[0][0].Position);
        Assert.Equal(new Vector3(0, -4, 1), host.Blocks[0][1].Position);
        Assert.Equal(new[] { 108, 100 }, Hacks.GetFloodPlanes(info).Floors[2]);
    }

    [Fact]
    public void UnhandledGapsDeduplicateEachSideAndSkipRepairedPortalDoorSkyAndDegenerateUpperEntries()
    {
        var front = MakeSector(1, -4, 4);
        var back = MakeSector(2, -8, 8);
        var host = new Recorder();
        var renderer = new Hacks(new(SkyFlat, 0), host);
        var info = CreateInfo();
        var line = new Hacks.GapLine(new(0, 1), new(10, 1));
        var a = MakeSegment(front, back, line);
        var b = a with { FrontSide = false };
        var repaired = MakeSegment(front, back);
        var portal = MakeSegment(front, back with { HasCeilingPortal = true, HasFloorPortal = true });
        var door = MakeSegment(front, back with { TransparentDoor = true });
        var sky = MakeSegment(front, back with { Geometry = back.Geometry with
        {
            Ceiling = back.Geometry.Ceiling with { Texture = SkyFlat }, Floor = back.Geometry.Floor with { Texture = SkyFlat }
        } });
        var degenerate = MakeSegment(front, back) with { PartnerSubsector = new(back, back, 0) { Degenerate = true } };
        info.MissingUpperTextures.Add(new(repaired.Subsector, null, 8));
        info.MissingLowerTextures.Add(new(repaired.Subsector, null, -8));
        info.MissingUpperSegments.AddRange([new(-1, a), new(-1, b), new(0, repaired), new(-1, portal),
            new(-1, door), new(-1, sky), new(-1, degenerate)]);
        info.MissingLowerSegments.AddRange([new(-1, a), new(-1, b), new(0, repaired), new(-1, portal),
            new(-1, door), new(-1, sky), new(-1, degenerate)]);
        Assert.Equal(22u, renderer.PrepareUnhandledMissingTextures(info, 20, SkyFlat, noTextureFill: false));
        Assert.Equal(3, host.Blocks.Count);
        Assert.Equal(22u, line.ValidCount);
        Assert.Null(repaired.Line!.ValidCount);
        Assert.Same(b, info.FloodCeilings[2].Segment);
        Assert.Same(b, info.FloodFloors[2].Segment);
        Assert.Same(degenerate, info.FloodFloors[2].Next!.Segment);
        Assert.Empty(info.MissingUpperTextures);
        Assert.Empty(info.MissingLowerTextures);
        Assert.Empty(info.MissingUpperSegments);
        Assert.Empty(info.MissingLowerSegments);
    }

    [Fact]
    public void DisabledTextureFillClearsListsWithoutAllocatingOrAdvancingValidCount()
    {
        var segment = MakeSegment(MakeSector(1, -4, 4), MakeSector(2, -8, 8));
        var info = CreateInfo();
        info.MissingUpperTextures.Add(new(segment.Subsector, segment, 8));
        info.MissingLowerSegments.Add(new(-1, segment));
        var host = new Recorder();
        var renderer = new Hacks(new(SkyFlat, 0), host);
        Assert.Equal(20u, renderer.PrepareUnhandledMissingTextures(info, 20, SkyFlat, noTextureFill: true));
        Assert.Empty(host.Blocks);
        Assert.Empty(info.MissingUpperTextures);
        Assert.Empty(info.MissingLowerSegments);
    }

    private static Draw.DrawInfo CreateInfo() => new()
    {
        Viewpoint = new(new(default, default, 0, 0, 1, 0, 1, 0), default, false)
    };

    private static Hacks.Segment MakeSegment(Hacks.Sector front, Hacks.Sector back, Hacks.GapLine? line = null)
        => new(new(front, front, 0), new(2, 1), front, back)
        {
            Line = line ?? new(new(0, 1), new(10, 1))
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

    private sealed class Recorder : Hacks.Host
    {
        public List<Flat.Vertex[]> Blocks { get; } = [];
        public bool HasDynamicLights => false;
        public Flat.DynamicLights Lights => throw new InvalidOperationException("Lighting was disabled.");
        public Fake.Sector GetSector(int index) => throw new InvalidOperationException("The test only prepares flood geometry.");
        public bool IsTextureValid(int texture) => texture != 0;
        public int AllocateVertices(ReadOnlySpan<Flat.Vertex> vertices)
        {
            var start = 100 + Blocks.Sum(block => block.Length);
            Blocks.Add(vertices.ToArray());
            return start;
        }
        public void ProcessSector(Draw.DrawInfo info, Fake.Sector sector, SectorDraw.Pass plane, FlatRender.Hack hack)
            => throw new InvalidOperationException("The test only prepares flood geometry.");
    }
}
