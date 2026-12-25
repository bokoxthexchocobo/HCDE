using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Projection = HCDE.Client.VmSwMaskedSprite1482Slice.Wall;
using Texture = HCDE.Client.VmSwTexture1479Slice;

namespace HCDE.Client;

/// <summary>Dispatches software draw segments and prepares masked wall clips.</summary>
public sealed class VmSwDrawSegment1483Slice(VmSwDrawSegment1483Slice.Host host)
{
    private const int Opaque = 1 << 16;

    public enum Tier { Middle, Top }

    public sealed record Sector(Plane Ceiling, Plane Floor, double CeilingTextureZ, double FloorTextureZ);
    public sealed record Line(Point First, Point Second, Sector Front, Sector? Back, int MiddleTexture,
        double YScale, double YOffset, bool BottomPegged, bool WrapMiddle, bool ClipMiddle,
        bool MaskedTextureCompatibility, bool Additive, double Alpha, double? SideAlpha);
    public sealed record Segment(Line Line, Projection Projection, ReadOnlyMemory<short> CeilingClip,
        ReadOnlyMemory<short> FloorClip, object TextureCoordinates, bool FogBoundary, bool TranslucentMiddle,
        bool Front3DFloorWall, bool Back3DFloorWall);
    public sealed record WallTexture(Texture Texture, double ScaledHeight, double ScaleY, bool WorldPanning);
    public sealed record FloorWall(byte Alpha, bool Additive, object Model);
    public sealed record WallDraw(Segment Segment, Tier Tier, WallTexture Texture, Sector LightSector,
        int Start, int End, ReadOnlyMemory<short> CeilingClip, ReadOnlyMemory<short> FloorClip,
        object TextureCoordinates, bool Additive, int Alpha);
    public readonly record struct FloorClip(double? Top, double? Bottom, bool DownToUp = false);

    public interface Host
    {
        double ViewZ { get; }
        float UpperViewSlope { get; }
        float LowerViewSlope { get; }
        bool Skybox { get; }
        bool MirrorX { get; }
        WallTexture GetPalettedTexture(int id, bool animate, bool checkCompatibility);
        short[] ProjectHeight(Segment segment, double relativeZ);
        short[] ProjectPlane(Segment segment, Plane plane, bool mirrorX);
        Sector FakeFlat(Sector front);
        object GetFogLight(Segment segment, Sector lightSector);
        object Get3DFloorCoordinates(Segment segment, FloorWall floor, WallTexture texture);
        void DrawWall(WallDraw wall);
        void DrawFog(Segment segment, int start, int end, ReadOnlyMemory<short> ceiling,
            ReadOnlyMemory<short> floor, object light);
        void DrawDecals(WallDraw wall);
        void Render3DFloorWallRange(Segment segment, int start, int end, FloorClip clip,
            Action<FloorWall, double, double, WallTexture> draw);
        void MarkDrawn(Segment segment, int start, int end);
    }

    public void Render(Segment segment, int start, int end, FloorClip clip)
    {
        if (segment.FogBoundary)
            RenderFog(segment, start, end, clip);
        if (segment.TranslucentMiddle)
            RenderWall(segment, start, end, clip);
        var hasFloorWalls = segment.Front3DFloorWall || segment.Back3DFloorWall;
        if (hasFloorWalls)
            host.Render3DFloorWallRange(segment, start, end, clip,
                (floor, top, bottom, texture) => Render3DFloorWall(segment, start, end, floor, top, bottom, texture));
        if (segment.FogBoundary || segment.TranslucentMiddle || hasFloorWalls)
            host.MarkDrawn(segment, start, end);
    }

    public void RenderWall(Segment segment, int start, int end, FloorClip clip)
    {
        var line = segment.Line;
        var texture = host.GetPalettedTexture(line.MiddleTexture, true, line.MaskedTextureCompatibility);
        var ceiling = segment.CeilingClip;
        var floor = segment.FloorClip;
        var viewZ = host.ViewZ;

        if (!line.WrapMiddle)
        {
            var (top, bottom) = GetNoWrapMidTextureZ(line, texture, viewZ);
            var depth1 = segment.Projection.Depth1;
            var depth2 = segment.Projection.Depth2;
            if (host.LowerViewSlope * depth1 < -top && host.LowerViewSlope * depth2 < -top)
                return;
            if (host.UpperViewSlope * depth1 > -bottom && host.UpperViewSlope * depth2 > -bottom)
                return;
            if ((clip.Bottom is { } clipBottom && top < clipBottom - viewZ)
                || (clip.Top is { } clipTop && bottom > clipTop - viewZ))
                return;

            if (clip.Top.HasValue || clip.Bottom.HasValue)
            {
                var (wallTop, wallBottom) = GetMaskedWallTopBottom(line, clip);
                top = Math.Min(top, wallTop - viewZ);
                bottom = Math.Max(bottom, wallBottom - viewZ);
            }
            if (clip.Top is { } topZ)
                top = Math.Min(top, topZ - viewZ);
            if (clip.Bottom is { } bottomZ)
                bottom = Math.Max(bottom, bottomZ - viewZ);

            var upper = ProjectAndClip(segment, top, start, end, topEdge: true);
            var lower = ProjectAndClip(segment, bottom, start, end, topEdge: false);
            if (host.Skybox && line.ClipMiddle)
                ClipMidTexture(segment, start, end, upper, lower);
            ceiling = upper;
            floor = lower;
        }
        else
        {
            if (host.Skybox && line.ClipMiddle)
            {
                // Native clips scratch projections here. Wrapped walls still use the segment clips
                // unless the 3D floor clip below replaces them.
                var upper = ceiling.ToArray();
                var lower = floor.ToArray();
                ClipMidTexture(segment, start, end, upper, lower);
            }
            if (clip.Top is { } top)
                ceiling = ProjectAndClip(segment, top - viewZ, start, end, topEdge: true);
            if (clip.Bottom is { } bottom)
                floor = ProjectAndClip(segment, bottom - viewZ, start, end, topEdge: false);
        }

        var lightSector = host.FakeFlat(line.Front);
        var alpha = (int)Math.Round((double)(float)Math.Min(line.SideAlpha ?? line.Alpha, 1) * Opaque);
        host.DrawWall(new(segment, Tier.Middle, texture, lightSector, start, end, ceiling, floor,
            segment.TextureCoordinates, line.Additive, alpha));
    }

    public void Render3DFloorWall(Segment segment, int start, int end, FloorWall floor,
        double top, double bottom, WallTexture texture)
    {
        var alpha = floor.Alpha * Opaque / 255;
        if (alpha <= 0)
            return;

        // The native range swaps the sectors for front-only walls before selecting back lighting.
        var lightSector = segment.Line.Front;
        var ceiling = ProjectAndClip(segment, top - host.ViewZ, start, end, topEdge: true);
        var floorClip = ProjectAndClip(segment, bottom - host.ViewZ, start, end, topEdge: false);
        var coordinates = host.Get3DFloorCoordinates(segment, floor, texture);
        var draw = new WallDraw(segment, Tier.Top, texture, lightSector, start, end, ceiling, floorClip,
            coordinates, floor.Additive, alpha);
        host.DrawWall(draw);
        host.DrawDecals(draw);
    }

    public void RenderFog(Segment segment, int start, int end, FloorClip clip)
    {
        var ceiling = clip.Top is { } top
            ? ProjectAndClip(segment, top - host.ViewZ, start, end, topEdge: true) : segment.CeilingClip;
        var floor = clip.Bottom is { } bottom
            ? ProjectAndClip(segment, bottom - host.ViewZ, start, end, topEdge: false) : segment.FloorClip;
        var lightSector = host.FakeFlat(segment.Line.Front);
        host.DrawFog(segment, start, end, ceiling, floor, host.GetFogLight(segment, lightSector));
    }

    private short[] ProjectAndClip(Segment segment, double z, int start, int end, bool topEdge)
    {
        var projected = host.ProjectHeight(segment, z);
        var clip = (topEdge ? segment.CeilingClip : segment.FloorClip).Span;
        for (var x = start; x < end; x++)
            projected[x] = topEdge ? Math.Max(projected[x], clip[x]) : Math.Min(projected[x], clip[x]);
        return projected;
    }

    private void ClipMidTexture(Segment segment, int start, int end, Span<short> upper, Span<short> lower)
    {
        var line = segment.Line;
        var ceiling = host.ProjectPlane(segment, line.Front.Ceiling, host.MirrorX);
        for (var x = start; x < end; x++)
            upper[x] = Math.Max(upper[x], ceiling[x]);
        var floor = host.ProjectPlane(segment, line.Front.Floor, host.MirrorX);
        for (var x = start; x < end; x++)
            lower[x] = Math.Min(lower[x], floor[x]);
    }

    public static (double Top, double Bottom) GetMaskedWallTopBottom(Line line, FloorClip clip)
    {
        var top = Math.Max(HeightAt(line.Front.Ceiling, line.First), HeightAt(line.Front.Ceiling, line.Second));
        var bottom = Math.Min(HeightAt(line.Front.Floor, line.First), HeightAt(line.Front.Floor, line.Second));
        if (clip.Top.HasValue)
            top = Math.Min(top, clip.Top.Value);
        if (clip.Bottom.HasValue)
            bottom = Math.Max(bottom, clip.Bottom.Value);
        return (top, bottom);
    }

    public static (double Top, double Bottom) GetNoWrapMidTextureZ(Line line, WallTexture texture, double viewZ)
    {
        var back = line.Back ?? throw new InvalidOperationException("A masked middle texture requires a back sector.");
        var height = texture.ScaledHeight / Math.Abs(line.YScale);
        var middle = line.BottomPegged
            ? Math.Max(line.Front.FloorTextureZ, back.FloorTextureZ) + height
            : Math.Min(line.Front.CeilingTextureZ, back.CeilingTextureZ);
        var offset = line.YOffset;
        if (texture.WorldPanning)
            offset /= Math.Abs(texture.ScaleY * line.YScale);
        var top = middle + offset - viewZ;
        return (top, top - height);
    }

    private static double HeightAt(Plane plane, Point point) =>
        (plane.D + plane.Normal.X * point.X + plane.Normal.Y * point.Y) * (-1.0 / plane.Normal.Z);
}
