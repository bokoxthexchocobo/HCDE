using Bsp = HCDE.Client.VmSwOpaqueBsp1498Slice;
using Flat = HCDE.Client.VmSwFakeFlat1497Slice;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Hardware = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Render = HCDE.Client.VmSwOpaqueSubsector1499Slice;
using Table = HCDE.Client.VmSwDynamicColormap1476Slice.Table;

namespace HCDE.Client.Tests;

public class VmSwOpaqueSubsector1499SliceTests
{
    private static readonly Table FullNormal = new(0, 0, 0, null);
    private static readonly Hardware.Sector Sector = new(0,
        new(new(new(0, 0, 1), 0), 1, 0, default, 100, 0, 0, 0, []),
        new(new(new(0, 0, -1), 20), 99, 20, default, 140, 4, 0, 0, []),
        0, 0, 120, new(10, 1, 0, 0, 0), [30u, 40u]);
    private static readonly Render.View View = new(new(0, 0, 8), Sector, 99, 1, false, false,
        -1, false, true, 100, FullNormal);
    private static readonly Render.Segment Regular = new(new(1, 0, 0), new(2, 0, 0), true, false);
    private static readonly Render.Segment Poly = Regular with { Polyobject = true };
    private static readonly Render.Segment Far = new(new(20, 0, 0), new(30, 0, 0), true, false);

    [Fact]
    public void SubsectorKeepsTransferredSpriteLightAndUsesBandLightForPlanes()
    {
        var host = new Recorder();
        var state = State();
        new Render(host, new Flat(99)).RenderSubsector(View, Subsector(0, [Regular, Poly, Far]), state);
        Assert.Equal(new[] { 140, 72 }, host.Planes.Select(plane => plane.LightLevel));
        Assert.Equal(new uint[] { 40, 30 }, host.Planes.Select(plane => plane.Colormap.Color));
        Assert.All(host.Planes, plane => Assert.True(plane.Foggy));
        Assert.Equal((140, 72), host.FloorPassLights);
        Assert.Equal(140, host.SpriteLight);
        Assert.Equal(120, host.ParticleLight);
        Assert.True(host.NoColoredLighting);
        Assert.Same(Regular, Assert.Single(host.Lines).Segment);
        Assert.Same(Far, Assert.Single(host.FarLines).Segment);
        Assert.Equal(0u, Assert.Single(state.SubsectorDepths));
        Assert.Equal(new[] { 0 }, state.PvsSubsectors);
        Assert.Null(state.InSubsector);
    }

    [Fact]
    public void PolyobjectLeafInheritsOuterSubsectorAndSkipsParticleLookup()
    {
        var host = new Recorder { Mini = new(Subsector(4, [Poly]), 1) };
        var state = State();
        new Render(host, new Flat(99)).RenderSubsector(View, Subsector(0, []) with { HasPolyobjects = true }, state);
        Assert.Equal(1, host.Traversals);
        Assert.Equal(new[] { 0 }, state.PvsSubsectors);
        Assert.Equal(0, Assert.Single(host.Lines).OuterSubsector);
        Assert.Equal(0, host.ParticleQueries);
        Assert.Null(state.InSubsector);
    }

    [Fact]
    public void FakeLoopOnlyDispatchesSidedNonpolyobjectSegments()
    {
        var host = new Recorder();
        var renderer = new Render(host, new Flat(99));
        var floor = new object();
        renderer.FakeDrawLoop(Subsector(0, [Regular, Poly, Regular with { HasSide = false }]), 0, Sector,
            floor, null, Render.Pass.FakeFloor);
        var draw = Assert.Single(host.Lines);
        Assert.Same(Regular, draw.Segment);
        Assert.Same(floor, draw.FloorPlane);
        Assert.Equal(Render.Pass.FakeFloor, draw.Pass);
        Assert.Equal(0, host.FloorLineCount);
    }

    private static Render.Subsector Subsector(int index, IReadOnlyList<Render.Segment> segments)
        => new(index, Sector, new object(), segments, false, true, 0, 1, 1, 55);

    private static Bsp.SceneState State()
    {
        var state = new Bsp.SceneState();
        state.SubsectorDepths.Add(uint.MaxValue);
        return state;
    }

    private sealed class Recorder : Render.Host
    {
        public Render.MiniBsp? Mini { get; init; }
        public int Traversals { get; private set; }
        public int ParticleQueries { get; private set; }
        public int ParticleLight { get; private set; }
        public int SpriteLight { get; private set; }
        public int FloorLineCount { get; private set; }
        public (int, int) FloorPassLights { get; private set; }
        public bool NoColoredLighting { get; private set; }
        public List<Render.PlaneRequest> Planes { get; } = [];
        public List<Render.DrawLine> Lines { get; } = [];
        public List<Render.DrawLine> FarLines { get; } = [];
        public Render.MiniBsp PreparePolyobjects(Render.Subsector subsector) => Mini!;
        public void TraverseMiniBsp(Render.MiniBsp bsp, Action<Render.Subsector> render)
        {
            Traversals++;
            render(bsp.First);
        }
        public void MarkSectorDrawn(Hardware.Sector sector) { }
        public Render.PlaneLight GetPlaneLight(Hardware.Sector front, Render.PlaneSide side)
            => new(front.Colormap, 72, side == Render.PlaneSide.Ceiling);
        public object? ValidatePortal(Hardware.Sector front, Render.PlaneSide side) => null;
        public Table GetColorTable(Colormap colormap, uint specialColor) => new(specialColor, 0, 0, null);
        public Table GetSpriteColorTable(Colormap colormap, uint specialColor, bool noColoredLighting)
        {
            NoColoredLighting = noColoredLighting;
            return GetColorTable(colormap, specialColor);
        }
        public object FindPlane(Render.PlaneRequest plane) { Planes.Add(plane); return plane; }
        public void AddPlaneLights(object plane, object section) { }
        public void Add3DFloorPlanes(Render.Subsector subsector, Hardware.Sector front, Table colormap,
            bool foggy, int ceilingLight, int floorLight) => FloorPassLights = (ceilingLight, floorLight);
        public void AddSprites(Hardware.Sector sector, int light, Flat.WaterSide side, bool foggy, Table colormap)
            => SpriteLight = light;
        public IEnumerable<object> ParticlesInSubsector(int index)
        {
            ParticleQueries++;
            yield return new object();
        }
        public void ProjectParticle(object particle, Hardware.Sector sector, int light, Flat.WaterSide side, bool foggy)
            => ParticleLight = light;
        public void Add3DFloorLine(Render.Segment segment, Hardware.Sector front) => FloorLineCount++;
        public void RenderLine(Render.DrawLine line) => Lines.Add(line);
        public void RenderFarLine(Render.DrawLine line) => FarLines.Add(line);
    }
}
