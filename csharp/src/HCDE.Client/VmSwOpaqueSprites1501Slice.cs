using Bsp = HCDE.Client.VmSwOpaqueBsp1498Slice;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Floor = HCDE.Client.VmSwOpaque3DFloors1500Slice;
using Flat = HCDE.Client.VmSwFakeFlat1497Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Table = HCDE.Client.VmSwDynamicColormap1476Slice.Table;

namespace HCDE.Client;

/// <summary>Collects visible actors and submits their projected software sprites.</summary>
public sealed class VmSwOpaqueSprites1501Slice(VmSwOpaqueSprites1501Slice.Host host)
{
    private const int SpriteTypeMask = 0x7000;
    private const int WallSprite = 0x1000;
    private const int Invisible = 0x8000;
    private const int MaybeInvisible = 0x02000000;
    private const int InvisibleInMirrors = 1;
    private const int OnlyVisibleInMirrors = 2;
    private const Floor.Flags Solid = (Floor.Flags)2;

    public sealed record Sector(int Id, int CeilingTexture, int CeilingLight, int FloorLight,
        Colormap Colormap, uint SpriteColor, IReadOnlyList<Floor.Floor> Floors);
    public sealed record Actor(object Identity, Sector Sector, Point Position, double Top, double FloorZ,
        int RenderFlags, int RenderFlags2, uint RenderRequired, uint RenderHidden, int? MasterRenderFlags,
        bool MasterNoSee, int? DistanceLimit, int LightLevel, bool AddLight, bool NoColoredLighting);
    public sealed record View(Point Position, double TicFraction, int SkyFlat, uint RendererCapabilities,
        bool DisableRequiredFilter, bool InSkybox, object? PortalDestination, bool InMirror,
        double CullDistanceSquared, double ShadowDistance, double ShadowFlatten);
    public sealed record Sprite(Point Position, double ScaleX, double ScaleY, int RenderFlags, object? Texture, object? Voxel);
    public sealed record Draw(Actor Actor, Sprite Sprite, Sector CurrentSector, Flat.WaterSide WaterSide,
        Floor.Floor? FakeFloor, Floor.Floor? FakeCeiling, int Light, bool Foggy, Table Colormap, bool Shadow = false);

    public interface Host
    {
        bool IsStyleVisible(Actor actor, double fraction);
        bool IsVisibleToPlayer(Actor actor);
        bool IsInsideVisibleAngles(Actor actor);
        bool BehindPortal(Actor actor, object destination);
        Sprite? GetThingSprite(Actor actor);
        Table GetSpriteColorTable(Colormap colormap, uint color, bool noColoredLighting);
        bool ShouldDrawShadow(Actor actor);
        void ProjectWall(Draw draw);
        void ProjectVoxel(Draw draw);
        void ProjectSprite(Draw draw);
    }

    public void AddSprites(Bsp.SceneState scene, View view, Sector sector, IReadOnlyList<Actor> touchingActors,
        int light, Flat.WaterSide waterSide, bool foggy, Table colormap)
    {
        if (touchingActors.Count == 0 || !scene.SeenSpriteSectors.Add(sector.Id))
            return;

        foreach (var actor in touchingActors)
        {
            if (!scene.SeenActors.Add(actor.Identity))
                continue;
            var distance = DistanceSquared(actor.Position, view.Position);
            if (actor.DistanceLimit is >= 0 and { } limit && distance >= (double)limit * limit)
                continue;
            if (!IsPotentiallyVisible(view, actor) || host.GetThingSprite(actor) is not { } sprite)
                continue;

            var (fakeFloor, fakeCeiling) = FindFakeLevels(actor);
            var actorSector = actor.Sector;
            var sectorLight = actorSector.CeilingTexture == view.SkyFlat ? actorSector.CeilingLight : actorSector.FloorLight;
            var spriteLight = light;
            var spriteMap = colormap;
            if (actorSector.Id != sector.Id)
            {
                spriteLight = sectorLight;
                spriteMap = host.GetSpriteColorTable(actorSector.Colormap, actorSector.SpriteColor, actor.NoColoredLighting);
            }
            if (actor.LightLevel >= 0)
                spriteLight = actor.AddLight ? Math.Clamp(actor.LightLevel + sectorLight, 0, 255) : actor.LightLevel;

            var draw = new Draw(actor, sprite, sector, waterSide, fakeFloor, fakeCeiling, spriteLight, foggy, spriteMap);
            if ((sprite.RenderFlags & SpriteTypeMask) == WallSprite)
            {
                host.ProjectWall(draw);
            }
            else if (sprite.Voxel is not null)
            {
                host.ProjectVoxel(draw);
            }
            else
            {
                host.ProjectSprite(draw);
                if (host.ShouldDrawShadow(actor) && distance <= view.ShadowDistance * view.ShadowDistance)
                {
                    var shadow = sprite with
                    {
                        Position = sprite.Position with { Z = actor.FloorZ },
                        ScaleY = sprite.ScaleY * view.ShadowFlatten
                    };
                    host.ProjectSprite(draw with { Sprite = shadow, Shadow = true });
                }
            }
        }
    }

    public bool IsPotentiallyVisible(View view, Actor? actor)
    {
        if (actor is null || (actor.RenderFlags & (Invisible | MaybeInvisible)) != 0 ||
            !host.IsStyleVisible(actor, view.TicFraction) || !host.IsVisibleToPlayer(actor) ||
            !host.IsInsideVisibleAngles(actor))
            return false;
        if (actor.MasterNoSee && actor.MasterRenderFlags is { } flags && (flags & MaybeInvisible) != 0)
            return false;
        if ((!view.DisableRequiredFilter && (actor.RenderRequired & ~view.RendererCapabilities) != 0) ||
            (actor.RenderHidden & view.RendererCapabilities) != 0)
            return false;
        if (!view.InSkybox && view.PortalDestination is { } destination && host.BehindPortal(actor, destination))
            return false;
        if (view.InMirror ? (actor.RenderFlags2 & InvisibleInMirrors) != 0 :
            (actor.RenderFlags2 & OnlyVisibleInMirrors) != 0)
            return false;
        return !(DistanceSquared(actor.Position, view.Position) > view.CullDistanceSquared);
    }

    private static (Floor.Floor? Floor, Floor.Floor? Ceiling) FindFakeLevels(Actor actor)
    {
        Floor.Floor? fakeFloor = null;
        Floor.Floor? fakeCeiling = null;
        const Floor.Flags required = Floor.Flags.Exists | Floor.Flags.RenderPlanes | Solid;
        foreach (var floor in actor.Sector.Floors)
        {
            if (!floor.Flags.HasFlag(required) || floor.Alpha != 255)
                continue;
            if (fakeFloor is null && floor.Top.Normal.X == 0 && floor.Top.Normal.Y == 0 &&
                floor.Top.HeightAt(default) <= actor.Position.Z)
                fakeFloor = floor;
            if (floor.Bottom.Normal.X == 0 && floor.Bottom.Normal.Y == 0 && floor.Bottom.HeightAt(default) >= actor.Top)
                fakeCeiling = floor;
        }
        return (fakeFloor, fakeCeiling);
    }

    private static double DistanceSquared(Point first, Point second)
    {
        var x = first.X - second.X;
        var y = first.Y - second.Y;
        var z = first.Z - second.Z;
        return x * x + y * y + z * z;
    }
}
