using System.Numerics;
using static HCDE.Client.VmHardwareWallPortal1548Slice;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Portal = HCDE.Client.VmHardwareSceneSetup1526Slice.Portal;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;

namespace HCDE.Client.Tests;

public class VmHardwareWallPortal1548SliceTests
{
    private static readonly Colormap Map = new(0xabcdfe, 0x001122, 2, 3, 4);
    private static readonly Colormap BandMap = new(0x554433, 0x998877, 6, 7, 8);

    [Fact]
    public void HorizonSlicesAtViewHeightAndRetainsFogWithBandLighting()
    {
        var host = new Recorder();
        var renderer = new VmHardwareWallPortal1548Slice(host);
        var sector = MakeSector();
        Assert.True(renderer.DoHorizon(MakeWall(), sector));
        Assert.True(renderer.DoHorizon(MakeWall(), sector with { }));
        Assert.Equal(2, host.Registered.Count);
        Assert.Equal(4, host.Boundaries.Count);
        var ceiling = Assert.IsType<Horizon>(host.Registered[0]!.Source);
        var floor = Assert.IsType<Horizon>(host.Registered[1]!.Source);
        Assert.Equal(180, ceiling.LightLevel);
        Assert.Equal(100, floor.LightLevel);
        Assert.Equal(new Colormap(BandMap.Light, Map.Fade, BandMap.Desaturation, BandMap.BlendFactor, Map.FogDensity), floor.Map);
        Assert.Equal(new Vector2(20), host.Boundaries[0].Wall.Top);
        Assert.Equal(new Vector2(8), host.Boundaries[0].Wall.Bottom);
        Assert.Equal(new Vector2(8), host.Boundaries[1].Wall.Top);
        Assert.Equal(Vector2.Zero, host.Boundaries[1].Wall.Bottom);
    }

    [Fact]
    public void HorizonUsesSkyPathAndDefersWholeSpanWithoutView()
    {
        var host = new Recorder();
        var renderer = new VmHardwareWallPortal1548Slice(host);
        var sector = MakeSector() with { Ceiling = MakeSector().Ceiling with { Surface = new(9, new(new(0, 0, -1), 20)) } };
        renderer.DoHorizon(MakeWall(), sector);
        Assert.Equal(Sky.PlaneSide.Ceiling, Assert.Single(host.Skies).Side);
        Assert.Single(host.Boundaries);
        host.CurrentView = null;
        renderer.DoHorizon(MakeWall(), sector);
        Deferred deferred = Assert.Single(host.Deferred);
        Assert.Equal(Kind.Horizon, deferred.Kind);
        Assert.Equal(new Vector2(20), deferred.Wall.Top);
        Assert.Equal(Vector2.Zero, deferred.Wall.Bottom);
    }

    [Fact]
    public void LinkedPortalProcessesDestinationOnlyOnCreationAndMarksPlaneCaps()
    {
        var host = new Recorder();
        var renderer = new VmHardwareWallPortal1548Slice(host);
        var destination = new object();
        var source = new Source(LinePortal: new LinePortal(new object(), destination));
        var wall = MakeWall();
        renderer.PutPortal(wall, Kind.LineToLine, source, Sky.PlaneSide.Floor);
        renderer.PutPortal(wall, Kind.LineToLine, source, Sky.PlaneSide.Ceiling);
        Assert.Same(destination, Assert.Single(host.ActorGroups));
        Assert.Single(host.Registered);
        Assert.Equal(new[] { Sky.PlaneSide.Floor, Sky.PlaneSide.Ceiling }, host.Planes);
        Assert.Equal(0, wall.Vertices.Count);
        Assert.All(host.Boundaries, b => Assert.Equal(4, b.Wall.Vertices.Count));
    }

    [Fact]
    public void MirrorsAndSkyboxesFollowTheirRegistrationRules()
    {
        var host = new Recorder
        {
            CurrentView = new View(default, new(0, 0, 1), true, 0, false)
        };
        var renderer = new VmHardwareWallPortal1548Slice(host);
        renderer.PutPortal(MakeWall(), Kind.PlaneMirror, new Source(PlaneMirror: new(new(0, 0, 1), 0)));
        Assert.Empty(host.Registered);
        renderer.PutPortal(MakeWall(), Kind.PlaneMirror, new Source(PlaneMirror: new(new(0, 0, -1), 0)));
        renderer.PutPortal(MakeWall(), Kind.Mirror, new Source(MirrorLine: new object()));
        renderer.PutPortal(MakeWall(), Kind.Skybox, new Source(SectorPortal: new SectorPortal(new object(), false)));
        renderer.PutPortal(MakeWall(), Kind.Skybox, new Source(SectorPortal: new SectorPortal(new object(), true)));
        Assert.Equal(new[] { Kind.PlaneMirror, Kind.Mirror, Kind.EternityHorizon, Kind.Skybox }, host.Created);
        Assert.Equal(3, host.Registered.Count);
        Assert.Equal(Render.Kind.Mirror, Assert.Single(host.Mirrors).Type);
        Assert.Equal(4, host.Boundaries.Count);
    }

    private static Render.Wall MakeWall() => new() { Front = new(new(new(0, 0, -1), 20), new(new(0, 0, 1), 0)) };

    private static HorizonSector MakeSector() => new(
        new HorizonSurface(new(1, new(new(0, 0, 1), 0)), 0, 100, true, 0x112233),
        new HorizonSurface(new(2, new(new(0, 0, -1), 20)), 20, 120, false, 0x445566), Map, true);

    private sealed class Recorder : Host
    {
        public View? CurrentView { get; set; } = new View(new(0, 0, 8), default, false, 0, false);
        public bool MirrorEnvironmentMap => true;
        public int SkyFlat => 9;
        public int LightLevelOffset => 0;
        public List<Portal?> Registered { get; } = [];
        public IReadOnlyList<Portal?> Portals => Registered;
        public List<Kind> Created { get; } = [];
        public List<(Portal Portal, Render.Wall Wall)> Boundaries { get; } = [];
        public List<Sky.PlaneSide> Planes { get; } = [];
        public List<object> ActorGroups { get; } = [];
        public List<Render.Wall> Mirrors { get; } = [];
        public List<Deferred> Deferred { get; } = [];
        public List<(Render.Wall Wall, Sky.PlaneSide Side)> Skies { get; } = [];
        public Render.Geometry MakeVertices(Render.Wall wall) => new(2, 4);
        public object CreatePortal(Kind kind, object source)
        {
            Created.Add(kind);
            return new object();
        }
        public void AddPortal(Portal portal) => Registered.Add(portal);
        public void AddBoundary(Portal portal, Render.Wall wall) => Boundaries.Add((portal, wall));
        public void MarkPlane(Portal portal, Sky.PlaneSide side) => Planes.Add(side);
        public void AddMirrorSurface(Render.Wall wall) => Mirrors.Add(wall);
        public void ProcessPortalActors(object destinationGroup) => ActorGroups.Add(destinationGroup);
        public void AddDeferredPortal(Deferred portal) => Deferred.Add(portal);
        public void SubmitSkyPlane(Render.Wall wall, HorizonSector sector, Sky.PlaneSide side) => Skies.Add((wall with { }, side));
        public VmHwFlat1471Slice.PlaneLight GetPlaneLight(HorizonSector sector, Sky.PlaneSide side) => new(180, BandMap, true);
    }
}
