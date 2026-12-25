using Bsp = HCDE.MapLoader.VmMapLoaderLoadGlSubsectorsAndNodes;
using Clip = HCDE.Client.VmVisibilityClipper1463Slice;
using Dispatch = HCDE.Client.VmHardwareSubsectorDispatch1522Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Sub = HCDE.Client.VmHardwareSubsector1523Slice;
using Traversal = HCDE.Client.VmHardwareBspTraversal1524Slice;
using Fixture = HCDE.Client.Tests.VmHardwareSubsector1523SliceTests;

namespace HCDE.Client.Tests;

public class VmHardwareBspTraversal1524SliceTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void FarNodeBehindClipperIsVisitedOnlyWhenSeen(bool seen, bool portalCoverage)
    {
        var clip = new Clip();
        clip.Add(0, uint.MaxValue);
        var fixture = new Fixture.Recorder();
        var traversal = Create(fixture, new(), clip);
        var near = Fixture.CreateSub();
        var far = Fixture.CreateSub();
        var node = new Bsp.BspNode { Y = -2 << 16, Dx = 1 << 16 };
        node.Children[0] = new() { Index = 0, IsSubsector = true };
        node.Children[1] = new() { Index = 1, IsSubsector = true };
        node.Bbox[0] = [2, -2, 8, 12];
        Traversal.Scene scene = new([node], [new(far, default), new(near, default)], [seen], []);
        if (portalCoverage)
        {
            scene = scene with
            {
                PortalCoverage = new()
                {
                    Nodes = [VmHardwarePlanePortals1534Slice.Seen],
                    Subsectors = [VmHardwarePlanePortals1534Slice.Seen, 0]
                }
            };
        }
        traversal.RenderBsp(scene, new() { Index = 0 }, Fixture.View, new(), Fixture.Options, false);
        Assert.True(near.Section.Processed);
        Assert.Equal(seen || portalCoverage, far.Section.Processed);
        if (scene.PortalCoverage is { } coverage)
            Assert.Equal((byte)(Sub.RenderFlags.Processed | Sub.RenderFlags.RenderAll), coverage.SubsectorFlags[0]);
    }

    [Fact]
    public void OrthographicNoFogIncludesTouchingBoundsAndUsesOffsetPosition()
    {
        var traversal = Create(new(), new(), new());
        var inside = Fixture.CreateSub();
        var outside = Fixture.CreateSub();
        Traversal.Scene scene = new([], [new(inside, new(1, -1, 600, 601)),
            new(outside, new(1, -1, 601, 602))], [], []);
        var view = Fixture.View with
        {
            Projection = Fixture.View.Projection with { Orthographic = true, OffsetPosition = new(500, 0, 0) }
        };
        traversal.RenderBsp(scene, default, view, new(), Fixture.Options, false);
        Assert.True(inside.Section.Processed);
        Assert.False(outside.Section.Processed);
    }

    [Fact]
    public void WorkerDispatchesParticlesAndUsesFlatPortalDestinationForOneSidedWall()
    {
        var fixture = new Fixture.Recorder();
        var sub = Fixture.CreateSub();
        var segment = sub.Walls.Segments[0].Segment;
        var portalSegment = segment with { Line = new(true) };
        var destination = segment.Front with { Id = 2 };
        var host = new Recorder { PortalDestination = destination };
        sub = sub with
        {
            Walls = new([new(portalSegment, true)], false),
            ParticleHead = 0
        };
        var traversal = Create(fixture, host, new());
        Traversal.Scene scene = new([], [new(sub, default)], [], [new(new(2, 0, 0))]);
        traversal.RenderBsp(scene, default, Fixture.View with { Multithread = true }, new(), Fixture.Options, false);
        Assert.Equal((2d, false), Assert.Single(fixture.Particles));
        Assert.Same(destination, host.LastBack);
        Assert.Equal(8u, sub.Sector!.Things.Touching[0].ValidCount);
    }

    [Fact]
    public void WorkerDrainsBeforeSightChecksAndReusesQueueForAnotherPass()
    {
        var host = new Recorder();
        var traversal = Create(new(), host, new());
        var view = Fixture.View with { Multithread = true, OutOfBounds = true };
        var state = new Lines.State();
        for (var pass = 0; pass < 2; pass++)
        {
            var sub = Fixture.CreateSub();
            var actor = new Dispatch.Actor(default, 1, false, false, null) { Missile = true };
            sub = sub with { Sector = sub.Sector! with { Things = new([actor], []) } };
            var scene = new Traversal.Scene([], [new(sub, default)], [], []);
            var count = traversal.RenderBsp(scene, default, view, state, Fixture.Options with { RenderThings = false }, true);
            Assert.Equal(view.ValidCount + 1, count);
            view = view with { ValidCount = count };
        }
        Assert.Equal(2, state.RenderedLines);
        Assert.Equal(new[] { "wall", "flat", "portal9", "portal8", "sight", "dither", "player",
            "wall", "flat", "portal9", "portal8", "sight", "dither", "player" }, host.Events);
    }

    private static Traversal Create(Fixture.Recorder fixture, Recorder host, Clip horizontal)
    {
        var vertical = new Clip();
        var radar = new Clip();
        var fake = new Fake(0, 0);
        var lines = new Lines(fixture, horizontal, radar);
        var dispatch = new Dispatch(lines, horizontal, fixture);
        return new(new(lines, dispatch, fake, horizontal, vertical, radar, fixture), dispatch, fake, horizontal, vertical, host);
    }

    private sealed class Recorder : Traversal.Host
    {
        public List<string> Events { get; } = [];
        public Fake.Sector? PortalDestination { get; init; }
        public Fake.Sector? LastBack { get; private set; }
        public void SetTiming(Traversal.Timer timer, bool start) { }
        public Fake.Sector? GetFrontSidePortalDestination(Lines.Segment segment) => PortalDestination;
        public void ProcessWall(Lines.Segment segment, Fake.Sector front, Fake.Sector? back)
        {
            Assert.True(Traversal.IsWorkerThread);
            LastBack = back;
            Events.Add("wall");
        }
        public void ProcessFlat(Sub.Section section, Fake.Sector front) => Events.Add("flat");
        public void AddSubsectorToPortal(int group, Sub.Subsector sub) => Events.Add($"portal{group}");
        public bool CheckSight(Dispatch.Actor actor)
        {
            Assert.False(Traversal.IsWorkerThread);
            Events.Add("sight");
            return true;
        }
        public void SetDitherTransparency(Dispatch.Actor actor) => Events.Add("dither");
        public void RenderAttachedSprites() => Events.Add("attached");
        public void PreparePlayerSprites(Fake.Area area) => Events.Add("player");
    }
}
