using Line = HCDE.Client.VmSwRenderLine1493Slice;
using Setup = HCDE.Client.VmSwWallSetup1495Slice;
using Texture = HCDE.Client.VmSwWallTexcoords1485Slice;
using Tiers = HCDE.Client.VmSwWallTiers1496Slice;

namespace HCDE.Client.Tests;

public class VmSwWallTiers1496SliceTests
{
    [Fact]
    public void TwoSidedWallDrawsUpperAndLowerAfterUpdatingOpaqueClips()
    {
        var host = new Recorder();
        var (renderer, wall) = Create(host);
        renderer.SetTextures();
        renderer.ClipSegmentTopBottom(0, 2);
        renderer.MarkOpaquePassClip(0, 2);
        renderer.RenderTopTexture(0, 2);
        renderer.RenderMiddleTexture(0, 2);
        renderer.RenderBottomTexture(0, 2);
        Assert.Equal(new short[] { 6, 5 }, host.Opaque.Ceiling);
        Assert.Equal(new short[] { 14, 13 }, host.Opaque.Floor);
        Assert.Equal(new[] { Texture.Tier.Top, Texture.Tier.Bottom }, host.Draws.Select(draw => draw.Tier));
        Assert.True(renderer.IsFogBoundary(wall.Front, wall.Back!));
        Assert.False(renderer.IsFogBoundary(wall.Front, wall.Front));
    }

    [Fact]
    public void MiddleWallOccludesBothClipsAndHorizonSkipsTexture()
    {
        var host = new Recorder();
        var (renderer, _) = Create(host, oneSided: true);
        renderer.SetTextures();
        renderer.MarkOpaquePassClip(0, 1);
        renderer.RenderMiddleTexture(0, 1);
        Assert.Equal(new short[] { 20, 3 }, host.Opaque.Ceiling);
        Assert.Equal(new short[] { -1, 16 }, host.Opaque.Floor);
        Assert.Equal(Texture.Tier.Middle, Assert.Single(host.Draws).Tier);

        host = new Recorder();
        (renderer, _) = Create(host, oneSided: true, special: Setup.Special.Horizon);
        renderer.SetTextures();
        renderer.RenderMiddleTexture(0, 1);
        Assert.Empty(host.Draws);
        Assert.Empty(host.Lookups);
    }

    [Fact]
    public void FakePassMarksPlaneAndClipsBackEdges()
    {
        var host = new Recorder();
        var (renderer, _) = Create(host, pass: Tiers.Pass.FakeFloor);
        renderer.FloorPlane = new(new short[2], new short[2]);
        renderer.CeilingPlane = new(new short[2], new short[2]);
        renderer.ClipSegmentTopBottom(0, 2);
        renderer.MarkFloorPlane(0, 2);
        renderer.MarkCeilingPlane(0, 2);
        Assert.Equal(new short[] { 18, 16 }, renderer.FloorPlane.Top);
        Assert.Equal(new short[] { 19, 18 }, renderer.FloorPlane.Bottom);
        Assert.Equal(new short[] { 0, 3 }, renderer.CeilingPlane.Top);
        Assert.Equal(new short[] { 0, 4 }, renderer.CeilingPlane.Bottom);

        (renderer, _) = Create(host, pass: Tiers.Pass.FakeBack);
        renderer.ClipSegmentTopBottom(0, 2);
        renderer.Mark3DFloors(0, 2);
        Assert.Equal(new short[] { 6, 5 }, host.Fake.Ceiling);
        Assert.Equal(new short[] { 18, 16 }, host.Fake.Floor);
    }

    private static (Tiers Renderer, Line.Wall Wall) Create(Recorder host, bool oneSided = false,
        Setup.Special special = Setup.Special.None, Tiers.Pass pass = Tiers.Pass.Normal)
    {
        var floor = new Line.Surface(new(new(0, 0, 1), 0), 1, null, 0, 0, new(true));
        var ceiling = floor with { Plane = new(new(0, 0, -1), 20) };
        var front = new Line.Sector(floor, ceiling, 128, new(0, 1, 0, 0, 0), false);
        var back = oneSided ? null : front with { Colormap = default };
        var line = new Line.Line(default, new(1, 0, 0), false, false, true, true, true);
        var wall = new Line.Wall(new(default, new(1, 0, 0), line, back), new(), front, back,
            new(0, 0, 20, 20), new(5, 5, 15, 15), new(new(0, 2, 2, 3, 0, 1), default, default),
            null, null, new(pass == Tiers.Pass.FakeBack, true, false), false);
        var edges = new Setup.Edges([1, 4], [19, 17], [6, 5], [14, 13]);
        var setup = new Setup.Result(edges, true, true, default, default, true, true);
        var map = new Texture.Mapping(1, 1, 0, 0);
        var options = new Tiers.Options(pass, 99, 20, true, true, special, true, false,
            new(new(5, 10, 8), new(0, 20), new(5, 15), new(32, map, map, map)));
        return (new(host, wall, setup, options), wall);
    }

    private sealed class Recorder : Tiers.Host
    {
        public Tiers.Clips Opaque { get; } = new([2, 3], [18, 16]);
        public Tiers.Clips Fake { get; } = new([0, 0], [19, 18]);
        public List<Texture.Tier> Lookups { get; } = [];
        public List<Tiers.Draw> Draws { get; } = [];
        public Texture.Texture? GetPalettedTexture(Texture.Tier tier)
        {
            Lookups.Add(tier);
            return new(64, 64, 1, 1);
        }
        public Tiers.Plane GetRange(Tiers.Plane plane, int start, int stop) => plane;
        public void DrawOpaque(Tiers.Draw draw) => Draws.Add(draw);
    }
}
