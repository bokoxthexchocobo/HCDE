using System.Numerics;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Portal = HCDE.Client.VmHardwareSceneSetup1526Slice.Portal;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;

namespace HCDE.Client;

/// <summary>Registers wall portals and builds the two horizon surfaces visible from a viewpoint.</summary>
public sealed class VmHardwareWallPortal1548Slice(VmHardwareWallPortal1548Slice.Host host)
{
    public enum Kind { Sky, Horizon, Skybox, SectorStack, PlaneMirror, Mirror, LineToLine, EternityHorizon }
    public readonly record struct View(Point Position, Point Direction, bool Orthographic, int MirrorMode, bool Fullbright);
    public sealed record HorizonSurface(Sky.Surface Surface, double TextureHeight, int LightLevel, bool AbsoluteLight, uint SpecialColor)
    {
        public Vector2 Offset { get; init; }
        public Vector2 Scale { get; init; } = Vector2.One;
        public float Angle { get; init; }
    }
    public sealed record HorizonSector(HorizonSurface Floor, HorizonSurface Ceiling, Colormap Map, bool HasThreeDFloors);
    public sealed record Horizon(int Texture, Plane Plane, float TextureHeight, Vector2 Offset, Vector2 Scale, float Angle,
        int LightLevel, Colormap Map, uint SpecialColor);
    public sealed record SectorPortal(object Source, bool SkyViewpoint);
    public sealed record LinePortal(object Source, object? DestinationGroup);
    public sealed record Source(Sky.SkyInfo? Sky = null, Horizon? Horizon = null, SectorPortal? SectorPortal = null,
        object? Stack = null, Plane? PlaneMirror = null, object? MirrorLine = null, LinePortal? LinePortal = null);
    public sealed record Deferred(Render.Wall Wall, Kind Kind, Sky.PlaneSide? Side, Source Source);

    public interface Host
    {
        View? CurrentView { get; }
        bool MirrorEnvironmentMap { get; }
        int SkyFlat { get; }
        int LightLevelOffset { get; }
        IReadOnlyList<Portal?> Portals { get; }
        Render.Geometry MakeVertices(Render.Wall wall);
        object CreatePortal(Kind kind, object source);
        void AddPortal(Portal portal);
        void AddBoundary(Portal portal, Render.Wall wall);
        void MarkPlane(Portal portal, Sky.PlaneSide side);
        void AddMirrorSurface(Render.Wall wall);
        void ProcessPortalActors(object destinationGroup);
        void AddDeferredPortal(Deferred portal);
        void SubmitSkyPlane(Render.Wall wall, HorizonSector sector, Sky.PlaneSide side);
        VmHwFlat1471Slice.PlaneLight GetPlaneLight(HorizonSector sector, Sky.PlaneSide side);
    }

    private readonly Dictionary<Sky.SkyInfo, object> _skies = [];
    private readonly Dictionary<Horizon, object> _horizons = [];
    private readonly Dictionary<Plane, object> _mirrors = [];

    public void BeginScene()
    {
        _skies.Clear();
        _horizons.Clear();
        _mirrors.Clear();
    }

    public void PutPortal(Render.Wall wall, Kind kind, Source source, Sky.PlaneSide? plane = null)
    {
        if (host.CurrentView is not View view)
        {
            host.AddDeferredPortal(new Deferred(wall with { }, kind, plane, source));
            return;
        }

        wall.Vertices = host.MakeVertices(wall);
        Portal? portal = null;
        switch (kind)
        {
            case Kind.Horizon:
                var horizon = source.Horizon ?? throw MissingSource(kind);
                portal = FindOrCreate(kind, Intern(_horizons, horizon));
                break;

            case Kind.Skybox:
                var sector = source.SectorPortal ?? throw MissingSource(kind);
                portal = FindOrCreate(sector.SkyViewpoint ? kind : Kind.EternityHorizon, sector.Source,
                    register: sector.SkyViewpoint);
                break;

            case Kind.SectorStack:
                portal = FindOrCreate(kind, source.Stack ?? throw MissingSource(kind));
                break;

            case Kind.PlaneMirror:
                var mirror = source.PlaneMirror ?? throw MissingSource(kind);
                bool visible = view.Orthographic
                    ? mirror.Dot(view.Direction) < 0
                    : view.MirrorMode * mirror.Normal.Z <= 0;
                if (visible)
                    portal = FindOrCreate(kind, Intern(_mirrors, mirror));
                break;

            case Kind.Mirror:
                portal = FindOrCreate(kind, source.MirrorLine ?? throw MissingSource(kind));
                break;

            case Kind.LineToLine:
                if (source.LinePortal is not { } linked)
                    return;
                portal = VmHardwareSceneSetup1526Slice.FindPortal(host.Portals, linked.Source);
                if (portal is null)
                {
                    if (linked.DestinationGroup is { } destination)
                        host.ProcessPortalActors(destination);
                    portal = FindOrCreate(kind, linked.Source);
                }
                break;

            case Kind.Sky:
                var sky = source.Sky ?? throw MissingSource(kind);
                portal = FindOrCreate(kind, Intern(_skies, sky));
                break;
        }

        if (portal is not null)
        {
            host.AddBoundary(portal, wall with { });
            if (kind == Kind.Mirror && host.MirrorEnvironmentMap)
                host.AddMirrorSurface(wall with { Type = Render.Kind.Mirror });
        }
        wall.Vertices = new Render.Geometry(wall.Vertices.Index, 0);
        if (portal is not null && plane is Sky.PlaneSide side)
            host.MarkPlane(portal, side);
    }

    public bool DoHorizon(Render.Wall wall, HorizonSector sector)
    {
        var span = wall with { Top = new Vector2((float)sector.Ceiling.TextureHeight), Bottom = new Vector2((float)sector.Floor.TextureHeight) };
        if (host.CurrentView is not View view)
        {
            PutPortal(span, Kind.Horizon, new Source());
            return true;
        }

        double height = view.Position.Z;
        if (height < sector.Ceiling.TextureHeight)
        {
            if (height > sector.Floor.TextureHeight)
                span = span with { Bottom = new Vector2((float)height) };
            SubmitHorizonPlane(span, sector, Sky.PlaneSide.Ceiling, view.Fullbright);
            span = span with { Top = span.Bottom };
        }
        if (height > sector.Floor.TextureHeight)
        {
            span = span with { Bottom = new Vector2((float)sector.Floor.TextureHeight) };
            SubmitHorizonPlane(span, sector, Sky.PlaneSide.Floor, view.Fullbright);
        }
        return true;
    }

    private void SubmitHorizonPlane(Render.Wall wall, HorizonSector sector, Sky.PlaneSide side, bool fullbright)
    {
        HorizonSurface surface = side == Sky.PlaneSide.Floor ? sector.Floor : sector.Ceiling;
        if (surface.Surface.Flat == host.SkyFlat)
        {
            host.SubmitSkyPlane(wall, sector, side);
            return;
        }

        int light = surface.LightLevel;
        Colormap map = sector.Map;
        if (sector.HasThreeDFloors)
        {
            var band = host.GetPlaneLight(sector, side);
            if (!surface.AbsoluteLight)
                light = band.Level;
            map = map with { Light = band.Map.Light, BlendFactor = band.Map.BlendFactor, Desaturation = band.Map.Desaturation };
        }
        if (fullbright)
            map = new Colormap(0xffffff, 0, 0, 0, 0);
        Plane plane = surface.Surface.Equation;
        float textureHeight = (float)(side == Sky.PlaneSide.Ceiling ? plane.D : -plane.D);
        var horizon = new Horizon(surface.Surface.Flat, plane, textureHeight, surface.Offset, surface.Scale, surface.Angle,
            VmHwFlat1471Slice.RescaleLightLevel(light, host.LightLevelOffset), map, surface.SpecialColor);
        PutPortal(wall, Kind.Horizon, new Source(Horizon: horizon));
    }

    private Portal FindOrCreate(Kind kind, object source, bool register = true)
    {
        if (VmHardwareSceneSetup1526Slice.FindPortal(host.Portals, source) is Portal existing)
            return existing;
        var portal = new Portal(source, host.CreatePortal(kind, source));
        if (register)
            host.AddPortal(portal);
        return portal;
    }

    private static object Intern<T>(Dictionary<T, object> values, T value) where T : notnull
    {
        if (values.TryGetValue(value, out object? source))
            return source;
        source = value;
        values.Add(value, source);
        return source;
    }

    private static ArgumentException MissingSource(Kind kind) => new($"Missing source for {kind} wall portal.");
}
