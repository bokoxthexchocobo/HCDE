using System.Numerics;
using HCDE.Playsim;
using static HCDE.Client.VmHardwareWallTexture1550Slice;
using Portal = HCDE.Client.VmHardwareSceneSetup1526Slice.Portal;
using Portals = HCDE.Client.VmHardwareWallPortal1548Slice;
using Quad = HCDE.Client.VmHardwareDrawList1529Slice.Quad;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;
using Split = HCDE.Client.VmHardwareWallSplit1549Slice;
using Submission = HCDE.Client.VmHardwareWallSubmission1547Slice;

namespace HCDE.Client.Tests;

public class VmHardwareWallTexture1550SliceTests
{
    private static readonly Render.Texture Texture = new(1, false, false, 64, 32);
    private static readonly Material Material = new(Texture, 64, 32, Vector2.One);
    private static readonly Part DefaultPart = new(Vector2.One, Vector2.Zero);
    private static readonly Submission.Segment Segment = new(1, false, null, 0, Vector2.Zero, new(10, 0));
    private static readonly Quad LightUv = new(new(0, 4), new(0, 1), new(1, 3), new(1, 8));

    [Fact]
    public void ScaleAndPanningMatchTextureDimensionsAndHardwareCanvasFlip()
    {
        var material = Material with { Scale = new(2, 2), HardwareCanvas = true };
        var part = new Part(new(2, 2), default);
        var info = GetTexCoordInfo(material, part, false);
        Assert.Equal(new TextureInfo(16, -8, new(4, -4), false, true), info);
        Assert.Equal(2, info.TextureOffset(8));
        Assert.Equal(3, info.RowOffset(12));
        Assert.Equal(8, GetTexCoordInfo(material, part, true).TextureOffset(8));
        var wall = SetWallCoordinates(MakeWall(), info, null, null, new(8), Vector2.Zero, 8, 0, 0);
        Assert.Equal(1, wall.Coordinates.Texture.UpperLeft.Y);
        Assert.Equal(0, wall.Coordinates.Texture.LowerLeft.Y);
        Assert.Same(wall, CheckTexturePosition(wall, info, true));
    }

    [Fact]
    public void ClippedWallEdgesPreserveTextureAndLightmapFractions()
    {
        var info = GetTexCoordInfo(Material, DefaultPart, false);
        var lightmap = new Lightmap(9, LightUv);
        var left = SetWallCoordinates(MakeWall(), info, 64, lightmap, new(-2, 2), Vector2.Zero, 8, 0, 2);
        Assert.Equal(5, left.Start.X);
        Assert.Equal(0.5f, left.Coordinates.LeftFraction);
        Assert.Equal(9, left.LightmapIndex);
        Assert.Equal(new Vector2(0.5f, 2), left.Coordinates.Lightmap.UpperLeft);
        Assert.Equal(new Vector2(0.5f, 6), left.Coordinates.Lightmap.LowerLeft);
        Assert.Equal(new Vector2(1, 0.25f), left.Coordinates.Texture.UpperRight);
        var right = SetWallCoordinates(MakeWall(), info, 64, lightmap, new(2, -2), Vector2.Zero, 8, 0, 2);
        Assert.Equal(5, right.End.X);
        Assert.Equal(new Vector2(0.5f, 4), right.Coordinates.Lightmap.UpperRight);
        Assert.Equal(new Vector2(0.5f, 10), right.Coordinates.Lightmap.LowerRight);
    }

    [Fact]
    public void SkyboxAndNegativeScaleClampUsingTheCorrectEdges()
    {
        var coordinates = new Quad(new(10, -3), new(10, -2), new(11, -2), new(11, -3));
        var wall = MakeWall() with { Coordinates = new Split.Coordinates(0, 1, coordinates, default) };
        var normalized = CheckTexturePosition(wall, new TextureInfo(64, -32, new(1, -1), false, false), true);
        Assert.Equal(3, normalized.MaterialClamp);
        Assert.True(normalized.ClampY);
        Assert.Equal(new Vector2(0, 1), normalized.Coordinates.Texture.UpperLeft);
        Assert.Equal(new Vector2(1, 0), normalized.Coordinates.Texture.LowerRight);
    }

    [Fact]
    public void DoTextureUsesPeggedReferenceSelectedLightmapAndSectionBands()
    {
        var host = new Recorder();
        var processor = MakeProcessor(host);
        var side = new Side(64, new Part(Vector2.One, new(16, 8)), DefaultPart, DefaultPart, false,
            [new Lightmap(12, LightUv)]);
        var surface = new Surface(new(20), new(10), 20, 10, true, 6, 0);
        Split.Band[] bands = [new(new(new(new(0, 0, 1), 0), new(160, new(0x777777, 0, 0, 0, 0), false), true), false)];
        var scene = new Scene(false, false, false, false, null, [], bands);
        processor.DoTexture(MakeWall(), Segment, new(), Render.Kind.Top, Material, side, surface, scene);
        var wall = Assert.Single(host.Walls);
        Assert.Equal(12, wall.LightmapIndex);
        Assert.Equal(160, wall.LightLevel);
        Assert.Equal(new Vector2(0.25f, 0.75f), wall.Coordinates.Texture.UpperLeft);
        Assert.Equal(new Vector2(1.25f, 1.0625f), wall.Coordinates.Texture.LowerRight);
    }

    [Fact]
    public void DoTextureRoutesOneSidedMirrorToPortalBeforeUvNormalization()
    {
        var host = new Recorder();
        var processor = MakeProcessor(host);
        var side = new Side(10, DefaultPart, new(Vector2.One, new(0, 96)), DefaultPart, false, null);
        var surface = new Surface(new(16), Vector2.Zero, 16, 0, false, 0, 0);
        var source = new object();
        var scene = new Scene(false, false, true, false, source, []);
        processor.DoTexture(MakeWall(), Segment, new(), Render.Kind.SingleSided, Material, side, surface, scene);
        Assert.Empty(host.Walls);
        Assert.Equal(3, Assert.Single(host.Boundaries).Coordinates.Texture.UpperLeft.Y);
        Assert.Same(source, Assert.Single(host.Portals)!.Source);
    }

    private static Render.Wall MakeWall() => new()
    {
        Texture = Texture, End = new(10, 0, 0), Front = new(new(new(0, 0, 1), -20), new(new(0, 0, 1), 0))
    };

    private static VmHardwareWallTexture1550Slice MakeProcessor(Recorder host)
    {
        var submission = new VmHardwareWallSubmission1547Slice(host);
        return new VmHardwareWallTexture1550Slice(submission, new Split(submission, true, 0), new Portals(host));
    }

    private sealed class Recorder : Submission.Host, Portals.Host
    {
        public bool LightAdditiveSurfaces => false;
        public bool HasDrawInfo => true;
        public bool FullbrightScene => false;
        public bool HasDynamicLights => false;
        public bool PersistentBuffers => true;
        public Vector2 ViewPosition => Vector2.Zero;
        public Portals.View? CurrentView => new Portals.View(default, default, false, 0, false);
        public bool MirrorEnvironmentMap => false;
        public int SkyFlat => 0;
        public int LightLevelOffset => 0;
        public List<Render.Wall> Walls { get; } = [];
        public List<Render.Wall> Boundaries { get; } = [];
        public List<Portal?> Portals { get; } = [];
        IReadOnlyList<Portal?> Portals.Host.Portals => Portals;
        public IReadOnlyList<Submission.LightNode?> GetSectionLights(int index) => [];
        public IReadOnlyList<Submission.LightNode?> GetSideLights(int index) => [];
        public int UploadLights(VmDynLight1252 data) => -1;
        public bool IsMasked(Render.Texture texture) => false;
        public Render.Geometry MakeVertices(Render.Wall wall, bool translucent) => default;
        public void ProcessDecals(Render.Wall wall) { }
        public void AddWall(Submission.Submission submission) => Walls.Add(submission.Wall);
        public Render.Geometry MakeVertices(Render.Wall wall) => new(1, 4);
        public object CreatePortal(Portals.Kind kind, object source) => new object();
        public void AddPortal(Portal portal) => Portals.Add(portal);
        public void AddBoundary(Portal portal, Render.Wall wall) => Boundaries.Add(wall);
        public void MarkPlane(Portal portal, Sky.PlaneSide side) { }
        public void AddMirrorSurface(Render.Wall wall) { }
        public void ProcessPortalActors(object destinationGroup) { }
        public void AddDeferredPortal(Portals.Deferred portal) { }
        public void SubmitSkyPlane(Render.Wall wall, Portals.HorizonSector sector, Sky.PlaneSide side) { }
        public VmHwFlat1471Slice.PlaneLight GetPlaneLight(Portals.HorizonSector sector, Sky.PlaneSide side) => default;
    }
}
