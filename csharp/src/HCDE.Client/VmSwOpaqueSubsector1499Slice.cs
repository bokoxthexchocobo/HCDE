using Bsp = HCDE.Client.VmSwOpaqueBsp1498Slice;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using FakeFlat = HCDE.Client.VmSwFakeFlat1497Slice;
using Hardware = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Table = HCDE.Client.VmSwDynamicColormap1476Slice.Table;

namespace HCDE.Client;

/// <summary>Builds visible planes and dispatches opaque subsector work in render order.</summary>
public sealed class VmSwOpaqueSubsector1499Slice(VmSwOpaqueSubsector1499Slice.Host host, FakeFlat fakeFlat)
{
    private const double PlaneEpsilon = 1.0 / 65536;
    private const uint Additive = 4;

    public enum PlaneSide { Floor, Ceiling }
    public enum Pass { Normal, FakeFloor, FakeCeiling, FakeBack }

    public sealed record View(Point Position, Hardware.Sector Sector, int SkyFlat, int LevelSubsectors,
        bool LevelFade, bool FadeTable, int FixedLightLevel, bool FullbrightIgnoresSectorColor,
        bool NoColoredSpriteLighting, double LineCullDistanceSquared, Table FullNormalLight);
    public sealed record Segment(Point First, Point Second, bool HasSide, bool Polyobject);
    public sealed record Subsector(int Index, Hardware.Sector Sector, object Section,
        IReadOnlyList<Segment> Segments, bool HasPolyobjects, bool HasLightList,
        int SkyTransfer, double FloorAlpha, double CeilingAlpha, uint SpriteColor);
    public sealed record MiniBsp(Subsector First, int NodeCount);
    public sealed record PlaneLight(Colormap Colormap, int Level, bool UsesSectorLight);
    public sealed record PlaneRequest(Hardware.Surface Surface, int LightLevel, bool Foggy, double Alpha,
        bool Additive, int SkyTransfer, object? Portal, Table Colormap);
    public sealed record DrawLine(Segment Segment, int OuterSubsector, Hardware.Sector Front,
        object? FloorPlane, object? CeilingPlane, Pass Pass);

    public interface Host
    {
        MiniBsp PreparePolyobjects(Subsector subsector);
        void TraverseMiniBsp(MiniBsp bsp, Action<Subsector> render);
        void MarkSectorDrawn(Hardware.Sector sector);
        PlaneLight GetPlaneLight(Hardware.Sector front, PlaneSide side);
        object? ValidatePortal(Hardware.Sector front, PlaneSide side);
        Table GetColorTable(Colormap colormap, uint specialColor);
        Table GetSpriteColorTable(Colormap colormap, uint specialColor, bool noColoredLighting);
        object FindPlane(PlaneRequest plane);
        void AddPlaneLights(object plane, object section);
        void Add3DFloorPlanes(Subsector subsector, Hardware.Sector front, Table colormap,
            bool foggy, int ceilingLight, int floorLight);
        void AddSprites(Hardware.Sector sector, int light, FakeFlat.WaterSide side, bool foggy, Table colormap);
        IEnumerable<object> ParticlesInSubsector(int index);
        void ProjectParticle(object particle, Hardware.Sector sector, int light, FakeFlat.WaterSide side, bool foggy);
        void Add3DFloorLine(Segment segment, Hardware.Sector front);
        void RenderLine(DrawLine line);
        void RenderFarLine(DrawLine line);
    }

    public void RenderSubsector(View view, Subsector subsector, Bsp.SceneState state)
    {
        var outer = state.InSubsector is null;
        if (outer)
        {
            state.SubsectorDepths[subsector.Index] = (uint)state.PvsSubsectors.Count;
            state.PvsSubsectors.Add(subsector.Index);
            state.InSubsector = subsector.Index;
        }

        try
        {
            if (subsector.HasPolyobjects)
            {
                var mini = host.PreparePolyobjects(subsector);
                if (mini.NodeCount == 0)
                    RenderSubsector(view, mini.First, state);
                else
                    host.TraverseMiniBsp(mini, leaf => RenderSubsector(view, leaf, state));
                return;
            }

            var source = subsector.Sector;
            host.MarkSectorDrawn(source);
            var flat = fakeFlat.FakeFlat(source, view.Sector, view.Position, null);
            var front = flat.Sector;
            var foggy = view.LevelFade || front.Colormap.Fade != 0 || view.FadeTable;
            var ceiling = ProjectPlane(view, subsector, front, PlaneSide.Ceiling, flat.CeilingLight, foggy);
            var floor = ProjectPlane(view, subsector, front, PlaneSide.Floor, flat.FloorLight, foggy);
            host.Add3DFloorPlanes(subsector, front, floor.Colormap, foggy, ceiling.Light, floor.Light);

            var spriteLight = front.Ceiling.Texture == view.SkyFlat ? flat.CeilingLight : flat.FloorLight;
            var spriteMap = host.GetSpriteColorTable(front.Colormap, subsector.SpriteColor, view.NoColoredSpriteLighting);
            host.AddSprites(source, spriteLight, flat.Side, foggy, spriteMap);
            if ((uint)subsector.Index < (uint)view.LevelSubsectors)
            {
                var particleLight = (flat.FloorLight + flat.CeilingLight) / 2;
                foreach (var particle in host.ParticlesInSubsector(subsector.Index))
                    host.ProjectParticle(particle, source, particleLight, flat.Side, foggy);
            }

            var outerIndex = state.InSubsector!.Value;
            foreach (var segment in subsector.Segments)
            {
                var draw = new DrawLine(segment, outerIndex, front, floor.Plane, ceiling.Plane, Pass.Normal);
                if (DistanceSquared(segment.First, view.Position) > view.LineCullDistanceSquared &&
                    DistanceSquared(segment.Second, view.Position) > view.LineCullDistanceSquared)
                {
                    host.RenderFarLine(draw);
                }
                else if (!outer || !segment.HasSide || !segment.Polyobject)
                {
                    host.Add3DFloorLine(segment, front);
                    host.RenderLine(draw);
                }
            }
        }
        finally
        {
            if (outer)
                state.InSubsector = null;
        }
    }

    public void FakeDrawLoop(Subsector subsector, int outerIndex, Hardware.Sector front,
        object? floor, object? ceiling, Pass pass)
    {
        foreach (var segment in subsector.Segments)
        {
            if (segment.HasSide && !segment.Polyobject)
                host.RenderLine(new(segment, outerIndex, front, floor, ceiling, pass));
        }
    }

    private (object? Plane, int Light, Table Colormap) ProjectPlane(View view, Subsector subsector,
        Hardware.Sector front, PlaneSide side, int light, bool foggy)
    {
        var isCeiling = side == PlaneSide.Ceiling;
        var surface = isCeiling ? front.Ceiling : front.Floor;
        var special = front.SpecialColors[(int)side];
        Table map;
        if (view.FixedLightLevel < 0 && subsector.HasLightList)
        {
            var entry = host.GetPlaneLight(front, side);
            map = host.GetColorTable(entry.Colormap, special);
            if (!entry.UsesSectorLight)
                light = entry.Level;
        }
        else
        {
            map = view.FullbrightIgnoresSectorColor && view.FixedLightLevel >= 0
                ? view.FullNormalLight : host.GetColorTable(front.Colormap, special);
        }

        var portal = host.ValidatePortal(front, side);
        var control = front.IgnoreHeightSector ? null : front.HeightSector;
        var opposite = isCeiling ? control?.Floor : control?.Ceiling;
        var plane = surface.Plane;
        if (plane.Dot(view.Position) + plane.D <= PlaneEpsilon && surface.Texture != view.SkyFlat &&
            portal is null && opposite?.Texture != view.SkyFlat)
            return (null, light, map);

        var alpha = isCeiling ? subsector.CeilingAlpha : subsector.FloorAlpha;
        var visible = host.FindPlane(new(surface, light, foggy, alpha,
            (surface.Flags & Additive) != 0, subsector.SkyTransfer, portal, map));
        host.AddPlaneLights(visible, subsector.Section);
        return (visible, light, map);
    }

    private static double DistanceSquared(Point point, Point view)
    {
        var dx = point.X - view.X;
        var dy = point.Y - view.Y;
        return dx * dx + dy * dy;
    }
}
