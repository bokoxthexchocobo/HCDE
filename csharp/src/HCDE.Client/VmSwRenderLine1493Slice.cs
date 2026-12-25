using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Projection = HCDE.Client.VmSwWallProjection1486Slice;

namespace HCDE.Client;

/// <summary>Classifies visible software wall lines and submits them to the segment clipper.</summary>
public sealed class VmSwRenderLine1493Slice(VmSwRenderLine1493Slice.Host host)
{
    public sealed record Portal(bool MergeAllowed);
    public sealed record Surface(Plane Plane, int Texture, object? Transform, int Light, int Visibility, Portal Portal);
    public sealed record Sector(Surface Floor, Surface Ceiling, int Light, Colormap Colormap, bool HasLightList);
    public sealed record Line(Point Origin, Point Delta, bool ReverseSide, bool VisualPortal,
        bool TopTexture, bool MiddleTexture, bool BottomTexture);
    public sealed record Segment(Point First, Point Second, Line? Line, Sector? Back);
    public sealed class Subsector
    {
        public bool Drawn { get; set; }
    }

    public sealed record View(Point Position, Projection.View Projection, int Left, int Right, bool Mirror,
        bool InSkybox, object? PortalDestination, int SkyFlat);
    public sealed record FakeFloor(bool FakeBack, bool ClipBottomFront, bool ClipTopFront);
    public readonly record struct Heights(double Floor1, double Floor2, double Ceiling1, double Ceiling2);
    public sealed record Wall(Segment Segment, Subsector Subsector, Sector Front, Sector? Back, Heights FrontHeights,
        Heights BackHeights, Projection.Coords Coords, object? FloorPlane, object? CeilingPlane,
        FakeFloor FakeFloor, bool DoorClosed);

    public interface Host
    {
        bool ClipToPortal(Line line, object destination, Point position);
        Sector FakeFlat(Sector back, Segment segment, int left, int right, double ceiling1, double ceiling2);
        bool Check(int left, int right);
        bool Clip(int left, int right, bool solid, Wall wall);
    }

    public void Render(View view, Segment segment, Subsector subsector, Sector front, Sector? fakeBack,
        object? floorPlane, object? ceilingPlane, FakeFloor fakeFloor)
    {
        var first = Relative(segment.First, view.Position);
        var second = Relative(segment.Second, view.Position);
        if (first.Y * (first.X - second.X) + first.X * (second.Y - first.Y) >= 0)
            return;

        var line = segment.Line;
        Projection.Segment? textureSegment = line is null ? null :
            new(segment.First, segment.Second, line.Origin, line.Delta, line.ReverseSide);
        if (Projection.ProjectEndpoints(view.Projection, first, second, view.Mirror, textureSegment) is not { } coords)
            return;
        var left = coords.Projection.X1;
        var right = coords.Projection.X2;
        if (left >= view.Right || right <= view.Left)
            return;

        if (line is null)
        {
            if (host.Check(left, right))
                subsector.Drawn = true;
            return;
        }
        if (!view.InSkybox && view.PortalDestination is { } destination && host.ClipToPortal(line, destination, view.Position))
            return;

        var frontHeights = Sample(front, segment);
        var back = fakeFloor.FakeBack ? fakeBack : segment.Back;
        Heights backHeights = default;
        if (back is not null)
        {
            if (!fakeFloor.FakeBack)
                back = host.FakeFlat(back, segment, left, right, frontHeights.Ceiling1, frontHeights.Ceiling2);
            backHeights = Sample(back, segment);
            if (fakeFloor.FakeBack)
            {
                fakeFloor = fakeFloor with
                {
                    ClipBottomFront = fakeFloor.ClipBottomFront ||
                        (frontHeights.Floor1 >= backHeights.Floor1 && frontHeights.Floor2 >= backHeights.Floor2),
                    ClipTopFront = fakeFloor.ClipTopFront ||
                        (frontHeights.Ceiling1 <= backHeights.Ceiling1 && frontHeights.Ceiling2 <= backHeights.Ceiling2)
                };
            }
        }

        var wall = new Wall(segment, subsector, front, back, frontHeights, backHeights, coords, floorPlane,
            ceilingPlane, fakeFloor, false);
        wall = wall with { DoorClosed = IsDoorClosed(wall, line, view.SkyFlat) };
        if (IsInvisibleLine(wall, line))
        {
            if (!subsector.Drawn && host.Check(left, right))
                subsector.Drawn = true;
            return;
        }

        if (host.Clip(left, right, IsSolid(wall, line), wall))
            subsector.Drawn = true;
    }

    private static bool IsInvisibleLine(Wall wall, Line line)
    {
        if (wall.Back is not { } back || IsFrontPortal(line) || IsClosedOpening(wall) || wall.DoorClosed)
            return false;

        var front = wall.Front;
        return EquivalentSurface(front.Floor, back.Floor) && EquivalentSurface(front.Ceiling, back.Ceiling)
            && !SkyboxCompare(front, back) && front.Light == back.Light && !line.MiddleTexture
            && front.Colormap == back.Colormap && !front.HasLightList && !back.HasLightList;
    }

    private static bool IsSolid(Wall wall, Line line)
        => wall.Back is null || IsFrontPortal(line) || IsClosedOpening(wall) || wall.DoorClosed;

    private static bool IsDoorClosed(Wall wall, Line line, int skyFlat)
    {
        if (wall.Back is not { } back || IsFrontPortal(line) || IsClosedOpening(wall))
            return false;
        if (back.Ceiling.Texture == skyFlat && wall.Front.Ceiling.Texture == skyFlat)
            return false;

        var f = wall.FrontHeights;
        var b = wall.BackHeights;
        return b.Ceiling1 <= b.Floor1 && b.Ceiling2 <= b.Floor2
            && ((b.Ceiling1 >= f.Ceiling1 && b.Ceiling2 >= f.Ceiling2) || line.TopTexture)
            && ((b.Floor1 <= f.Floor1 && b.Floor2 <= f.Floor2) || line.BottomTexture);
    }

    private static bool SkyboxCompare(Sector front, Sector back)
    {
        if (!front.Ceiling.Portal.MergeAllowed)
            return !ReferenceEquals(front.Ceiling.Portal, back.Ceiling.Portal);
        if (!front.Floor.Portal.MergeAllowed)
            return !ReferenceEquals(front.Floor.Portal, back.Floor.Portal);
        return !back.Ceiling.Portal.MergeAllowed || !back.Floor.Portal.MergeAllowed;
    }

    private static bool IsClosedOpening(Wall wall)
    {
        var f = wall.FrontHeights;
        var b = wall.BackHeights;
        return (b.Ceiling1 <= f.Floor1 && b.Ceiling2 <= f.Floor2)
            || (b.Floor1 >= f.Ceiling1 && b.Floor2 >= f.Ceiling2);
    }

    private static bool EquivalentSurface(Surface first, Surface second)
        => first.Plane == second.Plane && first.Texture == second.Texture && Equals(first.Transform, second.Transform)
            && first.Light == second.Light && first.Visibility == second.Visibility;

    private static bool IsFrontPortal(Line line) => line.VisualPortal && !line.ReverseSide;

    private static Heights Sample(Sector sector, Segment segment)
        => new(sector.Floor.Plane.HeightAt(segment.First), sector.Floor.Plane.HeightAt(segment.Second),
            sector.Ceiling.Plane.HeightAt(segment.First), sector.Ceiling.Plane.HeightAt(segment.Second));

    private static Point Relative(Point point, Point origin)
        => new(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);
}
