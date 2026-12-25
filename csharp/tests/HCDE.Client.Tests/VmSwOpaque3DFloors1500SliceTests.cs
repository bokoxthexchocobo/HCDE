using Render = HCDE.Client.VmSwOpaque3DFloors1500Slice;
using Flat = HCDE.Client.VmSwFakeFlat1497Slice;
using Hardware = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Subsector = HCDE.Client.VmSwOpaqueSubsector1499Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Table = HCDE.Client.VmSwDynamicColormap1476Slice.Table;

namespace HCDE.Client.Tests;

public class VmSwOpaque3DFloors1500SliceTests
{
    private static readonly Table Map = new(1, 2, 0, null);
    private static readonly Render.Flags Visible = Render.Flags.Exists | Render.Flags.RenderPlanes;
    private static readonly Hardware.Sector Sector = new(0,
        new(new(new(0, 0, 1), 0), 11, 0, default, 100, 0, 0, 0, []),
        new(new(new(0, 0, -1), 30), 22, 30, default, 140, 0, 0, 0, []),
        0, 0, 120, default, [0u, 0u]);
    private static readonly Subsector.Segment Wall = new(default, new(1, 0, 0), true, false);
    private static readonly Subsector.Subsector Sub = new(0, Sector, new object(), [Wall], false, true, 0, 1, 1, 0);

    [Fact]
    public void PlanePassesSwapTextureSidesAndSampleCeilingBelowActualHeight()
    {
        var host = new Recorder();
        var renderer = Create(host);
        var below = Floor(8, 6, Visible | Render.Flags.Additive);
        var above = Floor(22, 20, Visible);
        renderer.Add3DFloorPlanes(new(true, 3, 12, -1), Sub, 0, Sector, default, [below, above], Map, true, 140, 100);

        Assert.Equal(2, host.ClipResets);
        Assert.Null(host.Active);
        Assert.Equal(4, host.Heights.Count);
        Assert.Equal(new[] { Subsector.Pass.FakeFloor, Subsector.Pass.FakeCeiling }, host.Planes.Select(p => p.Pass));
        Assert.Equal(new[] { 22, 11 }, host.Planes.Select(p => p.Surface.Texture));
        Assert.Equal(128 * 65536 / 255, host.Planes[0].FakeAlpha);
        Assert.True(host.Planes[0].Additive);
        Assert.Equal(20, host.Planes[1].Surface.Plane.HeightAt(default));
        Assert.Equal(20 - 1.0 / 65536, host.Samples[1].HeightAt(default));
        Assert.Equal(host.Planes.Select(p => p.Pass), host.Lines.Select(line => line.Pass));
        Assert.Null(host.Lines[0].CeilingPlane);
        Assert.Null(host.Lines[1].FloorPlane);
    }

    [Fact]
    public void BackWallReusesClipForFrameAndRestoresActiveFloor()
    {
        var host = new Recorder();
        var renderer = Create(host);
        var visible = Floor(8, 6, Visible);
        var hidden = Floor(7, 5, Render.Flags.Exists);
        renderer.Add3DFloorLine(new(true, 3, 12, -1), Wall, 0, Sector, true, [visible, hidden]);
        renderer.Add3DFloorLine(new(true, 3, 12, -1), Wall, 0, Sector, true, [visible]);
        Assert.Equal(1, host.ClipResets);
        Assert.Equal(2, host.BackSectors.Count);
        Assert.All(host.BackSectors, back => Assert.Equal(8, back.Floor.Plane.HeightAt(default)));
        Assert.Null(host.Active);
    }

    [Fact]
    public void SideOnlyHeightAndInvisibleInvertDoNotProducePlanes()
    {
        var host = new Recorder();
        var renderer = Create(host);
        var sideOnly = Floor(8, 6, Render.Flags.Exists | Render.Flags.RenderSides | Render.Flags.NoShade);
        var insideInverted = Floor(9, 7, Visible | Render.Flags.ThisInside | Render.Flags.InvertSector);
        renderer.Add3DFloorPlanes(new(true, 2, 12, 0), Sub, 0, Sector, default, [sideOnly, insideInverted],
            Map, false, 140, 100);
        Assert.Empty(host.Planes);
        Assert.Equal(4, host.Heights.Count);
        Assert.Equal(1, host.ClipResets);
        Assert.Null(host.Active);
    }

    private static Render.Floor Floor(double top, double bottom, Render.Flags flags)
        => new(flags, 128, Sector, new(new(0, 0, 1), -top), new(new(0, 0, -1), bottom), 1, 1, 0);

    private static Render Create(Recorder host) => new(host, new Subsector(host, new Flat(99)));

    private sealed class Recorder : Render.Host, Subsector.Host
    {
        public Render.Floor? Active { get; private set; }
        public int ClipResets { get; private set; }
        public List<Plane> Heights { get; } = [];
        public List<Render.PlaneDraw> Planes { get; } = [];
        public List<Plane> Samples { get; } = [];
        public List<Hardware.Sector> BackSectors { get; } = [];
        public List<Subsector.DrawLine> Lines { get; } = [];
        public void SetFakeFloor(Render.Floor? floor) => Active = floor;
        public void NewClip(Render.Floor floor) => ClipResets++;
        public void AddHeight(Plane plane, Hardware.Sector front) => Heights.Add(plane);
        public (Table Map, int Light) GetPlaneLight(Hardware.Sector sector, Plane plane)
        {
            Samples.Add(plane);
            return (Map, 160);
        }
        public object FindPlane(Render.PlaneDraw request) { Planes.Add(request); return request; }
        public void AddLights(object plane, object section) { }
        public void RenderFakeBack(Subsector.Segment seg, int index, Hardware.Sector front, Hardware.Sector back)
            => BackSectors.Add(back);
        public void RenderLine(Subsector.DrawLine draw) => Lines.Add(draw);
        public Subsector.MiniBsp PreparePolyobjects(Subsector.Subsector sub) => throw new NotSupportedException();
        public void TraverseMiniBsp(Subsector.MiniBsp bsp, Action<Subsector.Subsector> render) => throw new NotSupportedException();
        public void MarkSectorDrawn(Hardware.Sector sector) => throw new NotSupportedException();
        public Subsector.PlaneLight GetPlaneLight(Hardware.Sector sector, Subsector.PlaneSide side) => throw new NotSupportedException();
        public object? ValidatePortal(Hardware.Sector sector, Subsector.PlaneSide side) => throw new NotSupportedException();
        public Table GetColorTable(Colormap map, uint color) => throw new NotSupportedException();
        public Table GetSpriteColorTable(Colormap map, uint color, bool noColor) => throw new NotSupportedException();
        public object FindPlane(Subsector.PlaneRequest plane) => throw new NotSupportedException();
        public void AddPlaneLights(object plane, object section) => throw new NotSupportedException();
        public void Add3DFloorPlanes(Subsector.Subsector sub, Hardware.Sector front, Table map, bool foggy,
            int ceilingLight, int floorLight) => throw new NotSupportedException();
        public void AddSprites(Hardware.Sector sector, int light, Flat.WaterSide side, bool foggy, Table map)
            => throw new NotSupportedException();
        public IEnumerable<object> ParticlesInSubsector(int index) => throw new NotSupportedException();
        public void ProjectParticle(object particle, Hardware.Sector sector, int light, Flat.WaterSide side, bool foggy)
            => throw new NotSupportedException();
        public void Add3DFloorLine(Subsector.Segment seg, Hardware.Sector front) => throw new NotSupportedException();
        public void RenderFarLine(Subsector.DrawLine draw) => throw new NotSupportedException();
    }
}
