using System.Numerics;
using HCDE.Playsim;
using static HCDE.Client.VmHardwareFloorWallBlocks1552Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Quad = HCDE.Client.VmHardwareDrawList1529Slice.Quad;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;
using Submission = HCDE.Client.VmHardwareWallSubmission1547Slice;
using Texture = HCDE.Client.VmHardwareWallTexture1550Slice;

namespace HCDE.Client.Tests;

public class VmHardwareFloorWallBlocks1552SliceTests
{
    private const FloorFlags Solid = FloorFlags.Exists | FloorFlags.RenderSides;
    private static readonly Texture.Part DefaultPart = new(Vector2.One, Vector2.Zero);
    private static readonly Part Upper = new(new Texture.Material(new Render.Texture(1, false, false, 64, 32), 64, 32, Vector2.One), DefaultPart);
    private static readonly Part Lower = Upper with { Material = Upper.Material! with { Texture = Upper.Material.Texture with { Id = 2 } } };
    private static readonly Part Middle = Upper with
    {
        Material = Upper.Material! with { Texture = Upper.Material.Texture with { Id = 3 } },
        Coordinates = new Texture.Part(Vector2.One, new(8, 4))
    };

    [Fact]
    public void BlockUsesSelectedMaterialAndOppositeSideLightmap()
    {
        var host = new Recorder();
        var processor = MakeProcessor(host);
        var context = MakeContext();
        processor.BuildFFBlock(context, MakeFloor(40, 24, Solid | FloorFlags.UpperTexture), 1, new Bounds(new(40), new(24)));
        processor.BuildFFBlock(context, MakeFloor(40, 24, Solid), 1, new Bounds(new(40), new(24)));
        Assert.Equal(new[] { 1, 3 }, host.Walls.Select(wall => wall.Texture!.Id));
        Assert.Equal(7, host.Walls[0].LightmapIndex);
        Assert.Equal(new Vector2(2.5f, 4), host.Walls[0].Coordinates.Lightmap.UpperLeft);
        Assert.Equal(new Vector2(3.5f, 8), host.Walls[0].Coordinates.Lightmap.LowerRight);
        Assert.Equal(new Vector2(0.25f, 0.0625f), host.Walls[0].Coordinates.Texture.UpperLeft);
        Assert.Equal(new Vector2(0.375f, 0.1875f), host.Walls[1].Coordinates.Texture.UpperLeft);
    }

    [Fact]
    public void FogBlockUsesPlaneLightAndIsSkippedInFullbright()
    {
        var host = new Recorder();
        var processor = MakeProcessor(host);
        var floor = MakeFloor(40, 24, Solid | FloorFlags.Fog | FloorFlags.Additive);
        processor.BuildFFBlock(MakeContext(), floor, 0, new Bounds(new(40), new(24)));
        var wall = Assert.Single(host.Walls);
        Assert.Equal(Render.Kind.Color, wall.Type);
        Assert.Null(wall.Texture);
        Assert.Equal(135, wall.LightLevel);
        Assert.Equal(0x123456u, wall.Map.Light);
        Assert.Equal(0u, wall.Map.Fade);
        Assert.Equal(ActorAlphaFactor.One, wall.Style.Destination);
        Assert.Equal(128 / 255f, wall.Alpha);
        host.FullbrightScene = true;
        processor.BuildFFBlock(MakeContext(), floor, 0, new Bounds(new(40), new(24)));
        Assert.Single(host.Walls);
    }

    [Fact]
    public void MatchingLiquidFrontFloorRemovesOverlapLeavingTwoSpans()
    {
        var host = new Recorder();
        var processor = MakeProcessor(host);
        const FloorFlags Liquid = Solid | FloorFlags.Swimmable | FloorFlags.Translucent;
        var floor = MakeFloor(40, 8, Liquid);
        var front = new[] { MakeFloor(38, 36, Solid), MakeFloor(32, 20, Liquid) };
        processor.ClipFFloors(MakeContext(), floor, 0, front, new Bounds(new(40), new(8)));
        Assert.Equal(new[] { new Bounds(new(40), new(32)), new Bounds(new(20), new(8)) },
            host.Walls.Select(wall => new Bounds(wall.Top, wall.Bottom)));
        Assert.All(host.Walls, wall => Assert.True(wall.TranslucentGeometry));
    }

    [Fact]
    public void InverseFloorsFillGapsAroundBackFloorAndIgnoreSoftwareOnlyVolume()
    {
        var host = new Recorder();
        var processor = MakeProcessor(host);
        var front = new[]
        {
            MakeFloor(55, 45, Solid | FloorFlags.AllSides | FloorFlags.ThisInside),
            MakeFloor(55, 46, Solid | FloorFlags.InvertSides | FloorFlags.UpperTexture),
            MakeFloor(15, 5, Solid | FloorFlags.AllSides | FloorFlags.LowerTexture)
        };
        var back = new[] { MakeFloor(40, 20, Solid) };
        processor.DoFFloorBlocks(MakeContext(), front, back, new Bounds(new(50), new(8)), new Bounds(new(60), new(3)));
        Assert.Equal(new[] { 1, 3, 2 }, host.Walls.Select(wall => wall.Texture!.Id));
        Assert.Equal(new[] { new Bounds(new(50), new(46)), new Bounds(new(40), new(20)), new Bounds(new(15), new(8)) },
            host.Walls.Select(wall => new Bounds(wall.Top, wall.Bottom)));
        Assert.Equal(new Vector2(1, 11), GetPlanePos(MakeContext(), new Plane(new(-1, 0, 1), -1)));
    }

    private static Floor MakeFloor(float top, float bottom, FloorFlags flags) =>
        new(flags, new Plane(new(0, 0, 1), -top), new Plane(new(0, 0, 1), -bottom), top, 128, Middle);

    private static WallContext MakeContext()
    {
        var lightmap = new Texture.Lightmap(7, new Quad(new(2, 6), new(2, 4), new(4, 5), new(4, 8)));
        var wall = new Render.Wall
        {
            Front = new(new(new(0, 0, 1), -80), new(new(0, 0, 1), 0)), End = new(10, 0, 0),
            Coordinates = new(0.25f, 0.75f, default, default)
        };
        return new WallContext(wall, new Submission.Segment(0, false, null, 0, Vector2.Zero, new(10, 0)),
            default, new(10, 0, 0), new Side(Upper, Lower, new Texture.Part(Vector2.One, new(0, 2)), 64, false, true,
                null, [null, null, null, null, null, lightmap]), new(), []);
    }

    private static VmHardwareFloorWallBlocks1552Slice MakeProcessor(Recorder host)
    {
        var submission = new VmHardwareWallSubmission1547Slice(host);
        return new VmHardwareFloorWallBlocks1552Slice(submission, new(submission, true, 0), host);
    }

    private sealed class Recorder : Host, Submission.Host
    {
        public bool FullbrightScene { get; set; }
        public bool FrontIsSkybox => false;
        public int LightLevelOffset => 0;
        public bool LightAdditiveSurfaces => false;
        public bool HasDrawInfo => true;
        public bool HasDynamicLights => false;
        public bool PersistentBuffers => true;
        public Vector2 ViewPosition => Vector2.Zero;
        public List<Render.Wall> Walls { get; } = [];
        public VmHwFlat1471Slice.PlaneLight GetTopPlaneLight(Floor floor) => new(135, new(0xffffff, 0x123456, 0, 0, 0), false);
        public IReadOnlyList<Submission.LightNode?> GetSectionLights(int index) => [];
        public IReadOnlyList<Submission.LightNode?> GetSideLights(int index) => [];
        public int UploadLights(VmDynLight1252 data) => -1;
        public bool IsMasked(Render.Texture texture) => false;
        public Render.Geometry MakeVertices(Render.Wall wall, bool translucent) => default;
        public void ProcessDecals(Render.Wall wall) { }
        public void AddWall(Submission.Submission submission) => Walls.Add(submission.Wall);
    }
}
