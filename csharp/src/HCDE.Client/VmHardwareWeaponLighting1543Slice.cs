using HCDE.Playsim;
using Bob = HCDE.Client.VmHardwareWeaponBob1542Slice;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using LightBand = HCDE.Client.VmHardwareSpriteRender1539Slice.LightBand;
using Area = HCDE.Client.VmHardwareFakeFlat1466Slice.Area;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;

namespace HCDE.Client;

/// <summary>Hardware weapon sector lighting, fullbright, and render-style selection.</summary>
public static class VmHardwareWeaponLighting1543Slice
{
    private const byte TransSoulsAlpha = 1;
    private const byte AlphaOne = 2;
    private const byte ColorIsFixed = 8;
    private const byte InvertSource = 16;
    private const int NoTextureShader = 6;
    private const uint White = 0xffffff;

    public sealed record Sector(int LightLevel, Colormap Map, Plane Floor, bool HasThreeDFloors,
        IReadOnlyList<LightBand> Bands, uint SpriteColor);
    public readonly record struct LightingOptions(int Mode, int LightLevelOffset, int ExtraLight,
        bool FullbrightScene, bool NoColoredSpriteLighting, bool BrightFog, bool HasFadeTable, bool PureLight);
    public readonly record struct WeaponLighting(int Level, Colormap Map, bool Below);
    public readonly record struct StyleOptions(bool ForceAlpha, bool ForceStyle, int FuzzType, float TransSouls,
        bool FullbrightOverrides);
    public readonly record struct Owner(ActorRenderStyle Style, uint FillColor);
    public readonly record struct VisualStyle(float Alpha, ActorRenderStyle? Style = null, bool Invert = false);
    public readonly record struct PreparedStyle(ActorRenderStyle Style, float Alpha, int OverrideShader,
        uint ObjectColor, WeaponLighting Lighting);

    public interface ILightingHost
    {
        Sector ResolveFakeFlat(Sector sector, Area area);
        int CheckSpriteGlow(Sector sector, int level, Point playerPosition);
    }

    public interface IStyleHost : Bob.IHost
    {
        (ActorRenderStyle Style, float Alpha) GetLayerStyle(Bob.Layer layer, Owner owner, double fraction);
        VisualStyle AlterWeaponSprite(Owner owner, VisualStyle visual);
    }

    public static WeaponLighting GetWeaponLighting(ILightingHost host, VmLighting1277 lighting, Sector sector,
        Point position, Point playerPosition, Area area, LightingOptions options)
    {
        if (options.FullbrightScene)
            return new WeaponLighting(255, new Colormap(White, 0, 0, 0, 0), false);

        Sector fake = host.ResolveFakeFlat(sector, area);
        int level = VmHwFlat1471Slice.RescaleLightLevel(fake.LightLevel, options.LightLevelOffset);
        Colormap map = fake.Map;
        if (sector.HasThreeDFloors && !options.NoColoredSpriteLighting)
        {
            for (int index = 0; index < sector.Bands.Count; index++)
            {
                Plane lowerPlane = index + 1 < sector.Bands.Count ? sector.Bands[index + 1].Plane : sector.Floor;
                if (lowerPlane.HeightAt(position) < position.Z)
                {
                    var band = sector.Bands[index];
                    map = band.Light.Map;
                    level = VmHwFlat1471Slice.RescaleLightLevel(band.Light.Level, options.LightLevelOffset);
                    break;
                }
            }
        }
        else if (options.NoColoredSpriteLighting)
        {
            map = map with { Light = White, BlendFactor = 0, Desaturation = 0 };
        }

        level = lighting.CalcLightLevel(options.Mode, level, options.ExtraLight, true, 0, options.PureLight);
        if (VmLighting1277.IsSoftware(options.Mode) || level < 92)
        {
            double darkness = 36.0 / 31.0 - (level / 255.0) * (63.0 / 31.0);
            level = (int)((1.0 - Math.Clamp(darkness, 0.0, 1.0)) * 255);
        }
        else
        {
            level = (2 * level + 255) / 3;
        }
        level = host.CheckSpriteGlow(sector, level, playerPosition);
        if (options.BrightFog && (options.HasFadeTable || map.Fade != 0))
            level = 255;
        return new WeaponLighting(level, map, !ReferenceEquals(fake, sector) && area == Area.Below);
    }

    public static WeaponLighting SetBright(WeaponLighting lighting)
    {
        uint color = lighting.Map.Light;
        uint light = lighting.Below
            ? (color & 0xff000000) | (BrightChannel(color >> 16) << 16) | (BrightChannel(color >> 8) << 8) | BrightChannel(color)
            : White;
        return lighting with { Level = 255, Map = lighting.Map with { Light = light } };
    }

    public static PreparedStyle? GetWeaponRenderStyle(IStyleHost host, Bob.Layer layer, Owner owner,
        Sector sector, WeaponLighting lighting, double fraction, StyleOptions options)
    {
        var initial = host.GetLayerStyle(layer, owner, fraction);
        VisualStyle visual = host.AlterWeaponSprite(owner, new VisualStyle(initial.Alpha));
        float alpha = options.ForceAlpha ? 0 : visual.Alpha;
        ActorRenderStyle style = options.ForceStyle ? initial.Style : visual.Style ?? initial.Style;
        if (style.Operation == ActorBlendOperation.None)
            return null;
        if (visual.Invert)
            style = style with { Flags = (byte)(style.Flags | InvertSource) };

        int shader = -1;
        if (style.Operation == ActorBlendOperation.Fuzz)
        {
            if (options.FuzzType != 0)
            {
                style = ActorRenderStyle.Translucent;
                shader = NoTextureShader + options.FuzzType;
                alpha = 0.99f;
            }
            else
            {
                style = style with { Operation = ActorBlendOperation.Shadow };
            }
        }

        if ((style.Flags & TransSoulsAlpha) != 0)
            alpha = options.TransSouls;
        else if ((style.Flags & AlphaOne) != 0)
            alpha = 1;
        else if (alpha == 0)
            alpha = visual.Alpha;
        if (!style.IsVisible(alpha))
            return null;

        uint color = ((owner.Style.Flags & ColorIsFixed) != 0 ? owner.FillColor : White) | 0xff000000;
        bool bright = Bob.IsBright(host, layer, options.FullbrightOverrides);
        if (bright)
            lighting = SetBright(lighting);
        else
            color = Modulate(color, sector.SpriteColor);
        return new PreparedStyle(style, alpha, shader, color, lighting);
    }

    private static uint BrightChannel(uint channel) => (3 * (channel & 255) + 255) / 4;

    private static uint Modulate(uint color, uint tint)
    {
        if ((color & White) == White)
            return tint;
        if ((tint & White) == White)
            return color;
        uint red = ((color >> 16) & 255) * ((tint >> 16) & 255) / 255;
        uint green = ((color >> 8) & 255) * ((tint >> 8) & 255) / 255;
        uint blue = (color & 255) * (tint & 255) / 255;
        return (tint & 0xff000000) | (red << 16) | (green << 8) | blue;
    }
}
