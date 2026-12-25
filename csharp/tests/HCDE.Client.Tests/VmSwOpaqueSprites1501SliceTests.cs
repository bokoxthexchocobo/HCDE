using Bsp = HCDE.Client.VmSwOpaqueBsp1498Slice;
using Flat = HCDE.Client.VmSwFakeFlat1497Slice;
using Floor = HCDE.Client.VmSwOpaque3DFloors1500Slice;
using Render = HCDE.Client.VmSwOpaqueSprites1501Slice;
using Table = HCDE.Client.VmSwDynamicColormap1476Slice.Table;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;

namespace HCDE.Client.Tests;

public class VmSwOpaqueSprites1501SliceTests
{
    private static readonly Render.Sector Sector = new(1, 99, 140, 110, default, 7, []);
    private static readonly Table Map = new(5, 0, 0, null);
    private static readonly Render.View View = new(default, 0.5, 99, 2, false, false, null, false, 100, 4, 0.25);

    [Fact]
    public void CollectionDeduplicatesActorsAndAppliesSectorLightAndShadowGeometry()
    {
        var host = new Recorder();
        var renderer = new Render(host);
        var scene = new Bsp.SceneState();
        var low = FloorAt(1, 0);
        var high = FloorAt(8, 6);
        var actorSector = Sector with { Id = 2, Floors = [low, high] };
        var actor = Actor() with { Sector = actorSector, LightLevel = 120, AddLight = true };
        renderer.AddSprites(scene, View, Sector, [actor, actor], 100, Flat.WaterSide.BelowFloor, true, Map);
        renderer.AddSprites(scene, View, actorSector, [actor], 100, Flat.WaterSide.Center, false, Map);

        Assert.Equal(2, host.Sprites.Count);
        var draw = host.Sprites[0];
        Assert.Equal(255, draw.Light);
        Assert.Equal(7u, draw.Colormap.Color);
        Assert.Same(low, draw.FakeFloor);
        Assert.Same(high, draw.FakeCeiling);
        Assert.False(draw.Shadow);
        Assert.True(host.Sprites[1].Shadow);
        Assert.Equal((1d, 0.5), (host.Sprites[1].Sprite.Position.Z, host.Sprites[1].Sprite.ScaleY));
        Assert.Equal(1, host.SpriteLookups);
    }

    [Fact]
    public void DistanceLimitIsExclusiveAndWallDispatchTakesPriorityOverVoxel()
    {
        var host = new Recorder { SpriteFlags = 0x1000, HasVoxel = true };
        var renderer = new Render(host);
        var actor = Actor();
        renderer.AddSprites(new(), View, Sector, [actor with { DistanceLimit = 2 }, actor with { Identity = new object() }],
            100, Flat.WaterSide.Center, false, Map);
        Assert.Single(host.Walls);
        Assert.Empty(host.Voxels);
        Assert.Empty(host.Sprites);
        Assert.Equal(1, host.SpriteLookups);
    }

    [Fact]
    public void VisibilityHonorsMasterCapabilitiesPortalsAndMirrorRules()
    {
        var renderer = new Render(new Recorder { RejectAtPortal = true });
        var actor = Actor();
        Assert.False(renderer.IsPotentiallyVisible(View, actor with { MasterNoSee = true, MasterRenderFlags = 0x02000000 }));
        Assert.False(renderer.IsPotentiallyVisible(View, actor with { RenderRequired = 16 }));
        Assert.True(renderer.IsPotentiallyVisible(View with { DisableRequiredFilter = true }, actor with { RenderRequired = 16 }));
        Assert.False(renderer.IsPotentiallyVisible(View with { DisableRequiredFilter = true }, actor with { RenderHidden = 2 }));
        var portalView = View with { PortalDestination = new object() };
        Assert.False(renderer.IsPotentiallyVisible(portalView, actor));
        Assert.True(renderer.IsPotentiallyVisible(portalView with { InSkybox = true }, actor));
        Assert.False(renderer.IsPotentiallyVisible(View, actor with { RenderFlags2 = 2 }));
        Assert.True(renderer.IsPotentiallyVisible(View with { InMirror = true }, actor with { RenderFlags2 = 2 }));
        Assert.False(renderer.IsPotentiallyVisible(View with { InMirror = true }, actor with { RenderFlags2 = 1 }));
    }

    private static Render.Actor Actor() => new(new object(), Sector, new(0, 0, 2), 5, 1,
        0, 0, 0, 0, null, false, null, -1, false, false);

    private static Floor.Floor FloorAt(double top, double bottom)
        => new(Floor.Flags.Exists | Floor.Flags.RenderPlanes | (Floor.Flags)2, 255, null,
            new(new(0, 0, 1), -top), new(new(0, 0, -1), bottom), 1, 1, 0);

    private sealed class Recorder : Render.Host
    {
        public List<Render.Draw> Sprites { get; } = [];
        public List<Render.Draw> Walls { get; } = [];
        public List<Render.Draw> Voxels { get; } = [];
        public bool RejectAtPortal { get; init; }
        public bool HasVoxel { get; init; }
        public int SpriteFlags { get; init; }
        public int SpriteLookups { get; private set; }
        public bool IsStyleVisible(Render.Actor actor, double fraction) => true;
        public bool IsVisibleToPlayer(Render.Actor actor) => true;
        public bool IsInsideVisibleAngles(Render.Actor actor) => true;
        public bool BehindPortal(Render.Actor actor, object destination) => RejectAtPortal;
        public Render.Sprite? GetThingSprite(Render.Actor actor)
        {
            SpriteLookups++;
            return new(actor.Position, 1, 2, SpriteFlags, new object(), HasVoxel ? new object() : null);
        }
        public Table GetSpriteColorTable(Colormap colormap, uint color, bool noColoredLighting) => new(color, 0, 0, null);
        public bool ShouldDrawShadow(Render.Actor actor) => true;
        public void ProjectWall(Render.Draw draw) => Walls.Add(draw);
        public void ProjectVoxel(Render.Draw draw) => Voxels.Add(draw);
        public void ProjectSprite(Render.Draw draw) => Sprites.Add(draw);
    }
}
