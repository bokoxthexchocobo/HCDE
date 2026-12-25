using Clip = HCDE.Client.VmVisibilityClipper1463Slice;
using Dispatch = HCDE.Client.VmHardwareSubsectorDispatch1522Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;
using Slice = HCDE.Client.VmHardwareSubsector1523Slice;

namespace HCDE.Client.Tests;

public class VmHardwareSubsector1523SliceTests
{
    internal static readonly Lines.View View = new(new(default, default, 0, 0, 1, 0, 1, 0),
        false, false, false, false, true, false, 7);
    internal static readonly Slice.Options Options = new(false, true, true, true, false, 0, 0, 1);
    private static readonly Fake.Sector Geometry = new(1,
        new(new(new(0, 0, 1), 4), 0, 0, default, 0, 0, 0, 0, []),
        new(new(new(0, 0, -1), 8), 0, 0, default, 0, 0, 0, 0, []), 0, 0, 128, default, []);

    [Fact]
    public void ParticlesTraverseThinkersThenLinkedListAndClipBoth()
    {
        var host = new Recorder();
        var sub = CreateSub() with
        {
            Visuals = [null, new(new(new(1, 0, 0)), true), new(new(new(2, 0, 0)), false),
                new(new(new(3, 0, 0)), false)],
            ParticleHead = 1
        };
        Create(host).RenderParticles(sub, [new(new(4, 0, 0)), new(new(5, 0, 0), 0)], Geometry, true);
        Assert.Equal(new[] { (2d, true), (4d, false) }, host.Particles);
        Assert.Equal(new[] { (Slice.Setup.Sprite, true), (Slice.Setup.Sprite, false) }, host.Timing);
    }

    [Fact]
    public void WorkerJobsRespectSectorAndSectionDeduplicationAndPortalOrder()
    {
        var host = new Recorder();
        var sub = CreateSub() with { ParticleHead = 0 };
        var slice = Create(host);
        var view = View with { Multithread = true };
        slice.DoSubsector(sub, view, new(), Options, [], []);
        slice.DoSubsector(sub with { ParticleHead = Slice.NoParticle }, view, new(), Options, [], []);
        Assert.Equal(new (Slice.Job, int?)[] { (Slice.Job.Particle, null), (Slice.Job.Sprite, null),
            (Slice.Job.Flat, null), (Slice.Job.Portal, 9), (Slice.Job.Portal, 8),
            (Slice.Job.Portal, 9), (Slice.Job.Portal, 8) }, host.Jobs);
        Assert.Equal(1, host.VertexUpdates);
        Assert.True(sub.Sector!.Drawn);
        Assert.Equal(Slice.RenderFlags.Processed | Slice.RenderFlags.RenderAll, sub.Flags);
    }

    [Fact]
    public void RadarCullPrecedesDrawingAndVisibleSectorCollectsOnlyEligibleDitherTargets()
    {
        var dead = new Dispatch.Actor(default, 1, false, false, null) { Monster = true, Corpse = true };
        var missile = dead with { Monster = false, Missile = true };
        var sector = new Slice.Sector(Geometry, new([dead, missile, missile], []), false, false);
        var sub = CreateSub() with { Sector = sector };
        var host = new Recorder();
        var radar = new Clip();
        radar.Add(0, uint.MaxValue);
        var slice = Create(host, radar: radar);
        var view = View with { OutOfBounds = true, RadarEnabled = true };
        var options = Options with { RenderThings = false };
        var targets = new List<Dispatch.Actor>();
        slice.DoSubsector(sub, view, new(), options, [], targets);
        Assert.Equal(0, host.VertexUpdates);
        slice.DoSubsector(sub, view with { NoFogOfWar = true }, new(), options, [], targets);
        Assert.Equal(1, host.VertexUpdates);
        Assert.Same(missile, Assert.Single(targets));
    }

    [Fact]
    public void SeenPortalSubsectorUnblocksClipperAndOnlySubmitsBoundaryWalls()
    {
        var host = new Recorder { PortalBoundary = new(new(10, 0), new(0, 1)) };
        var clip = new Clip { Blocked = true };
        var sub = CreateSub();
        sub.Flags = Slice.RenderFlags.Seen;
        Create(host, clip).DoSubsector(sub, View with { PortalClip = true }, new(), Options, [], []);
        Assert.False(clip.Blocked);
        Assert.Equal(1, host.Walls);
        Assert.Equal(0, host.VertexUpdates);
        Assert.Equal(Slice.RenderFlags.Seen, sub.Flags);
    }

    internal static Slice.Subsector CreateSub()
    {
        var sector = new Slice.Sector(Geometry, new([new(default, 1, false, false, null)], []), false, false);
        var entry = new Dispatch.Entry(new(new(10, 5), new(10, -5), 0, Geometry, null,
            new(false, false, false, 0), new(false)), true);
        return new(sector, sector, new(), new([entry, entry, entry], false), [], Slice.NoParticle, 1, false, false);
    }

    private static Slice Create(Recorder host, Clip? horizontal = null, Clip? radar = null)
    {
        horizontal ??= new();
        radar ??= new();
        var lines = new Lines(host, horizontal, radar);
        return new(lines, new(lines, horizontal, host), new(0, 0), horizontal, new(), radar, host);
    }

    internal sealed class Recorder : Slice.Host, Dispatch.Host, Lines.Host
    {
        public Dispatch.Boundary? PortalBoundary { get; init; }
        public int VertexUpdates { get; private set; }
        public int Walls { get; private set; }
        public List<(double, bool)> Particles { get; } = [];
        public List<(Slice.Setup, bool)> Timing { get; } = [];
        public List<(Slice.Job, int?)> Jobs { get; } = [];
        public bool IsMapSectionVisible(int mapSection) => mapSection == 1;
        public bool ParticleInFront(Projection.Point point) => point.X % 2 == 1;
        public bool SubsectorInFront(Slice.Subsector sub) => PortalBoundary.HasValue;
        public void UpdateVertices(Slice.Sector sector) => VertexUpdates++;
        public void Queue(Slice.Job job, Slice.Subsector sub, int? portal) => Jobs.Add((job, portal));
        public void SetTiming(Slice.Setup setup, bool start) => Timing.Add((setup, start));
        public void ProcessParticle(Slice.Particle particle, Fake.Sector sector, Slice.Visual? visual)
            => Particles.Add((particle.Position.X, visual is not null));
        public void ProcessFlat(Slice.Section section, Fake.Sector sector) { }
        public void AddHackedSubsector(Slice.Subsector sub) { }
        public int? GetPortalGroup(Fake.Sector sector, Sky.PlaneSide side) => side == Sky.PlaneSide.Ceiling ? 9 : 8;
        public void AddSubsectorToPortal(int group, Slice.Subsector sub) { }
        public Dispatch.PolyBsp BuildPolyBsp(Dispatch.Subsector sub) => throw new InvalidOperationException();
        public void StartClipWall() { }
        public void StopClipWall() { }
        public bool ShouldDrawShadow(Dispatch.Actor actor) => false;
        public void ProcessSprite(Dispatch.Actor actor, Fake.Sector sector, Fake.Area area, bool portal, bool shadow) { }
        public bool InFrontOfPortal(Lines.Segment segment, Projection.Point position) => true;
        public bool HasValidTexture(int texture) => true;
        public Fake.Area CheckViewArea(Lines.Segment segment) => Fake.Area.Normal;
        public Fake.Sector ResolveBack(Fake.Sector sector, Fake.Area area) => sector;
        public bool CheckClip(Lines.Side side, Fake.Sector front, Fake.Sector back) => false;
        public void QueueWall(Lines.Segment segment) => Walls++;
        public void StartWallSetup() { }
        public void StopWallSetup() { }
        public void ProcessWall(Lines.Segment segment, Fake.Sector front, Fake.Sector? back) => Walls++;
    }
}
