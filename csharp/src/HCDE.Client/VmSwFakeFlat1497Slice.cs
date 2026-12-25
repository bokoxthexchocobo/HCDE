using Hardware = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;

namespace HCDE.Client;

/// <summary>Resolves software-renderer sector planes, textures, and lights for height transfers.</summary>
public sealed class VmSwFakeFlat1497Slice(int skyFlat)
{
    private const double PlaneEpsilon = 1.0 / 65536;

    public enum WaterSide { Center, BelowFloor, AboveCeiling }
    public sealed record Window(Point First, Point Second, double FrontCeiling1, double FrontCeiling2,
        bool FrontHasHeightSector, int Start, int Stop, ReadOnlyMemory<short> CeilingClip,
        ReadOnlyMemory<short> FloorClip);
    public sealed record Result(Hardware.Sector Sector, int FloorLight, int CeilingLight, WaterSide Side);

    public bool FakingUnderwater { get; set; }

    public Result FakeFlat(Hardware.Sector source, Hardware.Sector viewSector, Point viewPosition, Window? window)
    {
        var floorLight = source.Floor.Light;
        var ceilingLight = source.Ceiling.Light;
        var side = WaterSide.Center;
        var control = source.IgnoreHeightSector ? null : source.HeightSector;
        if (control is null)
            return new(source, floorLight, ceilingLight, side);

        var viewerControl = viewSector.HeightSector;
        var underwater = FakingUnderwater ||
            (viewerControl is not null && OnOrBehind(viewerControl.Floor.Plane, viewPosition));
        var copy = source;
        var floor = source.Floor;
        var ceiling = source.Ceiling;
        var clipped = control.ClipFakePlanes;
        var controlFloor = control.Floor;
        var controlCeiling = control.Ceiling;
        if (!clipped)
        {
            floor = floor with { Plane = controlFloor.Plane };
        }
        else if (CanCopy(controlFloor.Plane, floor.Plane, ceiling.Plane))
        {
            floor = floor with { Plane = controlFloor.Plane, Texture = controlFloor.Texture };
        }
        else if (control.FakeFloorOnly)
        {
            if (!underwater)
                return new(source, floorLight, ceilingLight, side);
            copy = ApplyLight(source with { Colormap = control.Colormap }, control, ref floorLight, ref ceilingLight);
            return new(copy, floorLight, ceilingLight, WaterSide.BelowFloor);
        }

        if (!control.FakeFloorOnly)
        {
            if (!clipped)
                ceiling = ceiling with { Plane = controlCeiling.Plane };
            else if (CanCopy(controlCeiling.Plane, ceiling.Plane, source.Floor.Plane))
                ceiling = ceiling with { Plane = controlCeiling.Plane, Texture = controlCeiling.Texture };
        }

        var doorUnderwater = window is not null && !FakingUnderwater && IsUnderwaterWindow(window, controlFloor.Plane);
        if (doorUnderwater)
            FakingUnderwater = true;

        if (underwater || doorUnderwater)
        {
            floor = floor with { Plane = source.Floor.Plane };
            ceiling = ceiling with { Plane = FlipAndMove(controlFloor.Plane, -PlaneEpsilon) };
            copy = copy with { Colormap = control.Colormap };
        }

        if ((underwater && window is null) || doorUnderwater)
        {
            floor = floor with
            {
                Texture = clipped ? source.Floor.Texture : controlFloor.Texture,
                Transform = controlFloor.Transform
            };
            if (controlCeiling.Texture == skyFlat)
            {
                floor = floor with { Plane = FlipAndMove(ceiling.Plane, PlaneEpsilon) };
                ceiling = ceiling with { Texture = floor.Texture, Transform = floor.Transform };
            }
            else
            {
                ceiling = ceiling with
                {
                    Texture = clipped ? controlFloor.Texture : controlCeiling.Texture,
                    Transform = controlCeiling.Transform
                };
            }
            copy = ApplyLight(copy, control, ref floorLight, ref ceilingLight);
            side = WaterSide.BelowFloor;
        }
        else if (viewerControl is not null && OnOrBehind(viewerControl.Ceiling.Plane, viewPosition) &&
            source.Ceiling.Plane.HeightAt(viewPosition) > controlCeiling.Plane.HeightAt(viewPosition) &&
            !control.FakeFloorOnly)
        {
            ceiling = ceiling with
            {
                Plane = controlCeiling.Plane,
                Texture = clipped ? source.Ceiling.Texture : controlCeiling.Texture,
                Transform = controlCeiling.Transform
            };
            floor = floor with
            {
                Plane = FlipAndMove(controlCeiling.Plane, PlaneEpsilon),
                Texture = controlCeiling.Texture,
                Transform = controlCeiling.Transform
            };
            if (controlFloor.Texture != skyFlat)
            {
                ceiling = ceiling with { Plane = source.Ceiling.Plane };
                floor = floor with { Texture = controlFloor.Texture, Transform = controlFloor.Transform };
            }
            copy = ApplyLight(copy with { Colormap = control.Colormap }, control, ref floorLight, ref ceilingLight);
            side = WaterSide.AboveCeiling;
        }

        return new(copy with { Floor = floor, Ceiling = ceiling }, floorLight, ceilingLight, side);
    }

    private static bool IsUnderwaterWindow(Window window, Plane floor)
    {
        if (window.FrontHasHeightSector || window.FrontCeiling1 > floor.HeightAt(window.First) ||
            window.FrontCeiling2 > floor.HeightAt(window.Second))
            return false;

        var floorClip = window.FloorClip.Span;
        var ceilingClip = window.CeilingClip.Span;
        for (var x = window.Start; x < window.Stop; x++)
        {
            if (floorClip[x] > ceilingClip[x])
                return true;
        }
        return false;
    }

    private static Hardware.Sector ApplyLight(Hardware.Sector source, Hardware.Sector control,
        ref int floorLight, ref int ceilingLight)
    {
        if (control.NoFakeLight)
            return source;
        floorLight = control.Floor.Light;
        ceilingLight = control.Ceiling.Light;
        return source with { Light = control.Light };
    }

    private static bool OnOrBehind(Plane plane, Point position) => plane.Dot(position) + plane.D <= PlaneEpsilon;

    private static Plane FlipAndMove(Plane plane, double delta) =>
        new(new(-plane.Normal.X, -plane.Normal.Y, -plane.Normal.Z), -plane.D + delta * plane.Normal.Z);

    private static bool CanCopy(Plane incoming, Plane current, Plane opposite) =>
        incoming.Normal != current.Normal ||
        (incoming.D < current.D && (opposite.Normal != FlipAndMove(current, 0).Normal || incoming.D > -opposite.D));
}
