using Bsp = HCDE.MapLoader.VmMapLoaderLoadGlSubsectorsAndNodes;
using Clipper = HCDE.Client.VmVisibilityClipper1463Slice;
using Dispatch = HCDE.Client.VmHardwareSubsectorDispatch1522Slice;
using FakeFlat = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;

namespace HCDE.Client.Tests;

public class VmHardwareSubsectorDispatch1522SliceTests
{
    private static readonly Lines.View View = new(new(default, default, 0, 0, 1, 0, 1, 0),
        false, false, true, false, true, true, 7);
    private static readonly FakeFlat.Sector Sector = new(1,
        new(default, 0, 0, default, 0, 0, 0, 0, []),
        new(default, 0, 0, default, 0, 0, 0, 0, []), 0, 0, 128, default, []);

    [Fact]
    public void DirtyPolyBspRebuildsAndVisitsNearLeafBeforeFarLeaf()
    {
        var near = Entry(1, poly: true);
        var far = Entry(0, poly: true);
        var node = new Bsp.BspNode { Y = -2 << 16, Dx = 1 << 16 };
        node.Children[0] = new() { Index = 0, IsSubsector = true };
        node.Children[1] = new() { Index = 1, IsSubsector = true };
        node.Bbox[0] = [3, -3, -3, 3];
        var host = new Recorder { Tree = new([node], [new([far], false), new([near], false)], false) };
        var root = new Dispatch.Subsector([], true) { Bsp = new([], [], true) };
        Create(host).AddLines(root, Sector, View, new());
        Assert.Equal(1, host.Builds);
        Assert.Equal(new[] { 1, 0 }, host.Walls);
        Assert.Same(host.Tree, root.Bsp);
        Assert.Equal((1, 1), (host.ClipStarts, host.ClipStops));
    }

    [Fact]
    public void OrdinarySubsectorSkipsPolyobjectWallsAndMarksVisibleMinisegs()
    {
        var host = new Recorder();
        var regular = Entry(1);
        var mini = new Dispatch.Entry(regular.Segment with { Line = null, Side = null }, false);
        var state = new Lines.State();
        Create(host).AddLines(new([mini, Entry(2, poly: true), regular], false), Sector, View, state);
        Assert.True(state.Drawn);
        Assert.Equal(new[] { 1 }, host.Walls);
    }

    [Fact]
    public void PortalBoundaryRequiresPartnerAndBothEndpointsAndBypassesPortalClip()
    {
        var host = new Recorder();
        var entry = Entry(1);
        var noPartner = new Dispatch.Entry(entry.Segment with { Subsector = 2 }, false);
        var partial = entry with { Segment = entry.Segment with { Subsector = 3, Second = new(9, -5) } };
        Create(host).AddSpecialPortalLines(new([noPartner, partial, entry], false), Sector,
            View with { PortalClip = true }, new(), new(new(10, 0), new(0, 1)));
        Assert.Equal(new[] { 1 }, host.Walls);
        Assert.Equal(0, host.PortalChecks);
    }

    [Fact]
    public void TouchingActorsDeduplicateAndApplySecretDistanceAndSectionFilters()
    {
        var host = new Recorder();
        var actor = new Dispatch.Actor(new(2, 0, 0), 1, false, false, null);
        var secret = actor with { Secret = true, WasSecret = true };
        var distant = actor with { DistanceLimit = 2 };
        var hidden = actor with { MapSection = 0 };
        Create(host).RenderThings(new([secret, distant, hidden, actor, actor], []), Sector,
            View with { OutOfBounds = true, RadarEnabled = false }, new(), 4);
        Assert.Equal(new[] { (false, true), (false, false) }, host.Sprites);
        Assert.Equal(7u, actor.ValidCount);
        Assert.Equal(7u, secret.ValidCount);
    }

    [Fact]
    public void PortalActorsIgnoreOrdinarySectionAndValidityButRetainDistanceLimit()
    {
        var host = new Recorder();
        var actor = new Dispatch.Actor(new(2, 0, 0), 0, true, true, null) { ValidCount = 7 };
        var distant = actor with { DistanceLimit = 2 };
        Create(host).RenderThings(new([], [actor, distant]), Sector, View, new(), 4);
        Assert.Equal(new[] { (true, true), (true, false) }, host.Sprites);
    }

    private static Dispatch.Entry Entry(int id, bool poly = false)
        => new(new(new(10, 5), new(10, -5), id, Sector, Sector, new(poly, false, true, 1), new(false)), true);

    private static Dispatch Create(Recorder host)
    {
        var clipper = new Clipper();
        return new(new Lines(host, clipper, new()), clipper, host);
    }

    private sealed class Recorder : Dispatch.Host, Lines.Host
    {
        public Dispatch.PolyBsp? Tree { get; init; }
        public int Builds { get; private set; }
        public int ClipStarts { get; private set; }
        public int ClipStops { get; private set; }
        public int PortalChecks { get; private set; }
        public List<int> Walls { get; } = [];
        public List<(bool Portal, bool Shadow)> Sprites { get; } = [];
        public Dispatch.PolyBsp BuildPolyBsp(Dispatch.Subsector sub) { Builds++; return Tree!; }
        public void StartClipWall() => ClipStarts++;
        public void StopClipWall() => ClipStops++;
        public bool IsMapSectionVisible(int mapSection) => mapSection == 1;
        public bool ShouldDrawShadow(Dispatch.Actor actor) => true;
        public void ProcessSprite(Dispatch.Actor actor, FakeFlat.Sector sector, FakeFlat.Area area, bool portal, bool shadow)
            => Sprites.Add((portal, shadow));
        public bool InFrontOfPortal(Lines.Segment segment, Projection.Point position) { PortalChecks++; return true; }
        public bool HasValidTexture(int texture) => true;
        public FakeFlat.Area CheckViewArea(Lines.Segment segment) => FakeFlat.Area.Normal;
        public FakeFlat.Sector ResolveBack(FakeFlat.Sector sector, FakeFlat.Area area) => sector;
        public bool CheckClip(Lines.Side side, FakeFlat.Sector front, FakeFlat.Sector back) => false;
        public void QueueWall(Lines.Segment segment) => Walls.Add(segment.Subsector);
        public void StartWallSetup() { }
        public void StopWallSetup() { }
        public void ProcessWall(Lines.Segment segment, FakeFlat.Sector front, FakeFlat.Sector? back)
            => Walls.Add(segment.Subsector);
    }
}
