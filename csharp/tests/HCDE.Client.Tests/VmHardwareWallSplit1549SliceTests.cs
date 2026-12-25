using System.Numerics;
using HCDE.Playsim;
using static HCDE.Client.VmHardwareWallSplit1549Slice;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Quad = HCDE.Client.VmHardwareDrawList1529Slice.Quad;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;
using Submission = HCDE.Client.VmHardwareWallSubmission1547Slice;

namespace HCDE.Client.Tests;

public class VmHardwareWallSplit1549SliceTests
{
    private static readonly Submission.Segment Segment = new(1, false, null, 0, Vector2.Zero, new(10, 0));
    private static readonly Colormap Original = new(0xffffff, 0x101010, 0, 0, 2);
    private static readonly Colormap Upper = new(0xabcdef, 0x222222, 1, 2, 3);
    private static readonly Colormap Lower = new(0x443322, 0x333333, 3, 2, 1);
    private static readonly Quad Texture = new(new(0, 1), new(0, 0), new(1, 0), new(1, 1));
    private static readonly Quad Lightmap = new(new(2, 8), new(2, 4), new(4, 4), new(4, 8));

    [Fact]
    public void HorizontalBoundarySplitsVCoordinatesAndAppliesBandColors()
    {
        var host = new Recorder();
        var splitter = Create(host);
        var wall = MakeWall();
        splitter.SplitWall(wall, Segment, new(), Bands(new(new(0, 0, 1), -5)), false);
        Assert.Equal(2, host.Walls.Count);
        Render.Wall upper = host.Walls[0];
        Render.Wall lower = host.Walls[1];
        Assert.Equal(new Vector2(5), upper.Bottom);
        Assert.Equal(upper.Bottom, lower.Top);
        Assert.True(upper.Coordinates.NoSplitLower);
        Assert.True(lower.Coordinates.NoSplitUpper);
        Assert.Equal(new Vector2(0, 0.5f), upper.Coordinates.Texture.LowerLeft);
        Assert.Equal(new Vector2(1, 0.5f), lower.Coordinates.Texture.UpperRight);
        Assert.Equal(new Vector2(4, 6), upper.Coordinates.Lightmap.LowerRight);
        Assert.Equal(new Vector2(2, 6), lower.Coordinates.Lightmap.UpperLeft);
        Assert.Equal(150, upper.LightLevel);
        Assert.Equal(100, lower.LightLevel);
        Assert.Equal(Upper, upper.Map);
        Assert.Equal(Lower with { Fade = Original.Fade, FogDensity = Original.FogDensity }, lower.Map);
        Assert.Equal(Original, wall.Map);
        Assert.Equal(7, upper.RelativeLight);
    }

    [Fact]
    public void CrossingUsesClipPlanesWhenAvailable()
    {
        var host = new Recorder();
        var splitter = Create(host, clipPlanes: true);
        var bands = Bands(new(new(-1, 0, 1), -5));
        splitter.SplitWall(MakeWall(), Segment, new(), bands, false);
        Render.Wall wall = Assert.Single(host.Walls);
        Assert.Equal(new Vector2(10), wall.Top);
        Assert.Equal(Original, wall.Map);
        Assert.Equal(bands.Select(band => band.Light), wall.Lights);
    }

    [Fact]
    public void CrossingWithoutClipPlanesInterpolatesBothSeamUvsAndLineFractions()
    {
        var host = new Recorder();
        var splitter = Create(host);
        splitter.SplitWall(MakeWall(), Segment, new(), Bands(new(new(-1, 0, 1), -5)), true);
        Assert.Equal(3, host.Walls.Count);
        Assert.All(host.Walls, wall => Assert.True(wall.TranslucentGeometry));
        Assert.Equal(5, host.Walls[0].End.X);
        Assert.Equal(5, host.Walls[1].End.X);
        Assert.Equal(5, host.Walls[2].Start.X);
        Assert.Equal(0.5f, host.Walls[0].Coordinates.RightFraction);
        Assert.Equal(0.5f, host.Walls[2].Coordinates.LeftFraction);
        Assert.Equal(new Vector2(0.5f, 0), host.Walls[0].Coordinates.Texture.UpperRight);
        Assert.Equal(new Vector2(3, 4), host.Walls[2].Coordinates.Lightmap.UpperLeft);
    }

    [Fact]
    public void NearEndpointCrossingSnapsAndCollapsedUvEdgeStaysFinite()
    {
        var host = new Recorder();
        var splitter = Create(host);
        var wall = MakeWall() with { Bottom = new Vector2(10, 0) };
        splitter.SplitWall(wall, Segment, new(), Bands(new(new(1, 0, 1), -10.01)), false);
        Assert.Equal(2, host.Walls.Count);
        Assert.Equal(10, host.Walls[0].End.X);
        Assert.Equal(10, host.Walls[0].Bottom.X);
        Assert.Equal(Texture.UpperLeft.Y, host.Walls[0].Coordinates.Texture.LowerLeft.Y);
    }

    private static VmHardwareWallSplit1549Slice Create(Recorder host, bool clipPlanes = false) =>
        new(new VmHardwareWallSubmission1547Slice(host), clipPlanes, 0);

    private static Band[] Bands(Plane boundary) =>
        [new(new(new Plane(new(0, 0, 1), -20), new(150, Upper, true), true), false),
         new(new(boundary, new(25, Lower, false), true), true)];

    private static Render.Wall MakeWall() => new()
    {
        Type = Render.Kind.Middle, Front = new(new(new(0, 0, 1), -10), new(new(0, 0, 1), 0)),
        End = new(10, 0, 0), Top = new(10), Bottom = Vector2.Zero, Map = Original, LightLevel = 100,
        RelativeLight = 7, Coordinates = new(0, 1, Texture, Lightmap), Texture = new(1, false, false, 64, 64)
    };

    private sealed class Recorder : Submission.Host
    {
        public bool LightAdditiveSurfaces => false;
        public bool HasDrawInfo => true;
        public bool FullbrightScene => false;
        public bool HasDynamicLights => false;
        public bool PersistentBuffers => true;
        public Vector2 ViewPosition => Vector2.Zero;
        public List<Render.Wall> Walls { get; } = [];
        public IReadOnlyList<Submission.LightNode?> GetSectionLights(int index) => [];
        public IReadOnlyList<Submission.LightNode?> GetSideLights(int index) => [];
        public int UploadLights(VmDynLight1252 data) => -1;
        public bool IsMasked(Render.Texture texture) => false;
        public Render.Geometry MakeVertices(Render.Wall wall, bool translucent) => default;
        public void ProcessDecals(Render.Wall wall) { }
        public void AddWall(Submission.Submission submission) => Walls.Add(submission.Wall);
    }
}
