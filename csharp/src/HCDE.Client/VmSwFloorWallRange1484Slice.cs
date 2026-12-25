using Draw = HCDE.Client.VmSwDrawSegment1483Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;

namespace HCDE.Client;

/// <summary>Selects the visible 3D-floor wall in a software draw segment range.</summary>
public sealed class VmSwFloorWallRange1484Slice(VmSwFloorWallRange1484Slice.Host host)
{
    [Flags]
    public enum FloorFlags
    {
        None = 0, Exists = 1, RenderSides = 2, BothPlanes = 4, InvertPlanes = 8,
        Swimmable = 16, Solid = 32, UpperTexture = 64, LowerTexture = 128
    }

    public sealed record Floor(Draw.FloorWall Wall, Plane Top, Plane Bottom, FloorFlags Flags, int MasterMiddleTexture);
    public sealed record SectorData(Point Center, IReadOnlyList<Floor> Floors);

    public interface Host
    {
        SectorData GetSectorData(Draw.Sector sector);
        int GetUpperTexture(Draw.Line line);
        int GetLowerTexture(Draw.Line line);
        Draw.WallTexture? GetPalettedTexture(int id, bool animate);
    }

    private enum MatchKind { None, Blocked, InsideWall, SharedWater }
    private readonly record struct Match(MatchKind Kind, Floor? Floor = null);

    public void Render(Draw.Segment segment, Draw.FloorClip clip, Action<Draw.FloorWall, double, double, Draw.WallTexture> draw)
    {
        var front = segment.Line.Front;
        var back = segment.Line.Back;
        if (back is null)
            return;

        if (segment.Front3DFloorWall && !segment.Back3DFloorWall)
            (front, back) = (back, front);

        var frontData = host.GetSectorData(front);
        var backData = host.GetSectorData(back);
        var floorHeight = HeightAt(back.Floor, backData.Center);
        var ceilingHeight = HeightAt(back.Ceiling, backData.Center);
        var clipTop = clip.Top ?? ceilingHeight;
        var clipBottom = clip.Bottom ?? floorHeight;
        if (clipBottom >= HeightAt(front.Ceiling, frontData.Center) || clipTop <= HeightAt(front.Floor, frontData.Center))
            return;

        if (clip.DownToUp)
            TraverseAscending();
        else
            TraverseDescending();

        void TraverseAscending()
        {
            var lastWasOccluded = false;
            for (var index = backData.Floors.Count - 1; index >= 0; index--)
            {
                var rover = backData.Floors[index];
                if (!Has(rover, FloorFlags.Exists))
                    continue;

                var top = HeightAtOrigin(rover.Top);
                var bottom = HeightAtOrigin(rover.Bottom);
                var passed = IsOutsideBackSector(rover, top, bottom, floorHeight, ceilingHeight) || top <= clipBottom;
                if (passed && index != 0)
                    continue;

                var inside = passed || bottom >= clipTop;
                if (inside && lastWasOccluded)
                    return;

                var match = FindFrontFloor(frontData.Floors, rover, ascending: true, inside, clipTop, clipBottom);
                if (match.Kind == MatchKind.Blocked)
                {
                    lastWasOccluded = true;
                    continue;
                }

                SubmitWall(rover, match, inside);
                return;
            }
        }

        void TraverseDescending()
        {
            for (var index = 0; index < backData.Floors.Count; index++)
            {
                var rover = backData.Floors[index];
                if (!Has(rover, FloorFlags.Exists))
                    continue;

                var top = HeightAtOrigin(rover.Top);
                var bottom = HeightAtOrigin(rover.Bottom);
                var passed = IsOutsideBackSector(rover, top, bottom, floorHeight, ceilingHeight) || bottom >= clipTop;
                if (passed && index != backData.Floors.Count - 1)
                    continue;

                var inside = passed || top <= clipBottom;
                var match = FindFrontFloor(frontData.Floors, rover, ascending: false, inside, clipTop, clipBottom);
                if (match.Kind != MatchKind.Blocked)
                    SubmitWall(rover, match, inside);
                return;
            }
        }

        void SubmitWall(Floor rover, Match match, bool inside)
        {
            if (match.Kind == MatchKind.SharedWater || (inside && match.Kind != MatchKind.InsideWall))
                return;

            var selected = match.Floor ?? rover;
            var texture = FindTexture(segment.Line, selected);
            if (texture is null && match.Kind == MatchKind.InsideWall)
            {
                selected = rover;
                texture = FindTexture(segment.Line, rover);
            }

            if (texture is not null)
                draw(selected.Wall, clipTop, clipBottom, texture);
        }
    }

    private static bool IsOutsideBackSector(Floor floor, double top, double bottom,
        double floorHeight, double ceilingHeight) =>
        !Has(floor, FloorFlags.RenderSides) || IsSlope(floor.Top) || IsSlope(floor.Bottom)
        || top <= floorHeight || bottom >= ceilingHeight;

    private static Match FindFrontFloor(IReadOnlyList<Floor> floors, Floor rover,
        bool ascending, bool inside, double clipTop, double clipBottom)
    {
        for (var position = 0; position < floors.Count; position++)
        {
            var candidate = floors[ascending ? floors.Count - 1 - position : position];
            if (ReferenceEquals(candidate.Wall.Model, rover.Wall.Model))
                return inside ? default : new(MatchKind.Blocked);
            if (!Has(candidate, FloorFlags.Exists | FloorFlags.RenderSides)
                || IsSlope(candidate.Top) || IsSlope(candidate.Bottom))
                continue;

            var top = HeightAtOrigin(candidate.Top);
            var bottom = HeightAtOrigin(candidate.Bottom);
            if (ascending ? top <= clipBottom : bottom >= clipTop)
                continue;
            if (ascending ? bottom >= clipTop : top <= clipBottom)
                return default;

            if (inside)
            {
                if ((candidate.Flags & (FloorFlags.BothPlanes | FloorFlags.InvertPlanes)) == 0)
                    return default;
            }
            else
            {
                var solid = Has(candidate, FloorFlags.Solid);
                if (solid == Has(rover, FloorFlags.Solid)
                    && (solid || (candidate.Wall.Alpha != 255 && rover.Wall.Alpha != 255)))
                    return new(MatchKind.Blocked);
            }

            if (Has(candidate, FloorFlags.Swimmable) && Has(rover, FloorFlags.Swimmable))
                return new(MatchKind.SharedWater);
            return inside ? new(MatchKind.InsideWall, candidate) : default;
        }
        return default;
    }

    private Draw.WallTexture? FindTexture(Draw.Line line, Floor floor)
    {
        var id = Has(floor, FloorFlags.UpperTexture) ? host.GetUpperTexture(line)
            : Has(floor, FloorFlags.LowerTexture) ? host.GetLowerTexture(line)
            : floor.MasterMiddleTexture;
        return host.GetPalettedTexture(id, animate: true);
    }

    private static bool Has(Floor floor, FloorFlags flags) => (floor.Flags & flags) == flags;

    private static bool IsSlope(Plane plane) => plane.Normal.X != 0 || plane.Normal.Y != 0;

    private static double HeightAtOrigin(Plane plane) => (-1.0 / plane.Normal.Z) * plane.D;

    private static double HeightAt(Plane plane, Point point) =>
        (plane.D + plane.Normal.X * point.X + plane.Normal.Y * point.Y) * (-1.0 / plane.Normal.Z);
}
