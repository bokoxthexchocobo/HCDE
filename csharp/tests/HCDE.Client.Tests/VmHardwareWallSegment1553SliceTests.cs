using System.Numerics;
using HCDE.Playsim;
using static HCDE.Client.VmHardwareWallSegment1553Slice;
using Blocks = HCDE.Client.VmHardwareFloorWallBlocks1552Slice;
using Mid = HCDE.Client.VmHardwareWallMidTexture1551Slice;
using Portal = HCDE.Client.VmHardwareSceneSetup1526Slice.Portal;
using Portals = HCDE.Client.VmHardwareWallPortal1548Slice;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;
using Submission = HCDE.Client.VmHardwareWallSubmission1547Slice;
using Texture = HCDE.Client.VmHardwareWallTexture1550Slice;

namespace HCDE.Client.Tests;

public class VmHardwareWallSegment1553SliceTests
{
    [Fact]
    public void TwoSidedSegmentDispatchesUpperMiddleAndLowerWithTierLighting()
    {
        Sector front = MakeSector(1, 40, 0);
        Sector back = MakeSector(2, 30, 8);
        var host = new Recorder(front, back);
        var segment = MakeSegment(front, back);
        MakeProcessor(host).Process(segment, front, back, new());
        Assert.Equal(new[] { "top", "bottom" }, host.SkyCalls);
        Assert.Equal(new[] { Render.Kind.Top, Render.Kind.Middle, Render.Kind.Bottom }, host.Walls.Select(w => w.Type));
        Assert.Equal(new[] { 101, 102, 103 }, host.Walls.Select(w => w.LightLevel));
        Assert.Equal(new[] { new Vector2(40), new Vector2(30), new Vector2(8) }, host.Walls.Select(w => w.Top));
        Assert.Equal(new[] { new Vector2(30), new Vector2(8), Vector2.Zero }, host.Walls.Select(w => w.Bottom));
        Assert.Equal(0, CalcRelLight(255, 253, 16));
        Assert.Equal(-14, CalcRelLight(250, 200, -20));
    }

    [Fact]
    public void PolyobjectUsesSegmentFractionsAndActualSectorForAlignment()
    {
        Sector front = MakeSector(1, 40, 0);
        Sector back = MakeSector(2, 30, 8);
        Sector actualFront = MakeSector(3, 60, 0);
        var host = new Recorder(front, back);
        var basic = MakeSegment(front, back);
        var segment = basic with
        {
            Side = basic.Side with { Polyobject = true },
            Start = new Vertex(new(2, 0, 0)), End = new Vertex(new(8, 0, 0)), ActualFront = actualFront
        };
        MakeProcessor(host).Process(segment, front, back, new());
        Render.Wall top = host.Walls[0];
        Assert.Equal(2, top.Start.X);
        Assert.Equal(8, top.End.X);
        Assert.Equal(0.2f, top.Coordinates.LeftFraction);
        Assert.Equal(0.8f, top.Coordinates.RightFraction);
        Assert.Equal(new Vector2(60), top.Top);
        Assert.Empty(host.RealSectorLookups);
    }

    [Fact]
    public void OneSidedPortalBypassesTextureAndUsesFullFrontSpan()
    {
        Sector front = MakeSector(1, 40, 0);
        var host = new Recorder(front);
        var basic = MakeSegment(front, null);
        var segment = basic with { Line = basic.Line with { VisualPortal = true, Portal = new Portals.LinePortal(new object(), null) } };
        MakeProcessor(host).Process(segment, front, null, new());
        Assert.Single(host.SkyCalls, x => x == "normal");
        Assert.Empty(host.Walls);
        var portal = Assert.Single(host.Boundaries);
        Assert.Equal(new Vector2(40), portal.Top);
        Assert.Equal(Vector2.Zero, portal.Bottom);
        Assert.Equal(2, host.Recalculated);
    }

    [Fact]
    public void MissingTexturesQueueRepairsOnlyForAValidPartner()
    {
        Sector front = MakeSector(1, 40, 0);
        Sector back = MakeSector(2, 30, 8);
        var host = new Recorder(front, back) { HasTextures = false };
        var segment = MakeSegment(front, back);
        var processor = MakeProcessor(host);
        processor.Process(segment with { HasValidPartner = false }, front, back, new());
        Assert.Empty(host.Repairs);
        processor.Process(segment, front, back, new());
        Assert.Equal(new[] { (Render.Tier.Top, 30f), (Render.Tier.Bottom, 8f) }, host.Repairs);
        Assert.Empty(host.Walls);
    }

    private static Sector MakeSector(int id, float ceiling, float floor) =>
        new(id, new Portals.HorizonSector(new(new(10, new(new(0, 0, 1), -floor)), floor, 100, false, 0),
            new(new(11, new(new(0, 0, -1), ceiling)), ceiling, 100, false, 0), new(0xffffff, 0, 0, 0, 0), false),
            100, false, false, [], []);

    private static Segment MakeSegment(Sector front, Sector? back)
    {
        var first = new Vertex(new(0, 0, 0), true);
        var second = new Vertex(new(10, 0, 0), true);
        var line = new Line(first, second, new object(), true, false, false, false, false, false, false, 1,
            false, false, false, false, Alignment.Absolute, null);
        var part = new Texture.Part(Vector2.One, Vector2.Zero);
        var side = new Side(1, true, false, 10, new Part(1, part), new Part(2, part), new Part(3, part), false, null, null, false);
        return new Segment(line, side, first, second, front, back, null, null, null, 0, true, null);
    }

    private static VmHardwareWallSegment1553Slice MakeProcessor(Recorder host)
    {
        var submission = new VmHardwareWallSubmission1547Slice(host);
        var splitter = new VmHardwareWallSplit1549Slice(submission, true, 0);
        var portals = new VmHardwareWallPortal1548Slice(host);
        return new VmHardwareWallSegment1553Slice(new(submission, splitter, portals), new(submission, splitter),
            new(submission, splitter, host), portals, host);
    }

    private sealed class Recorder(params Sector[] sectors) : Host, Submission.Host, Portals.Host, Blocks.Host
    {
        public bool HasTextures { get; init; } = true;
        public int SkyFlat => 99;
        public int LightLevelOffset => 0;
        public bool Seamless => true;
        public bool Fullbright => false;
        public bool FullbrightScene => Fullbright;
        public bool HasFadeTable => false;
        public bool ForceWorldPanning => false;
        public bool MaskedMidTextureCompatibility => false;
        public bool MirrorsEnabled => true;
        public bool DisableMirrors => false;
        public bool FrontIsSkybox => false;
        public List<int> RealSectorLookups { get; } = [];
        public List<string> SkyCalls { get; } = [];
        public List<(Render.Tier, float)> Repairs { get; } = [];
        public List<Render.Wall> Walls { get; } = [];
        public List<Render.Wall> Boundaries { get; } = [];
        public List<Portal?> PortalList { get; } = [];
        public int Recalculated { get; private set; }
        public Sector GetRealSector(int id)
        {
            RealSectorLookups.Add(id);
            return sectors.Single(s => s.Id == id);
        }
        public Texture.Material? FindTexture(int id, bool resolveReplacement) =>
            HasTextures ? new Texture.Material(new Render.Texture(id, false, false, 64, 64), 64, 64, Vector2.One) : null;
        public Texture.Material? FindRawTexture(Texture.Material replacement) => null;
        public IReadOnlyList<Mid.Volume> GetVisibleAreas(Texture.Material texture) => [];
        public (int Level, int Relative) GetSideLighting(Side side, Render.Tier tier, bool foggy, int level) => (level + (int)tier, 3);
        public (Vector4 Top, Vector4 Bottom)? GetGlow(Sector sector) => null;
        public Skew GetDefaultSkew(Render.Tier tier) => Skew.Default;
        public void RecalculateVertexHeights(Vertex vertex) => Recalculated++;
        public void SkyNormal(Render.Wall wall, Sector front) => SkyCalls.Add("normal");
        public void SkyTop(Render.Wall wall, Segment segment, Sector front, Sector back) => SkyCalls.Add("top");
        public void SkyBottom(Render.Wall wall, Segment segment, Sector front, Sector back) => SkyCalls.Add("bottom");
        public void SkyLine(Render.Wall wall, Sector front, Line line) => SkyCalls.Add("line");
        public bool CheckFog(Sector front, Sector? back) => false;
        public void AddMissingTexture(Segment segment, Render.Tier tier, float height) => Repairs.Add((tier, height));
        public VmHwFlat1471Slice.PlaneLight GetTopPlaneLight(Blocks.Floor floor) => default;
        public bool LightAdditiveSurfaces => false;
        public bool HasDrawInfo => true;
        public bool HasDynamicLights => false;
        public bool PersistentBuffers => true;
        public Vector2 ViewPosition => default;
        public IReadOnlyList<Submission.LightNode?> GetSectionLights(int index) => [];
        public IReadOnlyList<Submission.LightNode?> GetSideLights(int index) => [];
        public int UploadLights(VmDynLight1252 data) => -1;
        public bool IsMasked(Render.Texture texture) => false;
        public Render.Geometry MakeVertices(Render.Wall wall, bool translucent) => default;
        public void ProcessDecals(Render.Wall wall) { }
        public void AddWall(Submission.Submission submission) => Walls.Add(submission.Wall);
        public Portals.View? CurrentView => new Portals.View(default, default, false, 0, false);
        public bool MirrorEnvironmentMap => false;
        public IReadOnlyList<Portal?> Portals => PortalList;
        public Render.Geometry MakeVertices(Render.Wall wall) => new(1, 4);
        public object CreatePortal(Portals.Kind kind, object source) => new object();
        public void AddPortal(Portal portal) => PortalList.Add(portal);
        public void AddBoundary(Portal portal, Render.Wall wall) => Boundaries.Add(wall);
        public void MarkPlane(Portal portal, Sky.PlaneSide side) { }
        public void AddMirrorSurface(Render.Wall wall) { }
        public void ProcessPortalActors(object destinationGroup) { }
        public void AddDeferredPortal(Portals.Deferred portal) { }
        public void SubmitSkyPlane(Render.Wall wall, Portals.HorizonSector sector, Sky.PlaneSide side) { }
        public VmHwFlat1471Slice.PlaneLight GetPlaneLight(Portals.HorizonSector sector, Sky.PlaneSide side) => default;
    }
}
