using Draw = HCDE.Client.VmHwFlat1470Slice;
using Render = HCDE.Client.VmHwFlat1471Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;

namespace HCDE.Client;

/// <summary>Selects visible hardware sector planes and prepares their draw-list entries.</summary>
public sealed class VmHwSectorFlats1472Slice(VmHwSectorFlats1472Slice.Host host)
{
    private const double EqualEpsilon = 1.0 / 65536;

    [Flags]
    public enum Pass { None = 0, Floor = 1, Ceiling = 2, ThreeDPlanes = 4 }

    public readonly record struct View(Point Position, Point Direction, bool Orthographic);
    public readonly record struct BasePlane(int LightLevel, int IndexStart, bool AbsoluteLight,
        float? PortalAlpha, float Reflectivity);
    public readonly record struct BaseLight(Render.PlaneLight Light, bool HasSource, bool UsesFrontSectorLevel);
    public sealed record FrontSector(Render.Sector Sector, BasePlane Floor, BasePlane Ceiling, Colormap Map);
    public sealed record Sector(Render.Sector Geometry, Point Center, IReadOnlyList<Floor3D> Floors);
    public sealed record Floor3D(Render.Floor3D Render, bool Exists = true, bool RenderPlanes = true,
        bool ThisInside = false, bool InvertPlanes = false, bool BothPlanes = false,
        bool TopCopied = false, bool BottomCopied = false, FixedLighting? Fix = null);
    public readonly record struct FixedLighting(int Level, Colormap Map);

    public interface Host : Render.Host
    {
        int SkyFlat { get; }
        Sector GetRealSector(int index);
        BaseLight FindBaseLight(Render.Sector realSector, Render.Sector frontSector, Plane plane, bool underside);
    }

    private readonly Render _renderer = new(host);

    public int RenderedFlats => _renderer.RenderedFlats;

    public Pass ProcessSector(FrontSector front, Draw.Section? section, View view, Pass requested,
        Pass currentFlags, Pass disabledSectionPlanes = Pass.None, Render.Hack hacks = Render.Hack.None)
    {
        var real = host.GetRealSector(front.Sector.Index);
        var flat = new Render.Flat(real.Geometry, section, false, false, hacks, front.Sector.Floor, 0);
        var sectionPass = (hacks & (Render.Hack.Plane | Render.Hack.Flood)) == 0;
        if (sectionPass)
            ArgumentNullException.ThrowIfNull(section);
        var rendered = Pass.None;

        ProcessBasePlane(ceiling: false);
        ProcessBasePlane(ceiling: true);
        flat = flat with { Stack = false };

        if ((requested & Pass.ThreeDPlanes) != 0 && real.Floors.Count != 0)
        {
            rendered |= Pass.ThreeDPlanes;
            flat = flat with { Render3DPlanes = true, Ceiling = true, RenderFloor = false, Map = front.Map };
            var limit = HeightAt(real.Geometry.Ceiling.Equation, real.Center);
            foreach (var floor in real.Floors)
            {
                if (!Eligible(floor))
                    continue;
                if (!floor.TopCopied && (floor.InvertPlanes || floor.BothPlanes))
                    Process3DPlane(floor, top: true, ceiling: true, ref limit);
                if (!floor.BottomCopied && !floor.InvertPlanes)
                    Process3DPlane(floor, top: false, ceiling: true, ref limit);
            }

            flat = flat with { Ceiling = false };
            limit = HeightAt(real.Geometry.Floor.Equation, real.Center);
            for (var index = real.Floors.Count - 1; index >= 0; index--)
            {
                var floor = real.Floors[index];
                if (!Eligible(floor))
                    continue;
                if (!floor.BottomCopied && (floor.InvertPlanes || floor.BothPlanes))
                    Process3DPlane(floor, top: false, ceiling: false, ref limit);
                if (!floor.TopCopied && !floor.InvertPlanes)
                    Process3DPlane(floor, top: true, ceiling: false, ref limit);
            }
        }

        return sectionPass ? currentFlags | rendered : currentFlags;

        void ProcessBasePlane(bool ceiling)
        {
            var pass = ceiling ? Pass.Ceiling : Pass.Floor;
            if ((requested & pass) == 0 || (section is not null && (disabledSectionPlanes & pass) != 0))
                return;

            var surface = ceiling ? front.Sector.Ceiling : front.Sector.Floor;
            var plane = surface.Equation;
            if (!VisibleBasePlane(plane, ceiling))
                return;

            rendered |= pass;
            var properties = ceiling ? front.Ceiling : front.Floor;
            var alpha = properties.PortalAlpha ?? (1 - properties.Reflectivity);
            flat = flat with
            {
                LightLevel = Render.RescaleLightLevel(properties.LightLevel, host.ExtraLight),
                Map = front.Map,
                Color = surface.Color,
                AddColor = surface.AddColor,
                TextureFx = surface.TextureFx,
                Stack = properties.PortalAlpha.HasValue,
                Alpha = alpha
            };
            if (alpha == 0 || surface.TextureId == host.SkyFlat)
                return;

            flat = flat with
            {
                Ceiling = ceiling,
                RenderFloor = !ceiling,
                IndexStart = properties.IndexStart,
                Style = Render.Style.Translucent
            };
            if (real.Floors.Count != 0)
            {
                var lookupPlane = ceiling ? real.Geometry.Ceiling.Equation : plane;
                var lookup = host.FindBaseLight(real.Geometry, front.Sector, lookupPlane, ceiling);
                var canOverride = !properties.AbsoluteLight || (!ceiling && !lookup.HasSource);
                if (canOverride && !lookup.UsesFrontSectorLevel)
                    flat = flat with { LightLevel = Render.RescaleLightLevel(lookup.Light.Level, host.ExtraLight) };
                flat = flat with { Map = Render.CopyFrom3DLight(flat.Map, lookup.Light) };
            }
            flat = _renderer.Process(flat, front.Sector, ceiling, fog: false);
        }

        bool VisibleBasePlane(Plane plane, bool ceiling)
        {
            if (view.Orthographic)
                return plane.Dot(view.Direction) < 0;
            var height = HeightAt(plane, view.Position);
            return ceiling ? height >= view.Position.Z : height <= view.Position.Z;
        }

        bool Eligible(Floor3D floor) => floor.Exists && floor.RenderPlanes && !floor.ThisInside
            && (!floor.Render.Fog || !host.Fullbright);

        void Process3DPlane(Floor3D floor, bool top, bool ceiling, ref double limit)
        {
            var reference = top ? floor.Render.Top : floor.Render.Bottom;
            var centerHeight = HeightAt(reference.Equation, real.Center);
            var fix = !top && !ceiling ? floor.Fix : null;
            var withinBounds = ceiling ? centerHeight < limit : centerHeight > limit || fix.HasValue;
            if (!withinBounds)
                return;

            var visible = view.Orthographic
                ? reference.Equation.Dot(view.Direction) > 0
                : ceiling ? view.Position.Z <= HeightAt(reference.Equation, view.Position)
                          : view.Position.Z >= HeightAt(reference.Equation, view.Position);
            if (visible)
            {
                var fog = floor.Render.Fog;
                flat = _renderer.SetFrom3DFloor(flat, floor.Render, top, top ? fog : !fog);
                flat = flat with { Map = flat.Map with { Fade = front.Map.Fade } };
                if (fix is { } lighting)
                    flat = flat with { LightLevel = Render.RescaleLightLevel(lighting.Level, host.ExtraLight), Map = lighting.Map };
                flat = _renderer.Process(flat, reference.Model, reference.Ceiling, fog);
            }

            limit = centerHeight;
            if (top != ceiling && floor.Render.Alpha < 255)
                limit += ceiling ? EqualEpsilon : -EqualEpsilon;
        }
    }

    private static double HeightAt(Plane plane, Point point) =>
        (plane.D + plane.Normal.X * point.X + plane.Normal.Y * point.Y) * (-1.0 / plane.Normal.Z);
}
