using Sky = HCDE.Client.VmSkyPortal1461Slice;

namespace HCDE.Client;

/// <summary>Upper and lower sky portals on two-sided walls.</summary>
public sealed class VmSkyWall1462Slice(Sky.Level level, Sky.Host host)
{
    public sealed record Sector(Sky.Sector Planes, double FloorTextureZ,
        bool NoSkyDraw = false, bool NoSkyWalls = false, bool TransparentDoor = false);
    public sealed record Wall(Sky.Point First, Sky.Point Second, Sky.Heights CeilingHeights, Sky.Heights FloorHeights,
        int UpperTexture, int MiddleTexture, int LowerTexture, double MiddleYOffset = 0,
        bool NoSkyWalls = false, bool DontPegTop = false, bool SkyHack = false);

    private static readonly Sky.Heights UpperLimit = new(32768, 32768);
    private static readonly Sky.Heights LowerLimit = new(-32768, -32768);
    private readonly Sky portals = new(level, host);

    public bool SkyTop(Sector front, Sector back, Wall wall, uint fadeColor)
    {
        var frontCeiling = front.Planes.Ceiling;
        var backCeiling = back.Planes.Ceiling;
        var backFloor = back.Planes.Floor;
        Sky.Heights bottom;
        var skyHack = false;
        if (frontCeiling.Flat == level.SkyFlat)
        {
            if (SuppressSkyWalls(back, wall)) return wall.SkyHack;
            var backIsSky = backCeiling.Flat == level.SkyFlat;
            if (backIsSky)
            {
                if (IsOpen(back, wall) || back.TransparentDoor) return wall.SkyHack;
                if (!IsSlope(backFloor.Equation) && !IsSlope(front.Planes.Floor.Equation) &&
                    back.FloorTextureZ == front.FloorTextureZ + 1)
                {
                    if (host.GetTexture(wall.LowerTexture, resolveReplacement: true) is not { IsValid: true }) return wall.SkyHack;
                    if (host.GetTexture(wall.MiddleTexture, resolveReplacement: true) is not null &&
                        !wall.DontPegTop && wall.MiddleYOffset > 0)
                    {
                        var height = (float)(backCeiling.Equation.HeightAt(wall.Second) + wall.MiddleYOffset);
                        portals.SkyPlane(front.Planes, Sky.PlaneSide.Ceiling, false,
                            new(UpperLimit, new(height, height), wall.SkyHack), fadeColor);
                        return wall.SkyHack;
                    }
                }
            }

            host.GetTexture(wall.UpperTexture, resolveReplacement: true);
            bottom = backIsSky ? Sample(backCeiling.Equation, wall) : wall.CeilingHeights;
            skyHack = backIsSky;
        }
        else
        {
            if (SuppressStackBoundary(frontCeiling, backCeiling)) return wall.SkyHack;
            bottom = Sample(frontCeiling.Equation, wall);
        }
        skyHack |= wall.SkyHack;
        portals.SkyPlane(front.Planes, Sky.PlaneSide.Ceiling, true, new(UpperLimit, bottom, skyHack), fadeColor);
        return skyHack;
    }

    public bool SkyBottom(Sector front, Sector back, Wall wall, uint fadeColor)
    {
        var frontFloor = front.Planes.Floor;
        var backFloor = back.Planes.Floor;
        Sky.Heights top;
        var skyHack = false;
        if (frontFloor.Flat == level.SkyFlat)
        {
            if (SuppressSkyWalls(back, wall)) return wall.SkyHack;
            var lower = host.GetTexture(wall.LowerTexture, resolveReplacement: true);
            var backIsSky = backFloor.Flat == level.SkyFlat;
            if (lower is not { IsValid: true })
            {
                if (backIsSky)
                {
                    if (IsOpen(back, wall)) return wall.SkyHack;
                }
                else if (host.CurrentView is { } view && backFloor.Equation.HeightAt(view.Position) > view.Position.Z)
                {
                    return wall.SkyHack;
                }
            }
            skyHack = lower is not { IsValid: true } && backIsSky;
            top = skyHack ? Sample(backFloor.Equation, wall) : wall.FloorHeights;
        }
        else
        {
            if (SuppressStackBoundary(frontFloor, backFloor)) return wall.SkyHack;
            top = Sample(frontFloor.Equation, wall);
        }
        skyHack |= wall.SkyHack;
        portals.SkyPlane(front.Planes, Sky.PlaneSide.Floor, true, new(top, LowerLimit, skyHack), fadeColor);
        return skyHack;
    }

    private static bool SuppressSkyWalls(Sector back, Wall wall) => back.NoSkyDraw || back.NoSkyWalls || wall.NoSkyWalls;

    private static bool IsSlope(Sky.PlaneEquation plane) => plane.Normal.X != 0 || plane.Normal.Y != 0;

    private static Sky.Heights Sample(Sky.PlaneEquation equation, Wall wall) =>
        new((float)equation.HeightAt(wall.First), (float)equation.HeightAt(wall.Second));

    private static bool IsOpen(Sector sector, Wall wall)
    {
        var ceiling = sector.Planes.Ceiling.Equation;
        var floor = sector.Planes.Floor.Equation;
        return ceiling.HeightAt(wall.First) > floor.HeightAt(wall.First) ||
            ceiling.HeightAt(wall.Second) > floor.HeightAt(wall.Second);
    }

    private static bool SuppressStackBoundary(Sky.Surface front, Sky.Surface back)
    {
        var type = front.RawPortalKind ?? front.ValidatedPortal?.Kind;
        if (front.Reflectivity > 0 ||
            type is not (Sky.PortalKind.StackedSectorThing or Sky.PortalKind.Portal or Sky.PortalKind.LinkedPortal))
            return false;
        return front.PortalGroup is null || front.BlocksView || (front.PortalGroup == back.PortalGroup && !back.BlocksView);
    }
}
