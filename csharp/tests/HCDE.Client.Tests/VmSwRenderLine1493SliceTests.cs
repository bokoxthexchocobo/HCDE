using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Wall = HCDE.Client.VmSwRenderLine1493Slice;

namespace HCDE.Client.Tests;

public class VmSwRenderLine1493SliceTests
{
    private static readonly Point First = new(10, 5, 0);
    private static readonly Point Second = new(10, -5, 0);
    private static readonly Wall.Line Line = new(First, new(0, -10, 0), false, false, false, false, false);
    private static readonly Wall.View View = new(default, new(0, 1, 0, 1, 160, 100, 1, 320, 200, 0),
        0, 320, false, false, null, 99);

    [Fact]
    public void IdenticalTriggerAndMinisegMarkDrawnThroughCheckOnly()
    {
        var host = new Recorder();
        var renderer = new Wall(host);
        var sector = Sector(0, 10);
        var subsector = new Wall.Subsector();
        renderer.Render(View, new(First, Second, Line, sector), subsector, sector, null, null, null, new(false, false, false));
        Assert.True(subsector.Drawn);
        Assert.Equal(1, host.Checks);
        Assert.Equal(1, host.FakeFlats);
        Assert.Empty(host.Clips);

        renderer.Render(View, new(First, Second, null, null), subsector, sector, null, null, null, new(false, false, false));
        Assert.Equal(2, host.Checks);
    }

    [Fact]
    public void ShutDoorIsSolidWithBothTexturesButSkyCeilingsPreserveTheOpening()
    {
        var host = new Recorder();
        var renderer = new Wall(host);
        var textured = Line with { TopTexture = true, BottomTexture = true };
        var front = Sector(0, 10);
        var back = Sector(5, 5);
        renderer.Render(View, new(First, Second, textured, back), new(), front, null, null, null, new(false, false, false));
        var closed = Assert.Single(host.Clips);
        Assert.True(closed.Solid);
        Assert.True(closed.Wall.DoorClosed);

        host.Clips.Clear();
        front = front with { Ceiling = front.Ceiling with { Texture = 99 } };
        back = back with { Ceiling = back.Ceiling with { Texture = 99 } };
        renderer.Render(View, new(First, Second, textured, back), new(), front, null, null, null, new(false, false, false));
        var sky = Assert.Single(host.Clips);
        Assert.False(sky.Solid);
        Assert.False(sky.Wall.DoorClosed);
    }

    [Fact]
    public void FakeBackSetsClipFlagsAndSkyboxBypassesPortalRejection()
    {
        var host = new Recorder { RejectAtPortal = true };
        var renderer = new Wall(host);
        var view = View with { PortalDestination = new object() };
        var line = Line with { VisualPortal = true };
        var segment = new Wall.Segment(First, Second, line, null);
        var fakeBack = Sector(-1, 11);
        var subsector = new Wall.Subsector();
        renderer.Render(view, segment, subsector, Sector(0, 10), fakeBack, null, null, new(true, false, false));
        Assert.False(subsector.Drawn);
        Assert.Empty(host.Clips);
        renderer.Render(view with { InSkybox = true }, segment, subsector, Sector(0, 10), fakeBack,
            null, null, new(true, false, false));
        var draw = Assert.Single(host.Clips);
        Assert.True(draw.Solid);
        Assert.True(draw.Wall.FakeFloor.ClipBottomFront);
        Assert.True(draw.Wall.FakeFloor.ClipTopFront);
        Assert.Same(fakeBack, draw.Wall.Back);
        Assert.Equal(0, host.FakeFlats);
        Assert.True(subsector.Drawn);
    }

    [Fact]
    public void IdenticalPortalValuesStillRequireSharedIdentityForNonmergeablePlanes()
    {
        var host = new Recorder();
        var renderer = new Wall(host);
        var front = Sector(0, 10);
        front = front with { Ceiling = front.Ceiling with { Portal = new(false) } };
        var back = front with { Ceiling = front.Ceiling with { Portal = new(false) } };
        renderer.Render(View, new(First, Second, Line, back), new(), front, null, null, null, new(false, false, false));
        Assert.False(Assert.Single(host.Clips).Solid);
        renderer.Render(View, new(First, Second, Line, front), new(), front, null, null, null, new(false, false, false));
        Assert.Single(host.Clips);
        Assert.Equal(1, host.Checks);
    }

    private static Wall.Sector Sector(double floor, double ceiling) => new(Surface(floor), Surface(ceiling), 128, default, false);
    private static Wall.Surface Surface(double height) => new(new(new(0, 0, 1), -height), 1, null, 0, 0, new(true));

    private sealed class Recorder : Wall.Host
    {
        public bool RejectAtPortal { get; init; }
        public int Checks { get; private set; }
        public int FakeFlats { get; private set; }
        public List<(bool Solid, Wall.Wall Wall)> Clips { get; } = [];
        public bool ClipToPortal(Wall.Line line, object destination, Point position) => RejectAtPortal;
        public Wall.Sector FakeFlat(Wall.Sector back, Wall.Segment segment, int left, int right, double ceiling1, double ceiling2)
        {
            FakeFlats++;
            return back;
        }
        public bool Check(int left, int right)
        {
            Checks++;
            return true;
        }
        public bool Clip(int left, int right, bool solid, Wall.Wall wall)
        {
            Clips.Add((solid, wall));
            return true;
        }
    }
}
