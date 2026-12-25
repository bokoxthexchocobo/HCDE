using Clipper = HCDE.Client.VmVisibilityClipper1463Slice;
using FakeFlat = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;

namespace HCDE.Client;

/// <summary>Classifies hardware BSP segments and dispatches visible wall work.</summary>
public sealed class VmHardwareBspLines1521Slice(VmHardwareBspLines1521Slice.Host host, Clipper clipper, Clipper radar)
{
    private const uint HalfTurn = 0x80000000;
    private const uint RadarPadding = 0x00200000;
    private readonly Projection _projection = new(clipper);
    private readonly Projection _radarProjection = new(radar);

    public readonly record struct Vertex(double X, double Y);
    public sealed record Side(bool Polyobject, bool BlocksRendering, bool DitheredMiddle, int MiddleTexture);
    public sealed class Line(bool visualPortal)
    {
        public bool VisualPortal { get; } = visualPortal;
        public bool Mapped { get; set; }
        public uint? ValidCount { get; set; }
    }
    public sealed record Segment(Vertex First, Vertex Second, int Subsector, FakeFlat.Sector Front,
        FakeFlat.Sector? Back, Side? Side, Line? Line);
    public sealed record View(Projection.View Projection, bool PortalClip, bool OutOfBounds, bool RadarEnabled,
        bool NoFogOfWar, bool RenderWalls, bool Multithread, uint ValidCount);
    public sealed class State
    {
        public bool Drawn { get; set; }
        public FakeFlat.Area Area { get => _area; set => _area = value; }
        private volatile FakeFlat.Area _area;
        public int RenderedLines { get; set; }
        internal Action<Segment>? SubmitWall { get; set; }
    }

    public interface Host
    {
        bool InFrontOfPortal(Segment segment, Projection.Point position);
        bool HasValidTexture(int texture);
        FakeFlat.Area CheckViewArea(Segment segment);
        FakeFlat.Sector ResolveBack(FakeFlat.Sector sector, FakeFlat.Area area);
        bool CheckClip(Side side, FakeFlat.Sector front, FakeFlat.Sector back);
        void QueueWall(Segment segment);
        void StartWallSetup();
        void StopWallSetup();
        void ProcessWall(Segment segment, FakeFlat.Sector front, FakeFlat.Sector? back);
    }

    public void UnclipSubsector(Projection.View view, IReadOnlyList<Segment> segments)
    {
        foreach (var segment in segments)
        {
            var (start, end) = Angles(_projection, view, segment);
            if (!FacesView(start, end))
                continue;
            clipper.Remove(start, end);
            clipper.Blocked = false;
        }
    }

    public void AddLine(View view, State state, Segment segment, FakeFlat.Sector current)
    {
        if (view.PortalClip && host.InFrontOfPortal(segment, view.Projection.Position))
            return;

        var (start, end) = Angles(_projection, view.Projection, segment);
        var radarEnabled = view.OutOfBounds && view.RadarEnabled && !view.NoFogOfWar;
        uint radarStart = 0;
        uint radarEnd = 0;
        if (radarEnabled)
        {
            (radarStart, radarEnd) = Angles(_radarProjection, view.Projection with { Radar = true }, segment);
            if (FacesView(radarStart, radarEnd))
            {
                var radarBack = segment.Back;
                if (radarBack is null || (segment.Side is { Polyobject: false } radarSide &&
                    current.Id != radarBack.Id && host.CheckClip(radarSide, current, ResolveBack(segment, radarBack, state))))
                    radar.Add(unchecked(radarStart - RadarPadding), unchecked(radarEnd + RadarPadding));
            }
        }

        if (!FacesView(start, end))
            return;
        if (segment.Side is not { } side)
        {
            if (!state.Drawn && ((!view.OutOfBounds && clipper.IsVisible(start, end)) ||
                (radarEnabled && radar.IsVisible(radarStart, radarEnd))))
                state.Drawn = true;
            return;
        }
        if (!clipper.IsVisible(start, end))
            return;
        if (!radarEnabled || radar.IsVisible(radarStart, radarEnd))
            state.Drawn = true;

        var line = segment.Line ?? throw new InvalidOperationException("A hardware wall side requires a linedef.");
        FakeFlat.Sector? back = null;
        if (segment.Back is not { } sourceBack || side.BlocksRendering)
        {
            AddOccluder();
        }
        else if (side.Polyobject)
        {
            back = current;
        }
        else if (current.Id == sourceBack.Id)
        {
            if (!line.VisualPortal && !host.HasValidTexture(side.MiddleTexture))
            {
                line.ValidCount = view.ValidCount;
                return;
            }
            back = current;
        }
        else
        {
            back = ResolveBack(segment, sourceBack, state);
            if (host.CheckClip(side, current, back))
                AddOccluder();
        }

        line.Mapped = true;
        if (!side.Polyobject)
        {
            if (line.ValidCount == view.ValidCount)
                return;
            line.ValidCount = view.ValidCount;
        }
        if (!view.RenderWalls)
            return;
        if (view.Multithread)
        {
            (state.SubmitWall ?? host.QueueWall)(segment);
            return;
        }

        host.StartWallSetup();
        try
        {
            host.ProcessWall(segment, current, back);
            state.RenderedLines++;
        }
        finally
        {
            host.StopWallSetup();
        }

        void AddOccluder()
        {
            if (!view.OutOfBounds && !side.DitheredMiddle)
                clipper.Add(start, end);
        }
    }

    private FakeFlat.Sector ResolveBack(Segment segment, FakeFlat.Sector back, State state)
    {
        if (state.Area == FakeFlat.Area.Default)
            state.Area = host.CheckViewArea(segment);
        return host.ResolveBack(back, state.Area);
    }

    private static (uint Start, uint End) Angles(Projection projection, Projection.View view, Segment segment) =>
        (projection.PointToPseudoAngle(view, segment.Second.X, segment.Second.Y),
            projection.PointToPseudoAngle(view, segment.First.X, segment.First.Y));

    private static bool FacesView(uint start, uint end) => unchecked(start - end) >= HalfTurn;
}
