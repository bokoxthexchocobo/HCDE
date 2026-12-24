using Sky = HCDE.Client.VmSkyPortal1461Slice;
using Texture = HCDE.Client.VmSkyRender1460Slice.Texture;
using Wall = HCDE.Client.VmSkyWall1462Slice;

namespace HCDE.Client.Tests;

public class VmSkyWall1462SliceTests
{
    private sealed class Host : Sky.Host
    {
        public Sky.View? CurrentView { get; set; } = new(new(0, 0, 5), new(1, 0, 0));
        public List<Sky.Submission> Submissions { get; } = [];
        public List<int> Lookups { get; } = [];
        public Texture? GetTexture(int id, bool resolveReplacement)
        {
            Lookups.Add(id);
            return id > 0 ? new(id, 256, 128) : null;
        }
        public void Submit(Sky.Submission submission) => Submissions.Add(submission);
    }

    private static readonly Sky.Level Level = new(10, 20, 30, 9, []);
    private static readonly Wall.Wall Seg = new(new(0, 0, 0), new(8, 0, 0), new(111, 112), new(11, 12), 4, 5, 6);

    private static Wall.Sector MakeSector(double floorHeight, double ceilingHeight, int flat = 9) =>
        new(new(new(flat, new(new(0, 0, 1), -floorHeight)), new(flat, new(new(0, 0, -1), ceilingHeight))), floorHeight);

    [Fact]
    public void UpperSkyDrawsClosedBoundariesAndHonorsTransparentDoorsAndSkyFlags()
    {
        var host = new Host();
        var renderer = new Wall(Level, host);
        var front = MakeSector(0, 64);
        var closed = MakeSector(32, 32);
        renderer.SkyTop(front, closed with { TransparentDoor = true }, Seg, 0);
        renderer.SkyTop(front, MakeSector(0, 32), Seg, 0);
        renderer.SkyTop(front, closed, Seg with { NoSkyWalls = true }, 0);
        Assert.Empty(host.Submissions);

        renderer.SkyTop(front, closed, Seg, 0);
        Assert.Equal(new Sky.WallSpan(new(32768, 32768), new(32, 32), true), Assert.Single(host.Submissions).Span);
        Assert.Equal(4, host.Lookups[0]);
    }

    [Fact]
    public void OneUnitDoorHackUsesMiddleOffsetAndSecondVertexHeight()
    {
        var host = new Host();
        var renderer = new Wall(Level, host);
        var front = MakeSector(0, 64);
        var back = MakeSector(1, 1);
        back = back with { Planes = back.Planes with
        {
            Ceiling = back.Planes.Ceiling with { Equation = new(new(-.125, 0, -1), 1) }
        } };
        renderer.SkyTop(front, back, Seg with { MiddleYOffset = 5, LowerTexture = 0 }, 0);
        Assert.Empty(host.Submissions);

        host.Lookups.Clear();
        renderer.SkyTop(front, back, Seg with { MiddleYOffset = 5 }, 0);
        Assert.Equal(new Sky.WallSpan(new(32768, 32768), new(5, 5)), Assert.Single(host.Submissions).Span);
        Assert.Equal(new[] { 6, 5, 10, 30 }, host.Lookups);
    }

    [Fact]
    public void LowerSkyUsesBackFloorOnlyForClosedUntexturedSkyBoundaries()
    {
        var host = new Host();
        var renderer = new Wall(Level, host);
        var front = MakeSector(0, 64);
        renderer.SkyBottom(front, MakeSector(32, 32, flat: 1), Seg with { LowerTexture = 0 }, 0);
        renderer.SkyBottom(front, MakeSector(32, 64), Seg with { LowerTexture = 0 }, 0);
        renderer.SkyBottom(front, MakeSector(32, 32) with { NoSkyDraw = true }, Seg, 0);
        Assert.Empty(host.Submissions);

        renderer.SkyBottom(front, MakeSector(32, 32), Seg with { LowerTexture = 0 }, 0);
        renderer.SkyBottom(front, MakeSector(32, 64), Seg, 0);
        Assert.Equal(new Sky.WallSpan(new(32, 32), new(-32768, -32768), true), host.Submissions[0].Span);
        Assert.Equal(new Sky.WallSpan(new(11, 12), new(-32768, -32768)), host.Submissions[1].Span);
    }

    [Fact]
    public void UpperBoundaryFlagSurvivesTheLowerPassWithoutChangingItsHeights()
    {
        var host = new Host();
        var renderer = new Wall(Level, host);
        var front = MakeSector(0, 64);
        var back = MakeSector(32, 32);
        var skyHack = renderer.SkyTop(front, back, Seg, 0);
        Assert.True(skyHack);
        Assert.True(renderer.SkyBottom(front, back, Seg with { SkyHack = skyHack }, 0));
        Assert.Equal(new Sky.WallSpan(new(11, 12), new(-32768, -32768), true), host.Submissions[1].Span);
    }

    [Fact]
    public void MatchingStackGroupsSuppressBothBoundariesUnlessBackBlocksView()
    {
        var host = new Host();
        var renderer = new Wall(Level, host);
        var source = MakeSector(4, 60, flat: 1);
        var portal = new Sky.Portal(1, Sky.PortalKind.Portal);
        var front = source with { Planes = new(
            source.Planes.Floor with { ValidatedPortal = portal, PortalGroup = 7 },
            source.Planes.Ceiling with { ValidatedPortal = portal, PortalGroup = 7 }) };
        renderer.SkyTop(front, front, Seg, 0);
        renderer.SkyBottom(front, front, Seg, 0);
        Assert.Empty(host.Submissions);

        var blocked = front with { Planes = new(front.Planes.Floor with { BlocksView = true },
            front.Planes.Ceiling with { BlocksView = true }) };
        renderer.SkyTop(front, blocked, Seg, 0);
        renderer.SkyBottom(front, blocked, Seg, 0);
        Assert.All(host.Submissions, submission => Assert.Equal(Sky.SubmissionKind.SectorStack, submission.Kind));
        Assert.Equal(new Sky.WallSpan(new(32768, 32768), new(60, 60)), host.Submissions[0].Span);
        Assert.Equal(new Sky.WallSpan(new(4, 4), new(-32768, -32768)), host.Submissions[1].Span);
    }
}
