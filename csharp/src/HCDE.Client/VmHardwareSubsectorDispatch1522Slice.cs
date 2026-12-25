using Bsp = HCDE.MapLoader.VmMapLoaderLoadGlSubsectorsAndNodes;
using Clipper = HCDE.Client.VmVisibilityClipper1463Slice;
using FakeFlat = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;

namespace HCDE.Client;

/// <summary>Dispatches hardware BSP subsector walls, polyobjects, and sprites.</summary>
public sealed class VmHardwareSubsectorDispatch1522Slice(Lines lineRenderer, Clipper clipper,
    VmHardwareSubsectorDispatch1522Slice.Host host)
{
    private const double Epsilon = 1.0 / 65536;
    private readonly Projection _projection = new(clipper);

    public sealed record Entry(Lines.Segment Segment, bool HasPartner);
    public sealed record Subsector(IReadOnlyList<Entry> Segments, bool HasPolyobjects)
    {
        public PolyBsp? Bsp { get; set; }
    }
    public sealed record PolyBsp(IReadOnlyList<Bsp.BspNode> Nodes, IReadOnlyList<Subsector> Leaves, bool Dirty);
    public sealed record Actor(Projection.Point Position, int MapSection, bool Secret, bool WasSecret, int? DistanceLimit)
    {
        public uint? ValidCount { get; set; }
        public bool Monster { get; init; }
        public bool Corpse { get; init; }
        public bool Missile { get; init; }
    }
    public sealed record Things(IReadOnlyList<Actor> Touching, IReadOnlyList<Actor> Portal);
    public readonly record struct Boundary(Lines.Vertex Origin, Lines.Vertex Delta);

    public interface Host
    {
        PolyBsp BuildPolyBsp(Subsector sub);
        void StartClipWall();
        void StopClipWall();
        bool IsMapSectionVisible(int mapSection);
        bool ShouldDrawShadow(Actor actor);
        void ProcessSprite(Actor actor, FakeFlat.Sector sector, FakeFlat.Area area, bool portal, bool shadow);
    }

    public void AddLines(Subsector sub, FakeFlat.Sector sector, Lines.View view, Lines.State state)
    {
        host.StartClipWall();
        try
        {
            if (sub.HasPolyobjects)
            {
                AddPolyobjects(sub, sector, view, state);
                return;
            }

            foreach (var entry in sub.Segments)
            {
                var segment = entry.Segment;
                if (segment.Line is null ? !state.Drawn : segment.Side?.Polyobject != true)
                    lineRenderer.AddLine(view, state, segment, sector);
            }
        }
        finally
        {
            host.StopClipWall();
        }
    }

    public void AddSpecialPortalLines(Subsector sub, FakeFlat.Sector sector, Lines.View view, Lines.State state,
        Boundary boundary)
    {
        host.StartClipWall();
        try
        {
            var unclipped = view with { PortalClip = false };
            foreach (var entry in sub.Segments)
            {
                var segment = entry.Segment;
                if (segment.Line is not null && entry.HasPartner &&
                    OnBoundary(segment.First, boundary) && OnBoundary(segment.Second, boundary))
                    lineRenderer.AddLine(unclipped, state, segment, sector);
            }
        }
        finally
        {
            host.StopClipWall();
        }
    }

    public void RenderThings(Things things, FakeFlat.Sector sector, Lines.View view, Lines.State state,
        double shadowDistance)
    {
        foreach (var actor in things.Touching)
        {
            if (actor.ValidCount == view.ValidCount)
                continue;
            actor.ValidCount = view.ValidCount;
            if (view.OutOfBounds && actor.Secret && actor.WasSecret && !view.RadarEnabled)
                continue;

            var distance = DistanceSquared(actor.Position, view.Projection.Position);
            if (BeyondLimit(actor, distance) || !host.IsMapSectionVisible(actor.MapSection))
                continue;
            DispatchSprite(actor, distance, portal: false);
        }

        foreach (var actor in things.Portal)
        {
            var distance = DistanceSquared(actor.Position, view.Projection.Position);
            if (!BeyondLimit(actor, distance))
                DispatchSprite(actor, distance, portal: true);
        }

        void DispatchSprite(Actor actor, double distance, bool portal)
        {
            if (host.ShouldDrawShadow(actor) && distance <= shadowDistance * shadowDistance)
                host.ProcessSprite(actor, sector, state.Area, portal, shadow: true);
            host.ProcessSprite(actor, sector, state.Area, portal, shadow: false);
        }
    }

    private void AddPolyobjects(Subsector sub, FakeFlat.Sector sector, Lines.View view, Lines.State state)
    {
        if (sub.Bsp is not { Dirty: false } bsp)
        {
            bsp = host.BuildPolyBsp(sub);
            sub.Bsp = bsp;
        }
        if (bsp.Nodes.Count == 0)
        {
            PolySubsector(bsp.Leaves[0], sector, view, state);
            return;
        }

        var x = (int)Math.Round(view.Projection.Position.X * 65536);
        var y = (int)Math.Round(view.Projection.Position.Y * 65536);
        TraversePolyBsp(new Bsp.BspChild { Index = bsp.Nodes.Count - 1 });

        void TraversePolyBsp(Bsp.BspChild child)
        {
            while (!child.IsSubsector)
            {
                var node = bsp.Nodes[child.Index];
                var cross = (long)unchecked(y - node.Y) * node.Dx + (long)unchecked(node.X - x) * node.Dy;
                var near = (cross >> 32) > 0 ? 1 : 0;
                TraversePolyBsp(node.Children[near]);
                var far = near ^ 1;
                var bounds = node.Bbox[far];
                if (!_projection.CheckBox(view.Projection, new(bounds[0], bounds[1], bounds[2], bounds[3])))
                    return;
                child = node.Children[far];
            }
            PolySubsector(bsp.Leaves[child.Index], sector, view, state);
        }
    }

    private void PolySubsector(Subsector sub, FakeFlat.Sector sector, Lines.View view, Lines.State state)
    {
        foreach (var entry in sub.Segments)
        {
            if (entry.Segment.Line is not null)
                lineRenderer.AddLine(view, state, entry.Segment, sector);
        }
    }

    private static bool OnBoundary(Lines.Vertex point, Boundary line)
        => Math.Abs((point.Y - line.Origin.Y) * line.Delta.X +
            (line.Origin.X - point.X) * line.Delta.Y) <= Epsilon;

    private static bool BeyondLimit(Actor actor, double distance)
        => actor.DistanceLimit is >= 0 and { } limit && distance >= (double)limit * limit;

    private static double DistanceSquared(Projection.Point a, Projection.Point b)
    {
        var x = a.X - b.X;
        var y = a.Y - b.Y;
        var z = a.Z - b.Z;
        return x * x + y * y + z * z;
    }
}
