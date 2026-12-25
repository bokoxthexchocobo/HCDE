using System.Numerics;
using HCDE.Playsim;
using static HCDE.Client.VmHardwareWallMidTexture1551Slice;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;
using Split = HCDE.Client.VmHardwareWallSplit1549Slice;
using Submission = HCDE.Client.VmHardwareWallSubmission1547Slice;
using Texture = HCDE.Client.VmHardwareWallTexture1550Slice;

namespace HCDE.Client.Tests;

public class VmHardwareWallMidTexture1551SliceTests
{
    private static readonly Submission.Segment Segment = new(1, false, null, 0, Vector2.Zero, new(10, 0));
    private static readonly Material Image = new(new Texture.Material(new Render.Texture(1, false, false, 64, 32), 64, 32, Vector2.One),
        new Texture.Part(Vector2.One, Vector2.Zero), 64, false, null, []);
    private static readonly Heights Height = new(new(40), Vector2.Zero, 40, 0, false);
    private static readonly Opening Open = new(Height, Height, true, true, false, false, false, false, false);
    private static readonly Options Draw = new(false, false, false, false, false, 0, 0, 1, null, false, false);

    [Fact]
    public void SameSectorPeggingUsesOriginalHeightAndAppliesSkew()
    {
        var host = new Recorder();
        var processor = MakeProcessor(host);
        var opening = Open with { Back = Height with { FloorTextureZ = 3 } };
        var material = Image with { Part = new Texture.Part(Vector2.One, new Vector2(-128, 4)) };
        processor.DoMidTexture(MakeWall(), Segment, new(), opening,
            Draw with { DontPegBottom = true, BackAlignment = 2, Skew = 6, VisualPortal = true }, material, []);
        var wall = Assert.Single(host.Walls);
        Assert.Equal(new Vector2(41, 47), wall.Top);
        Assert.Equal(new Vector2(9, 15), wall.Bottom);
        Assert.Equal(new Vector2(1, 0), wall.Coordinates.Texture.UpperLeft);
        Assert.Equal(new Vector2(2, 1), wall.Coordinates.Texture.LowerRight);
        Assert.Equal(2, wall.MaterialClamp);
        Assert.True(wall.NoSplitVertices);
        Assert.True(wall.SkyHack);
    }

    [Fact]
    public void FogSheetPrecedesTexturedWallAndKeepsOpeningBounds()
    {
        var host = new Recorder();
        var processor = MakeProcessor(host);
        processor.DoMidTexture(MakeWall(), Segment, new(), Open,
            Draw with { DrawFogBoundary = true, LineAlpha = 0, SideAlpha = 0.5f, Additive = true }, Image, []);
        Assert.Equal(2, host.Walls.Count);
        var fog = host.Walls[0];
        var wall = host.Walls[1];
        Assert.Equal(Render.Kind.FogBoundary, fog.Type);
        Assert.Null(fog.Texture);
        Assert.Equal(new Vector2(40), fog.Top);
        Assert.Equal(Vector2.Zero, fog.Bottom);
        Assert.Equal(Render.Kind.MiddleNoFog, wall.Type);
        Assert.Equal(fog.Top, wall.Top);
        Assert.Equal(0.5f, wall.Alpha);
        Assert.Equal(ActorAlphaFactor.One, wall.Style.Destination);
        Assert.True(wall.TranslucentGeometry);
        Assert.True(wall.Coordinates.NoSplitUpper && wall.Coordinates.NoSplitLower);
    }

    [Fact]
    public void VisibleTextureAreasCreateIndependentWallSpans()
    {
        var host = new Recorder();
        var processor = MakeProcessor(host);
        var material = Image with { VisibleAreas = [new Volume(0.125f, 0.25f), new Volume(0.75f, 0.125f)] };
        processor.DoMidTexture(MakeWall(), Segment, new(), Open, Draw, material, []);
        Assert.Equal(2, host.Walls.Count);
        Assert.Equal(1, processor.TextureSplitCount);
        Assert.Equal(new Vector2(36), host.Walls[0].Top);
        Assert.Equal(new Vector2(28), host.Walls[0].Bottom);
        Assert.Equal(new Vector2(16), host.Walls[1].Top);
        Assert.Equal(new Vector2(12), host.Walls[1].Bottom);
        Assert.Equal(0.75f, host.Walls[1].Coordinates.Texture.UpperRight.Y);
    }

    [Fact]
    public void CanvasPreventsAreaSlicingAndStillRunsLightBandClipping()
    {
        var host = new Recorder();
        var processor = MakeProcessor(host);
        var material = Image with { Image = Image.Image! with { HardwareCanvas = true }, VisibleAreas = [new Volume(0.25f, 0.25f)] };
        Split.Band[] bands =
        [
            new(new(new(new(0, 0, 1), -40), new(150, default, false), true), false),
            new(new(new(new(0, 0, 1), -20), new(75, default, false), true), false)
        ];
        processor.DoMidTexture(MakeWall(), Segment, new(), Open, Draw, material, bands);
        Assert.Equal(0, processor.TextureSplitCount);
        Assert.Equal(2, host.Walls.Count);
        Assert.All(host.Walls, wall => Assert.True(wall.NoSlice));
        Assert.Equal(150, host.Walls[0].LightLevel);
        Assert.Equal(75, host.Walls[1].LightLevel);
        Assert.Equal(new Vector2(20), host.Walls[0].Bottom);
        Assert.Equal(1, host.Walls[0].Coordinates.Texture.UpperLeft.Y);
    }

    [Fact]
    public void AlphaZeroSkipsMiddleTextureWhileMissingImageCanStillSubmitFog()
    {
        var host = new Recorder();
        var processor = MakeProcessor(host);
        processor.DoMidTexture(MakeWall(), Segment, new(), Open, Draw with { LineAlpha = 0 }, Image, []);
        Assert.Empty(host.Walls);
        processor.DoMidTexture(MakeWall(), Segment, new(), Open, Draw with { DrawFogBoundary = true }, Image with { Image = null }, []);
        Assert.Equal(Render.Kind.FogBoundary, Assert.Single(host.Walls).Type);
    }

    private static Render.Wall MakeWall() => new()
    {
        Front = new(new(new(0, 0, 1), -40), new(new(0, 0, 1), 0)), End = new(10, 0, 0)
    };

    private static VmHardwareWallMidTexture1551Slice MakeProcessor(Recorder host)
    {
        var submission = new VmHardwareWallSubmission1547Slice(host);
        return new VmHardwareWallMidTexture1551Slice(submission, new Split(submission, true, 0));
    }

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
