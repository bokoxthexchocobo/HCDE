using System.Runtime.InteropServices;
using Pass = HCDE.Client.VmSwPortalPass1487Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Canvas = HCDE.Client.VmSwScene1478Slice.Canvas;

namespace HCDE.Client;

/// <summary>Renders recursive software line portals and mirrors.</summary>
public sealed class VmSwLinePortal1488Slice(Pass portals, VmSwLinePortal1488Slice.Host host)
{
    private const int XFlip = 1;
    private const uint MaybeInvisible = VmSwScene1478Slice.MaybeInvisible;
    private const double EqualEpsilon = 1.0 / 65536;

    public interface Host : Pass.Host
    {
        int RecursionLimit { get; }
        double FocalTangent { get; }
        bool ShowViewer { get; }
        Canvas Target { get; }
        ReadOnlyMemory<uint> BasePalette { get; }
        byte BlackPaletteIndex { get; }
        Point PathStart { get; set; }
        Point PathEnd { get; set; }
        (Point First, Point Second) GetLineEndpoints(object line);
        Point TranslateXY(object line, Point point);
        double TranslateZ(object line, double z);
        double TranslateYaw(object line, double yaw);
        bool IsOnBackSide(Point point, object destination);
        uint GetCameraRenderFlags(object camera);
        void SetCameraRenderFlags(object camera, uint flags);
        void SetViewTrig(double sin, double cos, double tanSin, double tanCos);
        void IncrementValidCount();
    }

    public bool IsInMirrorRecursively { get; private set; }

    public void Render(Pass.LinePortal portal, int depth = 0)
    {
        if (depth >= host.RecursionLimit)
        {
            FillRecursionLimit(portal);
            return;
        }

        var start = host.Viewpoint;
        var pathStart = host.PathStart;
        var pathEnd = host.PathEnd;
        var savedVisibility = start.Camera is { } camera && (host.GetCameraRenderFlags(camera) & MaybeInvisible) != 0;
        SetMaybeInvisible(start.Camera, false);
        portals.CurrentPortalUniq++;
        var childStart = portals.LinePortalCount;
        var previousPortal = portals.CurrentPortal;
        var previousMirrorFlags = portals.MirrorFlags;
        var completed = false;
        try
        {
            if (portal.Mirror)
            {
                IsInMirrorRecursively = true;
                var (first, second) = host.GetLineEndpoints(portal.Line);
                var reflected = Reflect(start.Position, first, second);
                var lineAngle = Math.Atan2(second.Y - first.Y, second.X - first.X) * (180.0 / Math.PI);
                host.Viewpoint = start with { Position = reflected, Yaw = lineAngle * 2 - start.Yaw };
            }
            else
            {
                var translated = host.TranslateXY(portal.Line, start.Position);
                translated = translated with { Z = host.TranslateZ(portal.Line, start.Position.Z) };
                host.Viewpoint = start with { Position = translated, Yaw = host.TranslateYaw(portal.Line, start.Yaw) };
                host.PathStart = host.TranslateXY(portal.Line, pathStart) with { Z = pathStart.Z };
                host.PathEnd = host.TranslateXY(portal.Line, pathEnd) with { Z = pathEnd.Z };
                if (!host.ShowViewer && start.Camera is not null && portal.Destination is { } destination
                    && host.IsOnBackSide(host.PathStart, destination) != host.IsOnBackSide(host.PathEnd, destination))
                {
                    var distance = Distance(host.PathStart, host.PathEnd);
                    if (distance > EqualEpsilon && Distance(translated, host.PathStart) + Distance(translated, host.PathEnd) < distance + 1)
                        SetMaybeInvisible(start.Camera, true);
                }
            }

            var radians = host.Viewpoint.Yaw * (Math.PI / 180.0);
            var sin = Math.Sin(radians);
            var cos = Math.Cos(radians);
            host.SetViewTrig(sin, cos, host.FocalTangent * sin, host.FocalTangent * cos);
            portals.CopyStackedViewParameters();
            host.IncrementValidCount();
            portals.CurrentPortal = portal;
            host.ClearPlanesKeepingFakePlanes();
            host.ClearClipSegments(portal.Left, portal.Right);
            portals.SetWindow(portal.Left, portal.Right);
            if (portal.Mirror)
                portals.MirrorFlags ^= XFlip;
            host.SetupPolyViewport();

            host.EnterSkybox();
            int? lastUniq = null;
            try
            {
                portals.InSkybox = false;
                portal.Top.Span.CopyTo(host.CeilingClip.Span[portal.Left..]);
                portal.Bottom.Span.CopyTo(host.FloorClip.Span[portal.Left..]);
                host.RenderOpaqueScene();
                host.Reset3DClip();
                if (!savedVisibility)
                    SetMaybeInvisible(host.Viewpoint.Camera, false);

                host.RenderPlanes();
                portals.RenderPlanePortals();
                var parentUniq = portals.CurrentPortalUniq;
                var childEnd = portals.LinePortalCount;
                for (var index = childStart; index < childEnd; index++)
                    Render(portals.GetLinePortal(index), depth + 1);

                lastUniq = portals.CurrentPortalUniq;
                portals.CurrentPortalUniq = parentUniq;
                host.RenderTranslucent();
            }
            finally
            {
                try { host.LeaveSkybox(); }
                finally
                {
                    if (lastUniq.HasValue)
                        portals.CurrentPortalUniq = lastUniq.Value;
                }
            }
            completed = true;
        }
        finally
        {
            if (!completed)
                SetMaybeInvisible(start.Camera, savedVisibility);
            portals.CurrentPortal = previousPortal;
            portals.MirrorFlags = previousMirrorFlags;
            IsInMirrorRecursively = false;
            host.Viewpoint = host.Viewpoint with { Position = start.Position, Yaw = start.Yaw };
            host.PathStart = pathStart;
            host.PathEnd = pathEnd;
            host.SetupPolyViewport();
        }
    }

    private void FillRecursionLimit(Pass.LinePortal portal)
    {
        var target = host.Target;
        var color = host.BlackPaletteIndex;
        var pixels = target.Pixels.Span;
        var bgra = target.Bgra ? MemoryMarshal.Cast<byte, uint>(pixels) : Span<uint>.Empty;
        var packed = target.Bgra ? host.BasePalette.Span[color] : 0u;
        for (var x = Math.Max(portal.Left, 0); x < Math.Min(portal.Right, target.Width); x++)
        {
            var local = x - portal.Left;
            var top = Math.Max(0, (int)portal.Top.Span[local]);
            var bottom = Math.Min(target.Height - 1, (int)portal.Bottom.Span[local]);
            for (var y = top; y <= bottom; y++)
            {
                if (target.Bgra)
                    bgra[x + y * target.Pitch] = packed;
                else
                    pixels[x + y * target.Pitch] = color;
            }
        }
    }

    private void SetMaybeInvisible(object? camera, bool invisible)
    {
        if (camera is null)
            return;
        var flags = host.GetCameraRenderFlags(camera);
        host.SetCameraRenderFlags(camera, invisible ? flags | MaybeInvisible : flags & ~MaybeInvisible);
    }

    private static Point Reflect(Point position, Point first, Point second)
    {
        var dx = second.X - first.X;
        var dy = second.Y - first.Y;
        if (dx == 0)
            return position with { X = first.X - position.X + first.X };
        if (dy == 0)
            return position with { Y = first.Y - position.Y + first.Y };

        var r = ((position.X - first.X) * dx + (position.Y - first.Y) * dy) / (dx * dx + dy * dy);
        return new((first.X + r * dx) * 2 - position.X, (first.Y + r * dy) * 2 - position.Y, position.Z);
    }

    private static double Distance(Point a, Point b)
    {
        var x = a.X - b.X;
        var y = a.Y - b.Y;
        var z = a.Z - b.Z;
        return Math.Sqrt(x * x + y * y + z * z);
    }
}
