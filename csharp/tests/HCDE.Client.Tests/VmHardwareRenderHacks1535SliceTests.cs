using System.Numerics;
using HCDE.Playsim;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Flat = HCDE.Client.VmHwFlat1470Slice;
using FlatRender = HCDE.Client.VmHwFlat1471Slice;
using Hacks = HCDE.Client.VmHardwareRenderHacks1535Slice;
using SectorDraw = HCDE.Client.VmHwSectorFlats1472Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;

namespace HCDE.Client.Tests;

public class VmHardwareRenderHacks1535SliceTests
{
    private static readonly Fake.Sector Geometry = VmHardwareSubsector1523SliceTests.CreateSub().Sector!.Geometry;

    [Fact]
    public void MissingTexturesRetainHeightExtremesAndLinkEveryMatchingSegment()
    {
        var front = new Hacks.Sector(Geometry);
        var back = new Hacks.Sector(Geometry with { Id = 2 });
        var sub = new Hacks.Subsector(front, front, 0);
        var unrelated = new Hacks.Subsector(front, front, 0);
        var first = new Hacks.Segment(sub, new(0, 0), front, back);
        var second = new Hacks.Segment(sub, new(1, 0), front, back);
        var third = new Hacks.Segment(sub, new(2, 0), front, back);
        var info = new Draw.DrawInfo();
        Hacks.AddUpperMissingTexture(info, new([new(unrelated, default, front, back), first, second]), sub, 30);
        Hacks.AddUpperMissingTexture(info, new([third]), sub, 20);
        Hacks.AddLowerMissingTexture(info, new([first]), sub, 4);
        Hacks.AddLowerMissingTexture(info, new([second, third]), sub, 12);
        var upper = Assert.Single(info.MissingUpperTextures);
        var lower = Assert.Single(info.MissingLowerTextures);
        Assert.Equal((20f, third), (upper.PlaneZ, upper.Segment));
        Assert.Equal((12f, second), (lower.PlaneZ, lower.Segment));
        Assert.Equal(new[] { first, second, third }, info.MissingUpperSegments.Select(item => item.Segment));
        // An already registered subsector records only the first matching segment of the submitted side.
        Assert.Equal(new[] { first, second }, info.MissingLowerSegments.Select(item => item.Segment));
        Assert.All(info.MissingUpperSegments.Concat(info.MissingLowerSegments), item => Assert.Equal(0, item.TextureIndex));
    }

    [Fact]
    public void CollectionRejectsOneSidedAndForeignGeometryAndSkipsLowerDoorAndFixWorkarounds()
    {
        var front = new Hacks.Sector(Geometry);
        var normal = new Hacks.Sector(Geometry with { Id = 2 });
        var door = normal with { TransparentDoorHeight = normal.Geometry.Floor.TextureZ };
        var fix = normal with { FirstVolumeFlags = VmP3DFloorColormapAdd.FfFix };
        var seeThroughFix = fix with { FirstVolumeFlags = VmP3DFloorColormapAdd.FfFix | 0x02000000 };
        var sub = new Hacks.Subsector(front, front, 0);
        var redirected = new Hacks.Subsector(front, normal, 0);
        var info = new Draw.DrawInfo();
        Hacks.AddUpperMissingTexture(info, new([new(sub, default, front, null)]), sub, 20);
        Hacks.AddUpperMissingTexture(info, new([new(sub, default, normal, normal)]), sub, 20);
        Hacks.AddUpperMissingTexture(info, new([new(redirected, default, front, normal)]), redirected, 20);
        Assert.Empty(info.MissingUpperTextures);
        Hacks.AddLowerMissingTexture(info, new([new(sub, default, front, door)]), sub, 10);
        Hacks.AddLowerMissingTexture(info, new([new(sub, default, front, fix)]), sub, 10);
        Assert.Empty(info.MissingLowerTextures);
        Hacks.AddLowerMissingTexture(info, new([new(sub, default, front, seeThroughFix)]), sub, 10);
        Assert.Single(info.MissingLowerTextures);
    }

    [Fact]
    public void ExtraPlanesUseDestinationGeometryAndOriginLightGroupWithNewestNodeFirst()
    {
        var plane = new Sky.PlaneEquation(new(1, 0, 1), -8);
        var destination = Geometry with { Floor = Geometry.Floor with { Plane = plane } };
        var host = new Recorder(destination);
        var renderer = new Hacks(new(0, 0), host);
        var front = new Hacks.Sector(Geometry, PortalGroup: 7);
        var sub = new Hacks.Subsector(front, front, 0);
        sub.Segments = [new(sub, new(2, 4), front, null), new(sub, new(4, 8), front, null)];
        var info = new Draw.DrawInfo();
        renderer.AddOtherFloorPlane(info, destination.Id, sub);
        renderer.AddOtherFloorPlane(info, destination.Id, sub);
        renderer.AddOtherCeilingPlane(info, destination.Id, sub);
        var floor = info.OtherFloors[destination.Id];
        Assert.Equal(new Flat.PlaneDraw(12, 2, 9), floor.Geometry);
        Assert.Equal(new Flat.PlaneDraw(10, 2, 9), floor.Next!.Geometry);
        Assert.Same(sub, floor.Subsector);
        Assert.Equal(new Flat.Vertex(new(2, 6, 4), new(2 / 64f, -4 / 64f)), host.Vertices[0]);
        Assert.Equal(new Flat.Vertex(new(4, 4, 8), new(4 / 64f, -8 / 64f)), host.Vertices[1]);
        Assert.Equal((7, new Vector3(1, 1, 0), -8f, true), host.LightsAdded[0]);
        Assert.Equal(3, renderer.IteratedLights);
        Assert.Equal(6, renderer.DrawnLights);
        Assert.Equal(new[] { floor.Geometry, floor.Next.Geometry }, Hacks.GetOtherPlanes(info).Floors[destination.Id]);
    }

    [Fact]
    public void LightSetupSkipsFullbrightAndUploadsAnEmptyDynamicSection()
    {
        var front = new Hacks.Sector(Geometry);
        var sub = new Hacks.Subsector(front, front, 4);
        var host = new Recorder(Geometry);
        var renderer = new Hacks(new(0, 0), host);
        var info = new Draw.DrawInfo { FullbrightFlags = 1 };
        Assert.Equal(-1, renderer.SetupLightsForOtherPlane(info, sub, Geometry.Floor.Plane));
        Assert.Equal(0, host.Uploads);
        info.FullbrightFlags = 0;
        Assert.Equal(9, renderer.SetupLightsForOtherPlane(info, sub, Geometry.Floor.Plane));
        Assert.Equal(1, host.Clears);
        Assert.Equal(1, host.Uploads);
        Assert.Empty(host.LightsAdded);
    }

    [Fact]
    public void DispatchesFakePlanesAndFloodsInOrderWithTheirOwnPlaneFlags()
    {
        var control = Geometry with { Id = 3, Floor = Geometry.Floor with { TextureZ = 22 } };
        var destination = Geometry with { HeightSector = control };
        var host = new Recorder(destination);
        var renderer = new Hacks(new(0, 0), host);
        var sector = new Hacks.Sector(destination);
        var sub = new Hacks.Subsector(sector, sector, 0);
        var info = new Draw.DrawInfo { Area = Fake.Area.Normal };
        var boundary = new Hacks.Segment(sub, default, sector, null);
        var flood = new Hacks.FloodNode(boundary, 52, new(boundary, 44, null));
        renderer.AddOtherFloorPlane(info, destination.Id, sub);
        renderer.AddOtherCeilingPlane(info, destination.Id, sub);
        info.FloodFloors.Add(destination.Id, flood);
        info.FloodCeilings.Add(destination.Id, flood);
        renderer.DispatchRenderHacks(info);
        Assert.Equal(new[] { (SectorDraw.Pass.Floor, FlatRender.Hack.Plane),
            (SectorDraw.Pass.Ceiling, FlatRender.Hack.Plane), (SectorDraw.Pass.Floor, FlatRender.Hack.Flood),
            (SectorDraw.Pass.Ceiling, FlatRender.Hack.Flood) }, host.Dispatches.Select(call => (call.Plane, call.Hack)));
        Assert.All(host.Dispatches, call => Assert.Equal(22, call.Sector.Floor.TextureZ));
        Assert.Equal(new[] { 52, 44 }, Hacks.GetFloodPlanes(info).Floors[destination.Id]);
    }

    private sealed class Recorder(Fake.Sector sector) : Hacks.Host, Flat.DynamicLights
    {
        public bool HasDynamicLights => true;
        public Flat.DynamicLights Lights => this;
        public IReadOnlyList<IReadOnlyList<Flat.Light?>> Sections { get; } =
            [[null, new(default, false, false), new(default, true, true)]];
        public List<Flat.Vertex> Vertices { get; } = [];
        public List<(int, Vector3, float, bool)> LightsAdded { get; } = [];
        public List<(Fake.Sector Sector, SectorDraw.Pass Plane, FlatRender.Hack Hack)> Dispatches { get; } = [];
        public int Clears { get; private set; }
        public int Uploads { get; private set; }
        public Fake.Sector GetSector(int index) => sector;
        public bool IsTextureValid(int texture) => texture > 0;
        public void Clear() => Clears++;
        public int Add(int portalGroup, Vector3 normal, float distance, Flat.Light light, bool checkSide)
        {
            LightsAdded.Add((portalGroup, normal, distance, checkSide));
            return 2;
        }
        public int Upload() { Uploads++; return 9; }
        public int AllocateVertices(ReadOnlySpan<Flat.Vertex> vertices)
        {
            var start = 10 + Vertices.Count;
            Vertices.AddRange(vertices.ToArray());
            return start;
        }
        public void ProcessSector(Draw.DrawInfo info, Fake.Sector geometry, SectorDraw.Pass plane, FlatRender.Hack hack)
            => Dispatches.Add((geometry, plane, hack));
    }
}
