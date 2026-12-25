using Point = HCDE.Client.VmSkyPortal1461Slice.Point;

namespace HCDE.Client;

/// <summary>Dispatches software plane portals and the initial line portal pass.</summary>
public sealed class VmSwPortalPass1487Slice(VmSwPortalPass1487Slice.Host host)
{
    private const int MaxSkyboxPlanes = 1000;
    private const int Opaque = 1 << 16;

    public enum Kind { SkyViewpoint, StackedSectorThing, Portal, LinkedPortal, Horizon, Plane }
    public sealed record Sky(Func<double, Point> PositionAt, double PreviousYaw, double Yaw, int VisibilityArgument);
    public sealed record Portal(Kind Kind, int Destination, Point Displacement, int Partner = 0, Sky? Sky = null);
    public sealed record Plane(int Left, int Right, ReadOnlyMemory<short> Top, ReadOnlyMemory<short> Bottom,
        Portal? Portal, Point ViewPosition, double ViewYaw, int ExtraLight, double Visibility,
        int Texture, int Alpha, bool Additive);
    public sealed record LinePortal(object Line, object? Destination, bool Mirror, int Left, int Right, ReadOnlyMemory<short> Top, ReadOnlyMemory<short> Bottom);
    public sealed record View(Point Position, double Yaw, double Pitch, double Roll, int ExtraLight,
        double TicFraction, object? Camera, int? Sector);
    public sealed record StackedView(Point Position, double Yaw, double Pitch, double Roll, int ExtraLight, double Visibility);

    public interface Host
    {
        View Viewpoint { get; set; }
        int ViewHeight { get; }
        int SkyFlat { get; }
        double Visibility { get; }
        bool SkyboxesEnabled { get; }
        bool NoLightFade { get; }
        bool FakePlanesActive { get; }
        bool HasPortalPlanes { get; }
        Memory<short> CeilingClip { get; }
        Memory<short> FloorClip { get; }
        Plane? PopFirstPortalPlane();
        Portal GetSectorPortal(int index);
        void EnterSkybox();
        void LeaveSkybox();
        void SetVisibility(double visibility, bool noLightFade);
        void SetViewAngle();
        void SetupPolyViewport();
        void ClearSeenSprites();
        void ClearFakeFloors();
        void ClearPlanesKeepingFakePlanes();
        void ClearClipSegments(int left, int right);
        void PushDrawSegments();
        void PushSprites();
        void PopDrawSegments();
        void PopSprites();
        void PushSkySilhouette(int portalUniq, int left, int right, ReadOnlySpan<short> ceiling, ReadOnlySpan<short> floor);
        void RenderOpaqueScene();
        void Reset3DClip();
        void RenderPlanes();
        void RenderTranslucent();
        void RenderPlane(Plane plane, int alpha, bool additive, bool usePortalBlend);
        void ClearPortalPlanes();
        void RenderLinePortal(LinePortal portal, int depth);
    }

    private readonly List<LinePortal> _linePortals = [];
    private readonly HashSet<Portal> _inSkybox = new(ReferenceEqualityComparer.Instance);

    public bool InSkybox { get; internal set; }
    public int SkyboxCount { get; private set; }
    public int WindowLeft { get; private set; }
    public int WindowRight { get; private set; }
    public LinePortal? CurrentPortal { get; set; }
    public int CurrentPortalUniq { get; set; }
    public int MirrorFlags { get; set; }
    public StackedView? Stacked { get; private set; }

    public bool IsInSkybox(Portal portal) => _inSkybox.Contains(portal);

    internal int LinePortalCount => _linePortals.Count;

    internal LinePortal GetLinePortal(int index) => _linePortals[index];

    internal void SetWindow(int left, int right)
    {
        WindowLeft = left;
        WindowRight = right;
    }

    public void RenderPlanePortals()
    {
        SkyboxCount = 0;
        if (!host.HasPortalPlanes)
            return;

        host.EnterSkybox();
        InSkybox = true;
        var saved = host.Viewpoint;
        var savedVisibility = host.Visibility;
        var masked = new Stack<(Point Position, Plane Plane)>();
        Portal? activePortal = null;
        try
        {
            while (host.PopFirstPortalPlane() is { } plane)
            {
                var portal = plane.Portal;
                if (plane.Right < plane.Left || !host.SkyboxesEnabled || SkyboxCount == MaxSkyboxPlanes || portal is null)
                {
                    host.RenderPlane(plane, Opaque, false, false);
                    continue;
                }

                SkyboxCount++;
                if (portal.Kind == Kind.SkyViewpoint)
                {
                    var sky = portal.Sky ?? throw new InvalidOperationException("A sky viewpoint portal requires a camera.");
                    var view = host.Viewpoint;
                    host.Viewpoint = view with { ExtraLight = 0 };
                    host.SetVisibility(sky.VisibilityArgument * 0.25f, host.NoLightFade);
                    host.Viewpoint = host.Viewpoint with
                    {
                        Position = sky.PositionAt(view.TicFraction),
                        Yaw = saved.Yaw + (sky.PreviousYaw + DeltaAngle(sky.PreviousYaw, sky.Yaw) * view.TicFraction)
                    };
                    CopyStackedViewParameters();
                }
                else if (portal.Kind is Kind.StackedSectorThing or Kind.Portal or Kind.LinkedPortal)
                {
                    host.Viewpoint = host.Viewpoint with { ExtraLight = plane.ExtraLight };
                    host.SetVisibility(plane.Visibility, host.NoLightFade);
                    host.Viewpoint = host.Viewpoint with
                    {
                        Position = new(plane.ViewPosition.X + portal.Displacement.X,
                            plane.ViewPosition.Y + portal.Displacement.Y, plane.ViewPosition.Z),
                        Yaw = plane.ViewYaw
                    };
                }
                else
                {
                    host.RenderPlane(plane, Opaque, false, false);
                    SkyboxCount--;
                    continue;
                }

                var partner = portal.Partner > 0 ? host.GetSectorPortal(portal.Partner) : null;
                activePortal = portal;
                _inSkybox.Add(portal);
                if (partner is not null)
                    _inSkybox.Add(partner);
                host.Viewpoint = host.Viewpoint with { Camera = null, Sector = portal.Destination };
                host.SetViewAngle();
                host.SetupPolyViewport();
                host.ClearSeenSprites();
                host.ClearFakeFloors();
                host.ClearPlanesKeepingFakePlanes();
                host.ClearClipSegments(plane.Left, plane.Right);
                WindowLeft = plane.Left;
                WindowRight = plane.Right;

                var ceiling = host.CeilingClip.Span;
                var floor = host.FloorClip.Span;
                for (var x = plane.Left; x < plane.Right; x++)
                {
                    var top = plane.Top.Span[x];
                    ceiling[x] = top == short.MaxValue ? (short)host.ViewHeight : top;
                    floor[x] = top == short.MaxValue ? (short)-1 : plane.Bottom.Span[x];
                }

                host.PushDrawSegments();
                host.PushSprites();
                masked.Push((host.Viewpoint.Position, plane));
                host.PushSkySilhouette(CurrentPortalUniq, plane.Left, plane.Right, ceiling, floor);
                host.RenderOpaqueScene();
                host.Reset3DClip();
                host.RenderPlanes();
                _inSkybox.Remove(portal);
                activePortal = null;
                if (partner is not null)
                    _inSkybox.Add(partner);
            }

            while (masked.TryPeek(out var entry))
            {
                host.Viewpoint = host.Viewpoint with { Position = entry.Position };
                host.SetupPolyViewport();
                host.RenderTranslucent();
                if (entry.Plane.Alpha > 0 && entry.Plane.Texture != host.SkyFlat)
                    host.RenderPlane(entry.Plane, entry.Plane.Alpha, entry.Plane.Additive, true);
                PopMasked(masked);
            }
        }
        finally
        {
            if (activePortal is not null)
                _inSkybox.Remove(activePortal);
            while (masked.Count != 0)
                PopMasked(masked);
            host.Viewpoint = host.Viewpoint with { Camera = saved.Camera, Sector = saved.Sector, Position = saved.Position };
            host.SetVisibility(savedVisibility, host.NoLightFade);
            host.Viewpoint = saved;
            host.SetViewAngle();
            host.SetupPolyViewport();
            InSkybox = false;
            host.LeaveSkybox();
        }

        if (!host.FakePlanesActive)
            host.ClearPortalPlanes();
    }

    public void RenderLinePortals()
    {
        var count = _linePortals.Count;
        for (var index = 0; index < count; index++)
            host.RenderLinePortal(_linePortals[index], 0);
        CurrentPortal = null;
        CurrentPortalUniq = 0;
    }

    public void CopyStackedViewParameters()
    {
        var view = host.Viewpoint;
        Stacked = new(view.Position, view.Yaw, view.Pitch, view.Roll, view.ExtraLight, host.Visibility);
    }

    public void SetMainPortal(int left, int right)
    {
        WindowLeft = left;
        WindowRight = right;
        MirrorFlags = 0;
        CurrentPortal = null;
        CurrentPortalUniq = 0;
        _linePortals.Clear();
        _inSkybox.Clear();
    }

    public void AddLinePortal(object line, object? destination, bool mirror, int left, int right,
        ReadOnlySpan<short> top, ReadOnlySpan<short> bottom)
    {
        var count = right - left;
        _linePortals.Add(new(line, mirror ? line : destination, mirror, left, right,
            top.Slice(left, count).ToArray(), bottom.Slice(left, count).ToArray()));
    }

    private void PopMasked(Stack<(Point Position, Plane Plane)> masked)
    {
        masked.Pop();
        host.PopSprites();
        host.PopDrawSegments();
    }

    private static double DeltaAngle(double first, double second)
    {
        const double quarterTurn = 0x40000000;
        var bam = unchecked((int)(long)Math.Round((second - first) * (quarterTurn / 90.0)));
        return bam * (90.0 / quarterTurn);
    }
}
