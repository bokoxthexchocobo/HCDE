using Line = HCDE.Client.VmSwRenderLine1493Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Projection = HCDE.Client.VmSwWallProjection1486Slice;

namespace HCDE.Client;

/// <summary>Projects wall edges and selects which adjoining planes to mark.</summary>
public static class VmSwWallSetup1495Slice
{
    private const double PlaneEpsilon = 1.0 / 65536;

    public enum Special { None, Mirror, Horizon }
    public sealed record Options(Projection.View Projection, Point Position, bool MirrorX, int SkyFlat,
        short HorizonCenter, bool DrawMirrors, bool DontMapLines);
    public sealed record Material(Special Special, bool CompatibilityClipsMiddle, bool LineClipsOrWraps,
        bool SideClipsOrWraps);
    public sealed record Planes(bool HasEffectiveHeightSector, bool HasHeightSector, double FloorAlpha,
        double CeilingAlpha, int CeilingFlags);
    public sealed record State(Line.Wall Wall, Material Material, Planes FrontPlanes, Planes BackPlanes);
    public sealed record Edges(short[] Top, short[] Bottom, short[] Upper, short[] Lower);
    public sealed record Result(Edges Edges, bool HasUpper, bool HasLower, Projection.Cull CeilingCull,
        Projection.Cull FloorCull, bool MarkFloor, bool MarkCeiling);

    public interface Host
    {
        void MarkMapped(Line.Line line);
        void SetTextures(State state, Result setup);
    }

    public static Result SetWallVariables(Host host, Options options, State state)
    {
        var wall = state.Wall;
        var line = wall.Segment.Line ?? throw new InvalidOperationException("Wall setup requires a linedef.");
        var edges = new Edges(new short[options.Projection.Width], new short[options.Projection.Width],
            new short[options.Projection.Width], new short[options.Projection.Width]);
        var coords = wall.Coords;
        var x1 = coords.Projection.X1;
        var width = coords.Projection.X2 - x1;
        var front = wall.FrontHeights;
        var back = wall.BackHeights;
        var hasUpper = false;
        var hasLower = false;
        if (wall.Back is { } sector)
        {
            hasUpper = front.Ceiling1 > back.Ceiling1 || front.Ceiling2 > back.Ceiling2;
            hasLower = front.Floor1 < back.Floor1 || front.Floor2 < back.Floor2;
            if (hasUpper)
                Project(sector.Ceiling.Plane, edges.Upper);
            if (hasLower)
                Project(sector.Floor.Plane, edges.Lower);
        }

        var ceilingCull = Projection.Cull.Visible;
        var floorCull = Projection.Cull.Visible;
        if (state.Material.Special == Special.Horizon)
        {
            edges.Top.AsSpan(x1, width).Fill(options.HorizonCenter);
            edges.Bottom.AsSpan(x1, width).Fill(options.HorizonCenter);
        }
        else
        {
            ceilingCull = Project(wall.Front.Ceiling.Plane, edges.Top);
            floorCull = Project(wall.Front.Floor.Plane, edges.Bottom);
        }

        if (!options.DontMapLines)
            host.MarkMapped(line);
        var result = new Result(edges, hasUpper, hasLower, ceilingCull, floorCull,
            ShouldMarkFloor(state, options, line), ShouldMarkCeiling(state, options, line));
        host.SetTextures(state, result);

        if (wall.Back is { } skyBack && !IsMirror(state, options, line) &&
            wall.Front.Ceiling.Texture == options.SkyFlat && skyBack.Ceiling.Texture == options.SkyFlat)
        {
            if (hasUpper)
            {
                edges.Upper.AsSpan(x1, width).CopyTo(edges.Top.AsSpan(x1, width));
                result = result with { HasUpper = false };
            }
            else if (hasLower && wall.Front.Ceiling.Plane != skyBack.Ceiling.Plane)
            {
                Project(skyBack.Ceiling.Plane, edges.Top);
            }
        }
        return result;

        Projection.Cull Project(Plane plane, short[] destination)
            => Projection.ProjectPlane(options.Projection, plane, coords, wall.Segment.First,
                wall.Segment.Second, options.MirrorX, destination);
    }

    public static bool ShouldMarkPortal(State state, Options options, Line.Line line)
        => IsMirror(state, options, line) || line.VisualPortal;

    private static bool ShouldMarkFloor(State state, Options options, Line.Line line)
    {
        var wall = state.Wall;
        var front = wall.Front;
        if (wall.FloorPlane is null || (!state.FrontPlanes.HasEffectiveHeightSector &&
            !FacesView(front.Floor.Plane, options.Position, floor: true)))
            return false;
        if (ShouldMarkPortal(state, options, line) || wall.Back is null || ClosedOpening(wall))
            return true;

        var back = wall.Back;
        return SurfaceDiffers(front.Floor, back.Floor) || SectorDiffers(front, back)
            || state.FrontPlanes.FloorAlpha != state.BackPlanes.FloorAlpha
            || state.FrontPlanes.HasHeightSector || front.Floor.Visibility != back.Floor.Visibility
            || ClipsMiddle(state.Material, line);
    }

    private static bool ShouldMarkCeiling(State state, Options options, Line.Line line)
    {
        var wall = state.Wall;
        var front = wall.Front;
        var frontSky = front.Ceiling.Texture == options.SkyFlat;
        if (wall.CeilingPlane is null || (!state.FrontPlanes.HasEffectiveHeightSector && !frontSky &&
            !FacesView(front.Ceiling.Plane, options.Position, floor: false)))
            return false;
        if (ShouldMarkPortal(state, options, line) || wall.Back is null || ClosedOpening(wall))
            return true;

        var back = wall.Back;
        if (frontSky && back.Ceiling.Texture == options.SkyFlat)
            return false;
        return SurfaceDiffers(front.Ceiling, back.Ceiling) || SectorDiffers(front, back)
            || state.FrontPlanes.CeilingAlpha != state.BackPlanes.CeilingAlpha
            || (state.FrontPlanes.HasHeightSector && !frontSky)
            || state.FrontPlanes.CeilingFlags != state.BackPlanes.CeilingFlags
            || ClipsMiddle(state.Material, line);
    }

    private static bool IsMirror(State state, Options options, Line.Line line)
        => !line.ReverseSide && state.Material.Special == Special.Mirror && options.DrawMirrors;

    private static bool FacesView(Plane plane, Point position, bool floor)
    {
        var distance = plane.Dot(position) + plane.D;
        var reversed = floor ? plane.Normal.Z < 0 : plane.Normal.Z > 0;
        return (reversed ? -distance : distance) > PlaneEpsilon;
    }

    private static bool ClosedOpening(Line.Wall wall)
    {
        var front = wall.FrontHeights;
        var back = wall.BackHeights;
        return (back.Ceiling1 <= front.Floor1 && back.Ceiling2 <= front.Floor2)
            || (back.Floor1 >= front.Ceiling1 && back.Floor2 >= front.Ceiling2);
    }

    private static bool SurfaceDiffers(Line.Surface front, Line.Surface back)
        => front.Plane != back.Plane || front.Texture != back.Texture || front.Light != back.Light
            || !Equals(front.Transform, back.Transform);

    private static bool SectorDiffers(Line.Sector front, Line.Sector back)
        => front.Light != back.Light || front.Colormap != back.Colormap || front.HasLightList || back.HasLightList;

    private static bool ClipsMiddle(Material material, Line.Line line)
        => line.MiddleTexture && (material.CompatibilityClipsMiddle || material.LineClipsOrWraps
            || material.SideClipsOrWraps);
}
