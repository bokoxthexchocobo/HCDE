namespace HCDE.Client;

/// <summary>Player, sector and fullscreen blending from rendering/2d/v_blend.cpp.</summary>
public static class VmViewBlend1411Slice
{
    private const int PoisonFlash = 2, IceFlash = 4, HazardFlash = 8, TicRate = 35;
    public struct Blend { public float R, G, B, A; }
    public readonly record struct Position(double X, double Y, double Z);
    public sealed record Plane(Func<Position, double> Height, Func<Position, int> PointOnSide);
    public sealed record Light(Plane Plane, uint Color, bool HasCaster, bool FadeWalls);
    public sealed class Sector(Plane floor, Plane ceiling)
    {
        public Plane Floor { get; } = floor;
        public Plane Ceiling { get; } = ceiling;
        public Sector? HeightSector { get; init; }
        public uint BottomMap { get; init; }
        public uint TopMap { get; init; }
        public uint MidMap { get; init; }
        public uint SelfMap { get; init; }
        public uint GlobalColormap { get; init; }
        public uint FadeColor { get; init; }
        public bool Has3DFloors { get; init; }
        public IReadOnlyList<Light> Lights { get; init; } = [];
    }
    public sealed record Level(uint HazardFlash, uint HazardColor);
    public sealed class InventoryItem(Func<uint>? getBlend)
    {
        public Func<uint>? GetBlend { get; } = getBlend;
        public InventoryItem? Next { get; set; }
    }
    public sealed class Actor(Level level)
    {
        public Level Level { get; } = level;
        public Player? Player { get; set; }
        public bool IceDamage { get; init; }
        public Func<uint>? PainFlash { get; init; }
        public InventoryItem? Inventory { get; set; }
    }
    public enum FullbrightMode { None, Torch, NightVision }
    public sealed class Player(Actor pawn)
    {
        public Actor Pawn { get; } = pawn;
        public uint BonusCount { get; init; }
        public uint DamageCount { get; init; }
        public int PoisonCount { get; init; }
        public int HazardCount { get; init; }
        public int FixedColormap { get; init; } = -1;
        public int ExtraLight { get; init; }
        public int FixedLightLevel { get; init; } = -1;
        public bool ForceFullbright { get; init; }
        public Func<FullbrightMode>? GetFullbrightMode { get; init; }
        public Blend FadeTo { get; init; }
    }
    public sealed class Settings
    {
        public float PowerupFade { get; init; } = 1;
        public float PickupFade { get; init; } = 1;
        public float BloodFade { get; init; } = 1;
        public float UnderwaterFade { get; init; } = 1;
        public bool SmoothPain { get; init; }
        public float PainStrength { get; init; } = 0.6f;
        public int PaletteFlash { get; init; }
        public uint PickupColor { get; init; } = 0xd7ba45;
        public int RenderMode { get; init; }
        public bool EnhancedNightVision { get; init; }
        public bool FakeRadio { get; init; }
        public float FakeRadioStrength { get; init; }
        public bool GeometryAo { get; init; }
        public float GeometryAoStrength { get; init; }
    }
    public sealed record Context(Sector Sector, Player ConsolePlayer, Actor? Camera, Position ViewPosition,
        Settings Settings, bool TrueColor, Func<uint, uint> BlendForColormap);
    public readonly record struct Result(Blend Color, uint ModulateColor);
    public readonly record struct DrawCommand(uint Color, float Alpha, bool Multiply, int X, int Y, int Width, int Height);

    public static void AddBlend(float r, float g, float b, float a, ref Blend blend)
    {
        if (a <= 0) return;
        var a2 = blend.A + (1 - blend.A) * a;
        var a3 = blend.A / a2;
        blend.R = blend.R * a3 + r * (1 - a3);
        blend.G = blend.G * a3 + g * (1 - a3);
        blend.B = blend.B * a3 + b * (1 - a3);
        blend.A = a2;
    }

    public static void AddPlayerBlend(Player player, ref Blend blend, float maxInventoryAlpha, int maxPainBlend, Settings settings)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(settings);
        for (var item = player.Pawn.Inventory; item is not null; item = item.Next)
        {
            var color = item.GetBlend?.Invoke() ?? 0;
            if (Alpha(color) == 0) continue;
            var inventoryAlpha = Alpha(color) * settings.PowerupFade / 255f;
            AddBlend(Red(color) / 255f, Green(color) / 255f, Blue(color) / 255f, inventoryAlpha, ref blend);
            if (inventoryAlpha > maxInventoryAlpha) maxInventoryAlpha = inventoryAlpha;
        }
        if (player.BonusCount != 0)
        {
            var count = unchecked((int)(player.BonusCount << 3));
            count = (int)(count * settings.PickupFade);
            AddBlend(Red(settings.PickupColor) / 255f, Green(settings.PickupColor) / 255f, Blue(settings.PickupColor) / 255f,
                count > 128 ? 0.5f : count / 255f, ref blend);
        }
        var painFlash = player.Pawn.PainFlash?.Invoke() ?? 0;
        if (Alpha(painFlash) != 0)
        {
            var count = (int)SoftwarePainBlend.DamageToAlpha[(int)Math.Min(unchecked(player.DamageCount * Alpha(painFlash)) / 255u, 113u)];
            if (settings.SmoothPain && player.DamageCount > 0)
            {
                var raw = unchecked((int)player.DamageCount);
                var linear = SoftwarePainBlend.SmoothScale(raw, 0);
                var smoothed = SoftwarePainBlend.SmoothScale(raw, settings.PainStrength);
                if (linear > 0) count = (int)(count * (smoothed / linear));
            }
            count = (int)(count * settings.BloodFade);
            if (count != 0)
            {
                if (count > maxPainBlend) count = maxPainBlend;
                AddBlend(Red(painFlash) / 255f, Green(painFlash) / 255f, Blue(painFlash) / 255f, count / 255f, ref blend);
            }
        }
        if (player.PoisonCount != 0)
        {
            var count = Math.Min(player.PoisonCount, 64);
            if ((settings.PaletteFlash & PoisonFlash) != 0) AddBlend(44 / 255f, 92 / 255f, 36 / 255f, ((count + 7) >> 3) * 0.1f, ref blend);
            else AddBlend(0.04f, 0.2571f, 0, count / 93.2571428571f, ref blend);
        }
        if (player.HazardCount != 0)
        {
            var level = player.Pawn.Level;
            if ((settings.PaletteFlash & HazardFlash) != 0)
            {
                if (player.HazardCount > 16 * TicRate || (player.HazardCount & 8) != 0)
                    AddBlend(Red(level.HazardFlash) / 255f, Green(level.HazardFlash) / 255f, Blue(level.HazardFlash) / 255f, 0.125f, ref blend);
            }
            else
            {
                var count = Math.Min(player.HazardCount / 8, 64);
                AddBlend(Red(level.HazardColor) / 255f, Green(level.HazardColor) / 255f, Blue(level.HazardColor) / 255f,
                    count / 93.2571428571f, ref blend);
            }
        }
        if (player.Pawn.IceDamage)
        {
            if ((settings.PaletteFlash & IceFlash) != 0) AddBlend(0, 0, 224 / 255f, 0.5f, ref blend);
            else AddBlend(0.25f, 0.25f, 0.853f, 0.4f, ref blend);
        }
        if (blend.A > maxInventoryAlpha) blend.A = maxInventoryAlpha;
    }

    public static Result CalcBlend(Context context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var settings = context.Settings;
        var sector = context.Sector;
        var blend = new Blend();
        uint modulate = 0xffffffff;
        uint sectorBlend = 0;
        var player = context.Camera?.Player;
        var fullbright = player is not null && (player.FixedColormap != -1 || player.ExtraLight == int.MinValue ||
            player.FixedLightLevel != -1 || player.ForceFullbright);
        if (!fullbright)
        {
            var position = context.ViewPosition;
            if (!sector.Has3DFloors)
            {
                if (sector.HeightSector is { } heightSector)
                    sectorBlend = heightSector.Floor.PointOnSide(position) < 0 ? heightSector.BottomMap :
                        heightSector.Ceiling.PointOnSide(position) < 0 ? heightSector.TopMap : heightSector.MidMap;
                else sectorBlend = sector.SelfMap != 0 ? sector.SelfMap : sector.GlobalColormap;
            }
            else
            {
                for (var i = 0; i < sector.Lights.Count; i++)
                {
                    var light = sector.Lights[i];
                    var bottom = i < sector.Lights.Count - 1 ? sector.Lights[i + 1].Plane.Height(position) : sector.Floor.Height(position);
                    if (bottom < position.Z && (!light.HasCaster || !light.FadeWalls))
                    {
                        sectorBlend = light.Color;
                        if (sectorBlend == sector.FadeColor) sectorBlend = 0;
                        if (Alpha(sectorBlend) == 0 && sectorBlend != 0) sectorBlend |= 128u << 24;
                        break;
                    }
                }
            }
            if (Alpha(sectorBlend) == 0 && context.TrueColor) sectorBlend = context.BlendForColormap(sectorBlend);
            if (Alpha(sectorBlend) == 255)
            {
                if (Red(sectorBlend) != 0 || Green(sectorBlend) != 0 || Blue(sectorBlend) != 0) modulate = sectorBlend;
            }
            else if (Alpha(sectorBlend) != 0)
            {
                var count = (int)(Alpha(sectorBlend) * settings.UnderwaterFade);
                AddBlend(Red(sectorBlend) / 255f, Green(sectorBlend) / 255f, Blue(sectorBlend) / 255f, count / 255f, ref blend);
            }
        }
        else if (player is not null && (player.FixedLightLevel != -1 || player.ForceFullbright) && player.FixedColormap == -1)
        {
            uint color = 0xffffffff;
            var mode = (player.GetFullbrightMode ?? throw new InvalidOperationException("Fullbright mode provider is required."))();
            if (mode == FullbrightMode.Torch)
            {
                var r = settings.RenderMode < 4 ? 1f : 0.8f + (7 - player.FixedLightLevel) / 70f;
                if (r > 1) r = 1;
                var red = (int)(r * 255);
                var blue = settings.EnhancedNightVision ? red * 3 / 4 : red;
                color = Pack(255, unchecked((byte)red), unchecked((byte)red), unchecked((byte)blue));
            }
            else if (mode == FullbrightMode.NightVision) color = Pack(255, 104, 255, 104);
            modulate = color;
        }
        if (player is not null) AddPlayerBlend(player, ref blend, 0.5f, 175, settings);
        if (context.Camera is not null)
        {
            var fade = (context.Camera.Player ?? context.ConsolePlayer).FadeTo;
            AddBlend(fade.R, fade.G, fade.B, fade.A, ref blend);
        }
        if (!fullbright && (settings.FakeRadio || settings.GeometryAo))
        {
            float darken = 0;
            if (settings.FakeRadio) darken += Math.Clamp(settings.FakeRadioStrength, 0, 1) * 0.06f;
            if (settings.GeometryAo) darken += Math.Clamp(settings.GeometryAoStrength, 0, 1) * 0.08f;
            if (darken > 0) AddBlend(0, 0, 0, Math.Clamp(darken, 0, 0.18f), ref blend);
        }
        blend.R = Math.Clamp(blend.R * 255, 0, 255);
        blend.G = Math.Clamp(blend.G * 255, 0, 255);
        blend.B = Math.Clamp(blend.B * 255, 0, 255);
        return new(blend, modulate);
    }

    public static void DrawBlend(Context context, int width, int height, Action<DrawCommand> dim)
    {
        ArgumentNullException.ThrowIfNull(dim);
        var result = CalcBlend(context);
        if (result.ModulateColor != 0xffffffff) dim(new(result.ModulateColor, 1, true, 0, 0, width, height));
        var blend = result.Color;
        dim(new(Pack(255, unchecked((byte)blend.R), unchecked((byte)blend.G), unchecked((byte)blend.B)), blend.A, false, 0, 0, width, height));
    }

    private static uint Alpha(uint color) => color >> 24;
    private static uint Red(uint color) => color >> 16 & 255;
    private static uint Green(uint color) => color >> 8 & 255;
    private static uint Blue(uint color) => color & 255;
    private static uint Pack(uint a, uint r, uint g, uint b) => a << 24 | r << 16 | g << 8 | b;
}
