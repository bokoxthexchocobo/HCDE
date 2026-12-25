using System.Numerics;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using LightTable = HCDE.Client.VmSwDynamicColormap1476Slice.Table;
using Sprite = HCDE.Client.VmSwMaskedSprite1482Slice;
using Style = HCDE.Client.VmSwSpriteStyle1481Slice;

namespace HCDE.Client;

/// <summary>Prepares software player-sprite layers and dispatches deferred sprite draws.</summary>
public sealed class VmSwPlayerSprites1489Slice(VmSwPlayerSprites1489Slice.Host host)
{
    public const int WeaponLayer = 1;
    public const int TargetCenterLayer = int.MaxValue - 2;

    public sealed record Layer(int Id, object? Caller, double X, double Y, double OldX, double OldY, bool FirstTic);
    public sealed record Player(int Index, IReadOnlyList<Layer> Layers);
    public sealed record Actor(int Health, Player? Player);
    public sealed record Sector(int LightLevel, Colormap Map, uint SpriteColor);
    public sealed record Caster(Sector Model, bool DoubleShadow, bool FadeWalls, double Bottom);
    public sealed record LightBand(double PlaneHeight, Colormap Map, Caster? Caster);
    public sealed record View(Actor? Camera, Sector Sector, IReadOnlyList<LightBand> Bands, double Z, double TicFraction);
    public sealed record LayerDraw(Layer Layer, Actor Owner, Vector2 Bob, double WeaponX, double WeaponY,
        double Fraction, int LightLevel, LightTable Colormap, bool Foggy);
    public readonly record struct Bounds(int Left, int Top, int Width, int Height);

    public sealed record AcceleratedSprite(object Texture, int Width, int Height, int X, double TextureMid,
        int ScaleX, float ScaleY, int Translation, bool Flip, float Alpha, Style.Style Style, uint Fill,
        object? SpecialColormap, uint Overlay, uint LightColor, byte Desaturate);
    public sealed record AcceleratedDraw(AcceleratedSprite Sprite, Bounds Clip, double X, double Y,
        double Width, double Height, uint LightColor);
    public sealed record SoftwareSprite(Sprite.Image Image, int X1, int X2, double TextureMid, double ScaleY,
        bool FlipY, float Alpha, int Translation, Style.Style Style, uint Fill, Style.Light Light);

    public interface Host
    {
        bool DrawPlayerSprites { get; }
        bool ChaseCamera { get; }
        bool DeathCamera { get; }
        bool NoColoredSpriteLighting { get; }
        bool HasFadeTable { get; }
        bool HasLevelFade { get; }
        bool HasCrosshair { get; }
        int FixedLightLevel { get; }
        Bounds Window { get; }
        double CenterY { get; set; }
        (Sector Sector, int FloorLight, int CeilingLight) FakeFlat(Sector sector);
        LightTable GetSpriteColormap(Colormap map, uint spriteColor, bool noColor);
        void Set2DBobMode();
        double ModifyFraction(double fraction);
        double SmoothBobFraction(double fraction);
        Vector2 InterpolateBob(int player, double fraction);
        double ModifyObjectFraction(Layer layer, double fraction);
        void RenderLayer(LayerDraw layer);
        void DrawAccelerated(AcceleratedDraw draw);
    }

    private readonly List<AcceleratedSprite> _accelerated = [];

    public void Render(View view)
    {
        if (!host.DrawPlayerSprites || view.Camera is not { Player: { } player } camera
            || host.ChaseCamera || (host.DeathCamera && camera.Health <= 0))
            return;

        var sector = view.Sector;
        LightTable table;
        int floorLight;
        int ceilingLight;
        if (host.FixedLightLevel < 0 && view.Bands.Count != 0)
        {
            var map = sector.Map;
            for (var index = view.Bands.Count - 1; index >= 0; index--)
            {
                var band = view.Bands[index];
                if (!(view.Z <= band.PlaneHeight))
                    continue;
                if (band.Caster is { } caster && !(caster.DoubleShadow && view.Z <= caster.Bottom))
                {
                    sector = caster.Model;
                    map = caster.FadeWalls ? sector.Map : band.Map;
                }
                break;
            }

            table = host.GetSpriteColormap(map, sector.SpriteColor, host.NoColoredSpriteLighting);
            floorLight = ceilingLight = sector.LightLevel;
        }
        else
        {
            (sector, floorLight, ceilingLight) = host.FakeFlat(sector);
            table = host.GetSpriteColormap(sector.Map, sector.SpriteColor, host.NoColoredSpriteLighting);
        }

        var foggy = host.HasLevelFade || table.Fade != 0 || host.HasFadeTable;
        var level = (floorLight + ceilingLight) >> 1;
        var savedCenterY = host.CenterY;
        host.CenterY = host.Window.Height / 2;
        try
        {
            host.Set2DBobMode();
            var bobFraction = host.SmoothBobFraction(host.ModifyFraction(view.TicFraction));
            var bob = host.InterpolateBob(player.Index, bobFraction);
            var weaponX = 0.0;
            var weaponY = 0.0;
            var weapon = player.Layers.FirstOrDefault(layer => layer.Id == WeaponLayer);
            if (weapon is not null)
            {
                if (weapon.FirstTic)
                {
                    weaponX = weapon.X;
                    weaponY = weapon.Y;
                }
                else
                {
                    var fraction = host.ModifyObjectFraction(weapon, view.TicFraction);
                    weaponX = weapon.OldX + (weapon.X - weapon.OldX) * fraction;
                    weaponY = weapon.OldY + (weapon.Y - weapon.OldY) * fraction;
                }
            }

            foreach (var layer in player.Layers)
            {
                if (layer.Caller is null || (layer.Id == TargetCenterLayer && host.HasCrosshair))
                    continue;

                var fraction = host.ModifyObjectFraction(layer, view.TicFraction);
                host.RenderLayer(new(layer, camera, bob, weaponX, weaponY, fraction, level, table, foggy));
            }
        }
        finally
        {
            host.CenterY = savedCenterY;
        }
    }

    public void Enqueue(AcceleratedSprite sprite) => _accelerated.Add(sprite);

    public void RenderRemaining()
    {
        var window = host.Window;
        var submitted = 0;
        var count = _accelerated.Count;
        try
        {
            for (; submitted < count; submitted++)
            {
                var sprite = _accelerated[submitted];
                var x = window.Left + sprite.X;
                var y = window.Top + window.Height / 2 - sprite.TextureMid * sprite.ScaleY - 0.5;
                var width = unchecked(sprite.Width * sprite.ScaleX) / 65536.0;
                var height = sprite.Height * sprite.ScaleY;
                host.DrawAccelerated(new(sprite, window, x, y, width, height, sprite.LightColor | 0xff000000));
            }
        }
        finally
        {
            _accelerated.RemoveRange(0, submitted);
        }
    }

    public static void RenderSoftware(SoftwareSprite sprite, Style.Host styleHost, Sprite.Host columnHost)
    {
        var style = new Style(styleHost);
        if (!style.SetStyle(sprite.Style, sprite.Alpha, sprite.Translation, sprite.Fill, sprite.Light))
            return;

        var center = columnHost.Height / 2;
        var height = sprite.Image.LogicalHeight;
        double top;
        double bottom;
        if (sprite.FlipY)
        {
            top = center + (sprite.TextureMid - height) * -sprite.ScaleY;
            bottom = top + height * -sprite.ScaleY;
        }
        else
        {
            top = center - sprite.TextureMid * sprite.ScaleY;
            bottom = top + height * sprite.ScaleY;
        }

        new Sprite(columnHost, style).DrawMasked2D(sprite.X1, sprite.X2, top, bottom, sprite.Image, sprite.Style);
    }
}
