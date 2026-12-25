using System.Numerics;
using Draw = HCDE.Client.VmSwPlayerSprites1489Slice;
using Table = HCDE.Client.VmSwDynamicColormap1476Slice.Table;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Texture = HCDE.Client.VmSwTexture1479Slice;
using Style = HCDE.Client.VmSwSpriteStyle1481Slice;

namespace HCDE.Client.Tests;

public class VmSwPlayerSprites1489SliceTests
{
    private static readonly Draw.Sector Base = new(120, new(10, 0, 0, 0, 0), 1);
    private static readonly Style.Style Normal = new(Style.Operation.Add, Style.Alpha.Source,
        Style.Alpha.InverseSource, Style.Flags.None);

    [Fact]
    public void LayersUseNearestLightBandAndInterpolatedWeaponAndSkipOwnedCrosshair()
    {
        var host = new RecordingHost { HasCrosshair = true };
        var renderer = new Draw(host);
        var model = new Draw.Sector(90, new(30, 0, 0, 0, 0), 7);
        var extra = new Colormap(40, 0x1234, 0, 0, 0);
        var actor = new Draw.Actor(100, new(2,
        [
            new(Draw.WeaponLayer, new object(), 10, 20, 2, 4, false),
            new(Draw.TargetCenterLayer, new object(), 0, 0, 0, 0, true),
            new(4, null, 0, 0, 0, 0, true),
            new(5, new object(), 0, 0, 0, 0, true)
        ]));
        renderer.Render(new(actor, Base, [new(90, Base.Map, null), new(50, extra, new(model, false, false, 10))], 40, 0.5));

        Assert.Equal(37.0, host.CenterY);
        Assert.Equal(new[] { 1, 5 }, host.Layers.Select(layer => layer.Layer.Id));
        Assert.Equal((extra, 7u, true), host.ColormapRequest!.Value);
        Assert.All(host.Layers, layer =>
        {
            Assert.Equal((4.0, 8.0), (layer.WeaponX, layer.WeaponY));
            Assert.Equal(90, layer.LightLevel);
            Assert.True(layer.Foggy);
            Assert.Equal(new Vector2(2, 0.25f), layer.Bob);
        });
        Assert.Equal(new[] { 12.0, 12.0 }, host.LayerCenters);
    }

    [Fact]
    public void DoubleShadowFallsBackToViewSectorAndFixedLightUsesFakeFlat()
    {
        var host = new RecordingHost();
        var renderer = new Draw(host);
        var actor = new Draw.Actor(100, new(2, [new(2, new object(), 0, 0, 0, 0, true)]));
        var model = new Draw.Sector(90, new(30, 0, 0, 0, 0), 7);
        var view = new Draw.View(actor, Base, [new(50, Base.Map, new(model, true, false, 42))], 40, 0.5);
        renderer.Render(view);
        Assert.Equal(120, host.Layers[0].LightLevel);
        Assert.Equal((Base.Map, Base.SpriteColor, true), host.ColormapRequest!.Value);
        Assert.Equal(0, host.FakeFlatCalls);

        host.FixedLightLevel = 0;
        renderer.Render(view);
        Assert.Equal(1, host.FakeFlatCalls);
        Assert.Equal(70, host.Layers[1].LightLevel);
    }

    [Fact]
    public void DeferredDrawUsesViewportClipAndConsumesTheQueue()
    {
        var host = new RecordingHost();
        var renderer = new Draw(host);
        renderer.Enqueue(new(new object(), 8, 10, 3, 4, 98304, 2, 7, true, 0.7f, Normal,
            0x11, null, 0x22, 0x33123456, 42));
        renderer.RenderRemaining();
        renderer.RenderRemaining();
        var draw = Assert.Single(host.Accelerated);
        Assert.Equal((13.0, 23.5, 12.0, 20.0), (draw.X, draw.Y, draw.Width, draw.Height));
        Assert.Equal(host.Window, draw.Clip);
        Assert.Equal(0xff123456u, draw.LightColor);
        Assert.Equal(7, draw.Sprite.Translation);
        Assert.True(draw.Sprite.Flip);
    }

    [Fact]
    public void DeferredDrawRetryDoesNotReplayAlreadySubmittedSprites()
    {
        var host = new RecordingHost { FailTranslation = 2 };
        var renderer = new Draw(host);
        var sprite = new Draw.AcceleratedSprite(new object(), 8, 10, 3, 4, 98304, 2, 1,
            false, 1, Normal, 0, null, 0, 0xffffff, 0);
        renderer.Enqueue(sprite);
        renderer.Enqueue(sprite with { Translation = 2 });
        Assert.Throws<InvalidOperationException>(renderer.RenderRemaining);
        host.FailTranslation = null;
        renderer.RenderRemaining();
        Assert.Equal(new[] { 1, 2 }, host.Accelerated.Select(draw => draw.Sprite.Translation));
    }

    [Fact]
    public void SoftwareSpriteUsesMaskedColumnPathAndRejectsInvisibleStyle()
    {
        var host = new VmSwMaskedSprite1482SliceTests.RecordingHost();
        var pixels = new VmSwMaskedSprite1482SliceTests.Pixels(2, 4) { Indexed = [1, 1, 1, 1, 2, 2, 2, 2] };
        var sprite = new Draw.SoftwareSprite(new(new Texture(pixels), 4, false), 0, 2, 2, 1, false,
            1, 0, Normal, 0, new(null, 0));
        Draw.RenderSoftware(sprite, host, host);
        Assert.Equal(new[] { (2, 4), (2, 4) }, host.Columns.Select(column => (column.Y, column.Count)));
        host.Columns.Clear();
        Draw.RenderSoftware(sprite with { Alpha = 0 }, host, host);
        Assert.Empty(host.Columns);
    }

    private sealed class RecordingHost : Draw.Host
    {
        public bool DrawPlayerSprites => true;
        public bool ChaseCamera => false;
        public bool DeathCamera => false;
        public bool NoColoredSpriteLighting => true;
        public bool HasFadeTable => false;
        public bool HasLevelFade => false;
        public bool HasCrosshair { get; init; }
        public int FixedLightLevel { get; set; } = -1;
        public Draw.Bounds Window => new(10, 20, 50, 25);
        public double CenterY { get; set; } = 37;
        public List<Draw.LayerDraw> Layers { get; } = [];
        public List<double> LayerCenters { get; } = [];
        public List<Draw.AcceleratedDraw> Accelerated { get; } = [];
        public int? FailTranslation { get; set; }
        public (Colormap Map, uint Color, bool NoColor)? ColormapRequest { get; private set; }
        public int FakeFlatCalls { get; private set; }
        public (Draw.Sector Sector, int FloorLight, int CeilingLight) FakeFlat(Draw.Sector sector)
        {
            FakeFlatCalls++;
            return (sector, 60, 80);
        }
        public Table GetSpriteColormap(Colormap map, uint spriteColor, bool noColor)
        {
            ColormapRequest = (map, spriteColor, noColor);
            return new(map.Light, map.Fade, map.Desaturation, null);
        }
        public void Set2DBobMode() { }
        public double ModifyFraction(double fraction) => fraction + 0.1;
        public double SmoothBobFraction(double fraction) => fraction - 0.35;
        public Vector2 InterpolateBob(int player, double fraction) => new(player, (float)fraction);
        public double ModifyObjectFraction(Draw.Layer layer, double fraction) => fraction / 2;
        public void RenderLayer(Draw.LayerDraw layer) { Layers.Add(layer); LayerCenters.Add(CenterY); }
        public void DrawAccelerated(Draw.AcceleratedDraw draw)
        {
            if (draw.Sprite.Translation == FailTranslation)
                throw new InvalidOperationException("Test draw failure.");
            Accelerated.Add(draw);
        }
    }
}
