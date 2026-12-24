using Texture = HCDE.Client.VmSkyRender1460Slice.Texture;

namespace HCDE.Client;

/// <summary>Sky selection and wall portal submission from hw_sky.cpp.</summary>
public sealed class VmSkyPortal1461Slice(VmSkyPortal1461Slice.Level level, VmSkyPortal1461Slice.Host host)
{
    public const int SkyFlatTransfer = 0x40000000;
    public enum PlaneSide { Floor, Ceiling }
    public enum PortalKind { StackedSectorThing, Portal, LinkedPortal, SkyViewpoint, Horizon, Plane }
    public enum SubmissionKind { DeferredSky = -1, Sky = 0, Skybox = 2, SectorStack = 3, PlaneMirror = 4 }

    public readonly record struct Point(double X, double Y, double Z);
    public readonly record struct PlaneEquation(Point Normal, double D)
    {
        public double HeightAt(Point position) => -(D + Normal.X * position.X + Normal.Y * position.Y) / Normal.Z;
        public double Dot(Point direction) => Normal.X * direction.X + Normal.Y * direction.Y + Normal.Z * direction.Z;
    }

    public sealed record Portal(int Id, PortalKind Kind, bool InSkybox = false, bool HasSkybox = false);
    public sealed record Surface(int Flat, PlaneEquation Equation, int PrimarySky = 0, int SecondarySky = 0,
        double Reflectivity = 0, Portal? ValidatedPortal = null, int? PortalGroup = null, bool BlocksView = false)
    {
        public PortalKind? RawPortalKind { get; init; }
    }
    public sealed record Sector(Surface Floor, Surface Ceiling, int SkyTransfer = 0)
    {
        public Surface GetSurface(PlaneSide side) => side == PlaneSide.Floor ? Floor : Ceiling;
    }

    public readonly record struct SideTexture(int Id, double XOffset = 0, double YOffset = 0);
    public sealed record Transfer(SideTexture Top, SideTexture Bottom, int MirrorArgument);
    public sealed record Level(int PrimarySky, int SecondarySky, int MistSky, int SkyFlat,
        IReadOnlyList<Transfer> Transfers)
    {
        public bool SwapSkies { get; init; }
        public bool DoubleSky { get; init; }
        public bool NoMirrors { get; init; }
        public bool NoSkyboxes { get; init; }
        public int SkyFog { get; init; }
        public float PrimaryScroll { get; init; }
        public float SecondaryScroll { get; init; }
        public float MistScroll { get; init; }
    }

    public sealed record View(Point Position, Point Direction, bool DoOutOfBounds = false, bool Orthographic = false,
        bool InFloorStack = false, bool InCeilingStack = false);
    public readonly record struct Heights(float Left, float Right);
    public readonly record struct WallSpan(Heights Top, Heights Bottom, bool SkyHack = false);
    public readonly record struct SkyLayer(Texture? Texture, float XOffset);
    public sealed record SkyInfo(SkyLayer Main, SkyLayer Overlay, SkyLayer Mist, int TextureId, float YOffset,
        bool Mirrored, bool DoubleSky, bool Secondary, uint FadeColor);
    public sealed record Submission(SubmissionKind Kind, PlaneSide? Side, WallSpan Span,
        SkyInfo? Sky = null, Portal? SectorPortal = null, int? PortalGroup = null, PlaneEquation? Mirror = null);

    public interface Host
    {
        View? CurrentView { get; }
        Texture? GetTexture(int id, bool resolveReplacement);
        void Submit(Submission submission);
    }

    public int GetSkyTexture(Sector sector, PlaneSide side, bool second)
    {
        var surface = sector.GetSurface(side);
        var texture = second ? surface.SecondarySky : surface.PrimarySky;
        if (texture > 0) return texture;
        return second ? level.SecondarySky : level.PrimarySky;
    }

    public SkyInfo CreateSkyInfo(Sector sector, PlaneSide side, int transfer, uint fadeColor)
    {
        SkyLayer main = default, overlay = default;
        var mainId = 0;
        float yOffset = 0;
        var mirrored = false;
        var second = false;
        var doubleSky = false;
        var transferIndex = transfer & (SkyFlatTransfer - 1);
        if ((transfer & SkyFlatTransfer) != 0 && transferIndex > 0 && transferIndex <= level.Transfers.Count)
        {
            var line = level.Transfers[transferIndex - 1];
            var wall = level.SwapSkies && line.Bottom.Id > 0 ? line.Bottom : line.Top;
            if (host.GetTexture(wall.Id, resolveReplacement: true) is { IsValid: true } texture)
            {
                main = new(texture, (float)(wall.XOffset * (360f / 65536f)));
                mainId = wall.Id;
                yOffset = (float)wall.YOffset;
                mirrored = line.MirrorArgument == 0;
            }
        }
        if (main.Texture is null)
        {
            var primary = GetSkyTexture(sector, side, second: false);
            var secondary = GetSkyTexture(sector, side, second: true);
            if (level.DoubleSky)
            {
                overlay = new(host.GetTexture(primary, resolveReplacement: false), level.PrimaryScroll);
                doubleSky = true;
            }
            if ((level.SwapSkies || transfer == SkyFlatTransfer || doubleSky) && secondary != primary)
            {
                main = new(host.GetTexture(secondary, resolveReplacement: true), level.SecondaryScroll);
                mainId = secondary;
                second = true;
            }
            else if (!doubleSky)
            {
                main = new(host.GetTexture(primary, resolveReplacement: true), level.PrimaryScroll);
                mainId = level.PrimarySky;
            }
        }
        var mist = new SkyLayer(host.GetTexture(level.MistSky, resolveReplacement: true), level.MistScroll);
        return new(main, overlay, mist, mainId, yOffset, mirrored, doubleSky, second,
            level.SkyFog > 0 ? fadeColor & 0x00ffffffu : 0);
    }

    public void SkyPlane(Sector sector, PlaneSide side, bool allowReflection, WallSpan span, uint fadeColor)
    {
        var surface = sector.GetSurface(side);
        var portal = surface.ValidatedPortal is { InSkybox: false } active ? active : null;
        var view = host.CurrentView;
        if ((portal is null && surface.Flat == level.SkyFlat) ||
            (level.NoSkyboxes && portal?.Kind == PortalKind.SkyViewpoint))
        {
            var info = view is null ? null : CreateSkyInfo(sector, side, sector.SkyTransfer, fadeColor);
            host.Submit(new(view is null ? SubmissionKind.DeferredSky : SubmissionKind.Sky, side, span, Sky: info));
        }
        else if (portal is not null)
        {
            switch (portal.Kind)
            {
                case PortalKind.StackedSectorThing:
                case PortalKind.Portal:
                case PortalKind.LinkedPortal:
                    if (view is { DoOutOfBounds: true })
                    {
                        if (view.Orthographic && surface.Equation.Dot(view.Direction) > 0) return;
                        var height = surface.Equation.HeightAt(view.Position);
                        if (side == PlaneSide.Ceiling ? view.Position.Z >= height : view.Position.Z <= height) return;
                    }
                    if (surface.PortalGroup is { } group && !surface.BlocksView &&
                        !(side == PlaneSide.Ceiling ? view?.InFloorStack : view?.InCeilingStack).GetValueOrDefault())
                        host.Submit(new(SubmissionKind.SectorStack, side, span, PortalGroup: group));
                    break;
                case PortalKind.SkyViewpoint:
                case PortalKind.Horizon:
                case PortalKind.Plane:
                    host.Submit(new(SubmissionKind.Skybox, side, span, SectorPortal: portal));
                    break;
            }
        }
        else if (allowReflection && surface.Reflectivity > 0 && !level.NoMirrors)
        {
            var d = surface.Equation.D;
            if (view is not null && (side == PlaneSide.Ceiling ? view.Position.Z > d : view.Position.Z < -d))
                return;
            host.Submit(new(SubmissionKind.PlaneMirror, side, span, Mirror: view is null ? null : surface.Equation));
        }
    }

    public void SkyLine(Sector front, Portal? transferredPortal, Heights ceiling, Heights floor, uint fadeColor)
    {
        var span = new WallSpan(ceiling, floor);
        if (!level.NoSkyboxes && transferredPortal is not null &&
            (!transferredPortal.HasSkybox || !transferredPortal.InSkybox))
        {
            host.Submit(new(SubmissionKind.Skybox, null, span, SectorPortal: transferredPortal));
        }
        else
        {
            var info = host.CurrentView is null ? null : CreateSkyInfo(front, PlaneSide.Ceiling, front.SkyTransfer, fadeColor);
            host.Submit(new(SubmissionKind.Sky, null, span, Sky: info));
        }
    }

    public void SkyNormal(Sector front, Heights ceiling, Heights floor, uint fadeColor)
    {
        SkyPlane(front, PlaneSide.Ceiling, true, new(new(32768, 32768), ceiling), fadeColor);
        SkyPlane(front, PlaneSide.Floor, true, new(floor, new(-32768, -32768)), fadeColor);
    }
}
