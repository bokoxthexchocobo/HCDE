using System.Numerics;
using PortalMath = HCDE.Playsim.VmPortalClipTranslate;
using Clip = HCDE.Client.VmVisibilityClipper1463Slice;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Frames = HCDE.Client.VmHardwarePortalStencil1532Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Render = HCDE.Client.VmHardwareSceneRender1527Slice;
using Setup = HCDE.Client.VmHardwareSceneSetup1526Slice;

namespace HCDE.Client;

/// <summary>Clips and transforms viewpoints for hardware line portals and mirrors.</summary>
public sealed class VmHardwareLinePortal1533Slice(Frames frames, Setup setup, VmHardwareLinePortal1533Slice.Host host)
{
    private const uint HalfTurn = 0x80000000;
    private const double BamScale = 0x40000000 / 90d;
    private const uint RadarPadding = 0x00200000;
    private const uint MaybeInvisible = 0x02000000;

    public enum ClipResult { InFront, Inside }
    public readonly record struct Line(Lines.Vertex First, Lines.Vertex Second)
    {
        public double Dx => Second.X - First.X;
        public double Dy => Second.Y - First.Y;
    }
    public sealed record Mirror(Line Line, int? FirstSideMapSection);
    public sealed record Destination(Line Line, int FrontMapSection, bool Polyobject);
    public sealed record Link(PortalMath.TranslatePortalContext Transform, Line DestinationLine,
        IReadOnlyList<Line> Aperture, IReadOnlyList<Destination> DestinationLines);
    public sealed record Settings(int RecursionLimit, Setup.ViewWindow Window, Setup.CameraAngles CameraAngles,
        float PixelStretch);

    public interface Host
    {
        Render.Camera? FindCamera(Draw.DrawInfo info);
        int FindMapSection(Lines.Vertex position);
        void RenderAttachedActors(Link link, Draw.DrawInfo info);
    }

    public static void ClearClipper(Draw.DrawInfo inner, Clip clipper, IReadOnlyList<Line> aperture,
        Settings settings, bool radar)
    {
        var outer = inner.Outer ?? throw new InvalidOperationException("Portal clipper requires an outer draw info.");
        var from = outer.Viewpoint.Projection;
        var to = inner.Viewpoint.Projection;
        var angleOffset = DeltaAngle(from.Yaw, to.Yaw);
        var position = radar ? from.OffsetPosition : from.Position;
        var padding = radar ? RadarPadding : 0;
        clipper.Clear();
        clipper.Add(0, uint.MaxValue);
        foreach (var line in aperture)
        {
            var start = Angle(line.Second.X - position.X, line.Second.Y - position.Y) + angleOffset;
            var end = Angle(line.First.X - position.X, line.First.Y - position.Y) + angleOffset;
            if (DeltaAngle(end, start) < 0)
                clipper.Remove(Projection.AngleToPseudo(unchecked(BinaryAngle(start) + padding)),
                    Projection.AngleToPseudo(unchecked(BinaryAngle(end) - padding)));
        }
        if (!radar)
            AddFrustum(inner, clipper, settings);
        clipper.SetSilhouette();
    }

    public static ClipResult ClipSegment(Line portal, Line? segmentLine, Projection.Point viewpoint)
    {
        if (segmentLine is not { } line)
            return ClipResult.Inside;
        return PortalMath.ClipLineToPortal(line.First.X, line.First.Y, line.Second.X, line.Second.Y,
            portal.First.X, portal.First.Y, portal.Second.X, portal.Second.Y, portal.Dx, portal.Dy, viewpoint.X, viewpoint.Y)
            ? ClipResult.InFront : ClipResult.Inside;
    }

    public static ClipResult ClipSubsector(Line portal, IEnumerable<Lines.Vertex> segmentStarts)
    {
        foreach (var vertex in segmentStarts)
        {
            if (ClipPoint(portal, vertex) == ClipResult.Inside)
                return ClipResult.Inside;
        }
        return ClipResult.InFront;
    }

    public static ClipResult ClipPoint(Line portal, Lines.Vertex point)
        => PortalMath.GetLineSide(point.X, point.Y, portal.First.X, portal.First.Y, portal.Dx, portal.Dy) > 0
            ? ClipResult.InFront : ClipResult.Inside;

    public bool SetupMirror(Draw.DrawInfo inner, Mirror mirror, Clip clipper, Settings settings)
    {
        if (frames.RenderDepth > settings.RecursionLimit)
            return false;
        var view = inner.Viewpoint;
        frames.OuterViewAllowsOutOfBounds = view.OutOfBounds;
        if (mirror.FirstSideMapSection is { } section)
            inner.CurrentMapSections[section] = true;
        inner.ClipPortal = mirror;
        var line = mirror.Line;
        var reflected = Reflect(view.Projection.Position, line, frames.RenderDepth);
        var yaw = Angle(line.Dx, line.Dy) * 2 - view.Projection.Yaw;
        inner.Viewpoint = view with
        {
            Projection = view.Projection with { Position = reflected, Yaw = yaw },
            ShowViewer = true,
            ViewActor = null
        };
        frames.MirrorFlags++;
        try
        {
            ApplyView(inner, line, settings);
            clipper.Clear();
            AddFrustum(inner, clipper, settings);
            if (!inner.Viewpoint.OutOfBounds)
            {
                var projector = new Projection(clipper);
                var projection = inner.Viewpoint.Projection;
                clipper.Add(projector.PointToPseudoAngle(projection, line.Second.X, line.Second.Y),
                    projector.PointToPseudoAngle(projection, line.First.X, line.First.Y));
            }
            return true;
        }
        catch
        {
            ShutdownMirror();
            throw;
        }
    }

    public void ShutdownMirror() => frames.MirrorFlags--;

    public bool SetupLineToLine(Draw.DrawInfo inner, Link link, Clip clipper, Settings settings, bool radar = false)
    {
        if (frames.RenderDepth > settings.RecursionLimit)
            return false;
        var view = inner.Viewpoint;
        frames.OuterViewAllowsOutOfBounds = view.OutOfBounds;
        inner.ClipPortal = link;
        var transform = link.Transform;
        var position = TranslateXY(transform, view.Projection.Position);
        var actorPosition = TranslateXY(transform, view.ActorPosition);
        var yaw = PortalMath.TranslatePortalAngle(transform, view.Projection.Yaw);
        position = TranslateZ(transform, position);
        var start = TranslateXY(transform, view.PathStart);
        var end = TranslateXY(transform, view.PathEnd);
        var offsetPosition = TranslateZ(transform, TranslateXY(transform, view.Projection.OffsetPosition));
        var destination = link.DestinationLine;
        if (!view.ShowViewer && host.FindCamera(inner) is { } camera &&
            ClipPoint(destination, new(start.X, start.Y)) != ClipPoint(destination, new(end.X, end.Y)))
        {
            var pathLength = Distance(start, end);
            if (pathLength > PortalMath.EqualEpsilon && Distance(position, start) + Distance(position, end) < pathLength + 1)
                camera.RenderFlags |= MaybeInvisible;
        }

        foreach (var boundary in link.DestinationLines)
        {
            var section = boundary.Polyobject ? host.FindMapSection(boundary.Line.First) : boundary.FrontMapSection;
            inner.CurrentMapSections[section] = true;
        }
        inner.Viewpoint = view with
        {
            Projection = view.Projection with { Position = position, OffsetPosition = offsetPosition, Yaw = yaw },
            ActorPosition = actorPosition,
            PathStart = start,
            PathEnd = end,
            ViewActor = null
        };
        ApplyView(inner, destination, settings);
        ClearClipper(inner, clipper, link.Aperture, settings, radar);
        return true;
    }

    public void RenderAttached(Link link, Draw.DrawInfo inner) => host.RenderAttachedActors(link, inner);

    private void ApplyView(Draw.DrawInfo inner, Line clipLine, Settings settings)
    {
        inner.ViewUniforms = inner.ViewUniforms with
        {
            ClipLine = new((float)clipLine.First.X, (float)clipLine.First.Y, (float)clipLine.Dx, (float)clipLine.Dy),
            ClipHeight = 0
        };
        var position = inner.Viewpoint.Projection.Position;
        setup.SetupView(inner, settings.Window, settings.CameraAngles, new((float)position.X, (float)position.Y, (float)position.Z),
            settings.PixelStretch,
            (frames.MirrorFlags & 1) != 0, (frames.PlaneMirrorFlags & 1) != 0);
    }

    private static void AddFrustum(Draw.DrawInfo info, Clip clipper, Settings settings)
    {
        var angle = Setup.FrustumAngle(info.Viewpoint, settings.Window, settings.CameraAngles.HardwarePitch);
        if (angle >= HalfTurn)
            return;
        var yaw = BinaryAngle(info.Viewpoint.Projection.Yaw);
        clipper.Add(Projection.AngleToPseudo(unchecked(yaw + angle)), Projection.AngleToPseudo(unchecked(yaw - angle)));
    }

    private static Projection.Point Reflect(Projection.Point point, Line line, int depth)
    {
        var x = line.First.X;
        var y = line.First.Y;
        var dx = line.Dx;
        var dy = line.Dy;
        if (dx == 0)
            return point with { X = 2 * x - point.X + (point.X < x ? -.1 : .1) };
        if (dy == 0)
            return point with { Y = 2 * y - point.Y + (point.Y < y ? -.1 : .1) };

        var ratio = ((point.X - x) * dx + (point.Y - y) * dy) / (dx * dx + dy * dy);
        var normal = Vector2.Normalize(new((float)-dx, (float)dy));
        return new(2 * (x + ratio * dx) - point.X + normal.Y * depth / 2f,
            2 * (y + ratio * dy) - point.Y + normal.X * depth / 2f, point.Z);
    }

    private static Projection.Point TranslateXY(PortalMath.TranslatePortalContext transform, Projection.Point point)
    {
        var x = point.X;
        var y = point.Y;
        PortalMath.TranslatePortalXy(transform, ref x, ref y);
        return point with { X = x, Y = y };
    }

    private static Projection.Point TranslateZ(PortalMath.TranslatePortalContext transform, Projection.Point point)
    {
        var z = point.Z;
        PortalMath.TranslatePortalZ(transform, ref z);
        return point with { Z = z };
    }

    private static double Distance(Projection.Point a, Projection.Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        var dz = a.Z - b.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private static double Angle(double x, double y) => Math.Atan2(y, x) * (180 / Math.PI);
    private static uint BinaryAngle(double degrees) => unchecked((uint)(long)Math.Round(degrees * BamScale));
    private static double DeltaAngle(double from, double to) => unchecked((int)BinaryAngle(to - from)) / BamScale;
}
