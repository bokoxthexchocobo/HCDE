using System.Collections;
using System.Numerics;
using HCDE.Playsim;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;

namespace HCDE.Client;

/// <summary>Marks geometry that occludes dither targets in the hardware view.</summary>
public sealed class VmHardwareDither1528Slice(VmHardwareDither1528Slice.TraceHost traceHost)
{
    public enum TraceStatus { Stop = 0, Skip = 2, ContinueOutOfBounds = 4 }
    [Flags]
    public enum WallFlags { Top = 8192, Middle = 16384, Bottom = 32768 }
    [Flags]
    public enum FloorFlags : uint { Exists = 1, RenderPlanes = 8, ThisInside = 0x40000000 }

    public sealed class Plane(Sky.PlaneEquation equation)
    {
        public Sky.PlaneEquation Equation { get; } = equation;
        public bool Dither { get; set; }
    }

    public sealed record FloorVolume(FloorFlags Flags, Plane Top, Plane Bottom);
    public sealed record Sector(int? FirstMapSection, Plane Floor, Plane Ceiling, IReadOnlyList<FloorVolume> Volumes);
    public sealed class Side(Sector sector)
    {
        public Sector Sector { get; } = sector;
        public WallFlags Flags { get; set; }
        public int DitherCount { get; set; }
    }

    public sealed record Actor(Point Position, double Radius, double Height, Sector? Sector);
    public abstract record Hit;
    public sealed record WallHit(Point Position, Side Facing, Side? Opposite) : Hit;
    public sealed record PlaneHit(Point Position, Point Direction, Sector Sector, Sky.PlaneSide Side) : Hit;
    public sealed record ActorHit(Actor? Actor) : Hit;
    public sealed record Ray(Point Origin, Sector StartSector, Point Direction, double Distance, Actor Ignore,
        int TraceFlags);

    public interface TraceHost
    {
        Sector FindRenderSector(Point position);
        void Trace(Ray ray, Func<Hit, TraceStatus> onHit);
    }

    public interface CoronaHost
    {
        Matrix4x4 HudProjection { get; }
        ulong FrameTime { get; }
        void EnableDepthTest(bool enabled);
        void SetDepthMask(bool enabled);
        void UploadHudViewpoint(Draw.Uniforms uniforms);
        void SetNormalTextureMode();
        void BindViewpoint(int index);
    }

    public static TraceStatus TraceCallbackForDitherTransparency(Hit hit, BitArray currentMapSections)
    {
        switch (hit)
        {
            case WallHit wall when IsVisible(wall.Facing.Sector, currentMapSections):
                MarkWall(wall);
                break;
            case PlaneHit plane when IsVisible(plane.Sector, currentMapSections):
                MarkPlane(plane);
                break;
        }
        return TraceStatus.ContinueOutOfBounds;
    }

    public void SetDitherTransparency(Actor? actor, Projection.View view, BitArray currentMapSections)
    {
        if (actor?.Sector is not { } sector)
            return;

        var horizontalX = view.YawSin * actor.Radius;
        var horizontalY = view.YawCos * actor.Radius;
        var position = actor.Position;
        var delta = new Point(position.X - view.Position.X, position.Y - view.Position.Y, position.Z - view.Position.Z);
        if (view.Orthographic)
        {
            var span = 5 * view.CameraOffsetLength;
            // Plane mirrors can flip PitchSin after the view direction is computed.
            delta = new(span * view.YawCos * view.PitchCos, span * view.YawSin * view.PitchCos,
                -span * Math.Sin(view.Pitch * (Math.PI / 180)));
        }

        var length = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y + delta.Z * delta.Z);
        var inverse = length == 0 ? 0 : 1 / length;
        var direction = new Point(delta.X * inverse, delta.Y * inverse, delta.Z * inverse);
        var distance = length - actor.Radius;
        var start = new Point(position.X - delta.X - horizontalX, position.Y - delta.Y + horizontalY,
            position.Z - delta.Z + actor.Height * .25);
        Func<Hit, TraceStatus> markGeometry = hit => TraceCallbackForDitherTransparency(hit, currentMapSections);

        for (var column = 0; column < 3; column++)
        {
            var startSector = traceHost.FindRenderSector(start);
            Trace(start, startSector);
            Trace(start with { Z = start.Z + actor.Height * .5 }, startSector);
            start = start with { X = start.X + horizontalX, Y = start.Y - horizontalY };
        }

        foreach (var volume in sector.Volumes)
        {
            volume.Top.Dither = true;
            volume.Bottom.Dither = true;
        }

        void Trace(Point origin, Sector startSector) =>
            traceHost.Trace(new(origin, startSector, direction, distance, actor, VmPMapLineTrace1170Slice.TracePortalRestrict),
                markGeometry);
    }

    public static TraceStatus CheckForViewpointActor(Hit hit, Actor? viewActor)
        => hit is ActorHit { Actor: { } actor } && ReferenceEquals(actor, viewActor)
            ? TraceStatus.Skip : TraceStatus.Stop;

    public static void DrawCoronas(Draw.DrawInfo info, CoronaHost host)
    {
        host.EnableDepthTest(false);
        host.SetDepthMask(false);
        try
        {
            host.UploadHudViewpoint(info.ViewUniforms with
            {
                ViewMatrix = Matrix4x4.Identity,
                Projection = host.HudProjection
            });
            info.LastFrameTime = host.FrameTime;
        }
        finally
        {
            host.SetNormalTextureMode();
            host.BindViewpoint(info.ViewpointIndex);
            host.EnableDepthTest(true);
            host.SetDepthMask(true);
        }
    }

    private static bool IsVisible(Sector sector, BitArray currentMapSections) =>
        sector.FirstMapSection is { } section && currentMapSections[section];

    private static void MarkWall(WallHit hit)
    {
        var front = hit.Facing.Sector;
        var position = hit.Position;
        var bottom = front.Floor.Equation.HeightAt(position);
        var top = front.Ceiling.Equation.HeightAt(position);
        if (hit.Opposite is { } opposite)
        {
            var back = opposite.Sector;
            bottom = Math.Max(bottom, back.Floor.Equation.HeightAt(position));
            top = Math.Min(top, back.Ceiling.Equation.HeightAt(position));
            hit.Facing.Flags |= position.Z <= bottom ? WallFlags.Bottom
                : position.Z < top ? WallFlags.Middle : WallFlags.Top;
            hit.Facing.DitherCount = Math.Max(1, back.Volumes.Count);
        }
        else if (position.Z >= bottom && position.Z <= top)
        {
            hit.Facing.Flags |= WallFlags.Middle;
            hit.Facing.DitherCount = 1;
        }
    }

    private static void MarkPlane(PlaneHit hit)
    {
        var floor = hit.Side == Sky.PlaneSide.Floor;
        var plane = floor ? hit.Sector.Floor : hit.Sector.Ceiling;
        if (!(plane.Equation.Dot(hit.Direction) < 0))
            return;
        if (hit.Position.Z == plane.Equation.HeightAt(hit.Position))
        {
            plane.Dither = true;
            return;
        }

        const FloorFlags rendered = FloorFlags.Exists | FloorFlags.RenderPlanes;
        foreach (var volume in hit.Sector.Volumes)
        {
            if ((volume.Flags & (rendered | FloorFlags.ThisInside)) != rendered)
                continue;
            var surface = floor ? volume.Top : volume.Bottom;
            if (hit.Position.Z == surface.Equation.HeightAt(hit.Position))
            {
                surface.Dither = true;
                return;
            }
        }
    }
}
