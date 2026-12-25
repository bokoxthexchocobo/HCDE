using Hardware = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Subsector = HCDE.Client.VmSwOpaqueSubsector1499Slice;
using Table = HCDE.Client.VmSwDynamicColormap1476Slice.Table;

namespace HCDE.Client;

/// <summary>Builds software 3D-floor plane passes and back-wall clip work.</summary>
public sealed class VmSwOpaque3DFloors1500Slice(VmSwOpaque3DFloors1500Slice.Host host,
    Subsector drawLoop)
{
    private const int Opaque = 65536;
    private const double PlaneEpsilon = 1.0 / 65536;

    [Flags]
    public enum Flags
    {
        Exists = 1, RenderSides = 4, RenderPlanes = 8, Swimmable = 16, NoShade = 32,
        InvertSector = 0x400000, Additive = 0x10000000, ThisInside = 0x40000000
    }

    public sealed record Floor(Flags Flags, int Alpha, Hardware.Sector? Model, Plane Top, Plane Bottom,
        double FloorAlpha, double CeilingAlpha, int SkyTransfer)
    {
        public uint? ValidCount { get; set; }
    }

    public sealed record View(bool Enabled, uint ValidCount, double Z, int FixedLightLevel);
    public sealed record PlaneDraw(Hardware.Surface Surface, int Light, Table Colormap, bool Foggy,
        double SurfaceAlpha, int FakeAlpha, bool Additive, int SkyTransfer, Subsector.Pass Pass);

    public interface Host
    {
        void SetFakeFloor(Floor? floor);
        void NewClip(Floor floor);
        void AddHeight(Plane plane, Hardware.Sector front);
        (Table Map, int Light) GetPlaneLight(Hardware.Sector sector, Plane plane);
        object FindPlane(PlaneDraw request);
        void AddLights(object plane, object section);
        void RenderFakeBack(Subsector.Segment segment, int outerIndex, Hardware.Sector front, Hardware.Sector back);
    }

    public void Add3DFloorLine(View view, Subsector.Segment segment, int outerIndex, Hardware.Sector front,
        bool frontHasExtension, IReadOnlyList<Floor>? backFloors)
    {
        if (!view.Enabled || !frontHasExtension || backFloors is not { Count: > 0 })
            return;

        try
        {
            foreach (var floor in backFloors)
            {
                host.SetFakeFloor(floor);
                if (!floor.Flags.HasFlag(Flags.Exists | Flags.RenderPlanes) || floor.Model is not { } model)
                    continue;
                EnsureClip(floor, view.ValidCount);
                host.RenderFakeBack(segment, outerIndex, front, ReplacePlanes(model, floor));
            }
        }
        finally
        {
            host.SetFakeFloor(null);
        }
    }

    public void Add3DFloorPlanes(View view, Subsector.Subsector subsector, int outerIndex, Hardware.Sector front,
        Point center, IReadOnlyList<Floor> floors, Table colormap, bool foggy, int ceilingLight, int floorLight)
    {
        if (!view.Enabled || floors.Count == 0)
            return;

        try
        {
            RenderPlanes(ceiling: false, ref floorLight);
            RenderPlanes(ceiling: true, ref ceilingLight);
        }
        finally
        {
            host.SetFakeFloor(null);
        }

        void RenderPlanes(bool ceiling, ref int light)
        {
            var pass = ceiling ? Subsector.Pass.FakeCeiling : Subsector.Pass.FakeFloor;
            var bound = (ceiling ? front.Ceiling : front.Floor).Plane.HeightAt(center);
            foreach (var floor in floors)
            {
                host.SetFakeFloor(floor);
                var flags = floor.Flags;
                var opposite = ceiling ? floor.Top : floor.Bottom;
                if (!flags.HasFlag(Flags.Exists) || floor.Model is not { } model ||
                    opposite.Normal.X != 0 || opposite.Normal.Y != 0)
                    continue;

                var plane = ceiling ? floor.Bottom : floor.Top;
                if (!flags.HasFlag(Flags.NoShade) || (flags & (Flags.RenderPlanes | Flags.RenderSides)) != 0)
                    host.AddHeight(plane, front);

                var inside = flags.HasFlag(Flags.ThisInside);
                var inverted = flags.HasFlag(Flags.InvertSector);
                var hidden = ceiling ? !inside && inverted && flags.HasFlag(Flags.Swimmable) : inside && inverted;
                if (!flags.HasFlag(Flags.RenderPlanes) || floor.Alpha == 0 || hidden)
                    continue;

                var fakeAlpha = (int)Math.Min((long)floor.Alpha * Opaque / 255, Opaque);
                EnsureClip(floor, view.ValidCount);
                var height = plane.HeightAt(center);
                if (ceiling ? height <= view.Z || height >= bound : height >= view.Z || height <= bound)
                    continue;

                var sector = ReplacePlanes(model, floor);
                var surface = ceiling ? sector.Ceiling : sector.Floor;
                var useOpposite = ceiling ? inside == inverted : !inside && !inverted;
                var texture = useOpposite ? (ceiling ? sector.Floor : sector.Ceiling) : surface;
                sector = ceiling ? sector with { Ceiling = surface with { Texture = texture.Texture } }
                    : sector with { Floor = surface with { Texture = texture.Texture } };
                surface = surface with { Texture = texture.Texture, Transform = texture.Transform };

                if (view.FixedLightLevel < 0 && subsector.HasLightList)
                {
                    var sample = ceiling ? plane with { D = plane.D + plane.Normal.Z * PlaneEpsilon } : plane;
                    (colormap, light) = host.GetPlaneLight(subsector.Sector, sample);
                }

                var visible = host.FindPlane(new(surface, light, colormap, foggy,
                    ceiling ? floor.CeilingAlpha : floor.FloorAlpha, fakeAlpha,
                    flags.HasFlag(Flags.Additive), floor.SkyTransfer, pass));
                host.AddLights(visible, subsector.Section);
                drawLoop.FakeDrawLoop(subsector, outerIndex, sector, ceiling ? null : visible,
                    ceiling ? visible : null, pass);
            }
        }
    }

    private void EnsureClip(Floor floor, uint validCount)
    {
        if (floor.ValidCount == validCount)
            return;
        host.NewClip(floor);
        floor.ValidCount = validCount;
    }

    private static Hardware.Sector ReplacePlanes(Hardware.Sector model, Floor floor)
        => model with { Floor = model.Floor with { Plane = floor.Top }, Ceiling = model.Ceiling with { Plane = floor.Bottom } };
}
