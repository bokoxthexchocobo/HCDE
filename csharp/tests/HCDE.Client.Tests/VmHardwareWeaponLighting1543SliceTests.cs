using System.Numerics;
using HCDE.Playsim;
using static HCDE.Client.VmHardwareWeaponLighting1543Slice;
using Bob = HCDE.Client.VmHardwareWeaponBob1542Slice;
using Area = HCDE.Client.VmHardwareFakeFlat1466Slice.Area;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;

namespace HCDE.Client.Tests;

public class VmHardwareWeaponLighting1543SliceTests
{
    private static readonly Colormap Fog = new(0x80604020, 0x123456, 3, 4, 5);
    private static readonly Sector View = new(120, Fog, At(0), false, [], 0x804080ff);
    private static readonly LightingOptions Options = new(VmLighting1277.LinearStandard, 0, 0, false, false, false, false, false);

    [Fact]
    public void BandLookupUsesStrictLowerPlaneAndResolvesUnderwaterGlow()
    {
        var sector = View with
        {
            HasThreeDFloors = true,
            Bands = [new(At(20), new(200, default, false), true), new(At(10), new(150, Fog, false), true)]
        };
        var host = new Host { Fake = View with { LightLevel = 50 } };
        var lighting = GetWeaponLighting(host, new(), sector, new(0, 0, 10), new(0, 0, 5), Area.Below, Options);
        Assert.Equal(new WeaponLighting(190, Fog, true), lighting);
        Assert.Equal(new Point(0, 0, 5), host.GlowPosition);
    }

    [Fact]
    public void SoftwareLightCurveAndBrightFogPreserveFakeFlatFog()
    {
        var host = new Host { Fake = View with { LightLevel = 100 } };
        var options = Options with { Mode = VmLighting1277.DoomSoftware, NoColoredSpriteLighting = true };
        var light = GetWeaponLighting(host, new(), View, default, default, Area.Above, options);
        Assert.Equal(new WeaponLighting(167, Fog with { Light = 0xffffff, BlendFactor = 0, Desaturation = 0 }, false), light);
        Assert.Equal(light with { Level = 255 },
            GetWeaponLighting(host, new(), View, default, default, Area.Above, options with { BrightFog = true }));
        Assert.Equal(new WeaponLighting(255, new(0xffffff, 0, 0, 0, 0), false),
            GetWeaponLighting(host, new(), View, default, default, Area.Above, options with { FullbrightScene = true }));
    }

    [Fact]
    public void FullbrightUnderwaterPreservesFogAndLightMetadata()
    {
        var light = new WeaponLighting(100, Fog, true);
        Assert.Equal(light with { Level = 255, Map = Fog with { Light = 0x80876f57 } }, SetBright(light));
        Assert.Equal(0xffffffu, SetBright(light with { Below = false }).Map.Light);
    }

    [Fact]
    public void FuzzOverridesStyleAndFullbrightSkipsSectorTint()
    {
        var host = new Host
        {
            Visual = new(0.4f, new ActorRenderStyle(ActorBlendOperation.Fuzz, ActorAlphaFactor.Source, ActorAlphaFactor.InverseSource), true)
        };
        var light = new WeaponLighting(100, Fog, false);
        var owner = new Owner(ActorRenderStyle.Normal with { Flags = 8 }, 0x4080c0);
        var layer = new Bob.Layer { StateFullbright = true };
        var result = GetWeaponRenderStyle(host, layer, owner, View, light, 0.25, new(false, false, 3, 0.75f, false));
        Assert.Equal(new PreparedStyle(ActorRenderStyle.Translucent, 0.99f, 9, 0xff4080c0, SetBright(light)), result);
    }

    [Fact]
    public void ForcedStyleRetainsSourceInversionAndAppliesTransSoulsAndTint()
    {
        var host = new Host { Initial = ActorRenderStyle.Translucent with { Flags = 1 }, Visual = new(0, default(ActorRenderStyle), true) };
        var light = new WeaponLighting(100, Fog, false);
        var owner = new Owner(ActorRenderStyle.Normal with { Flags = 8 }, 0x4080c0);
        var result = GetWeaponRenderStyle(host, new Bob.Layer(), owner, View, light, 0.25, new(true, true, 0, 0.75f, false));
        Assert.Equal(new PreparedStyle(host.Initial with { Flags = 17 }, 0.75f, -1, 0x801040c0, light), result);
        Assert.Null(GetWeaponRenderStyle(host, new Bob.Layer(), owner, View, light, 0.25, default));
    }

    private static Plane At(double height) => new(new Point(0, 0, 1), -height);

    private sealed class Host : ILightingHost, IStyleHost
    {
        public Sector? Fake { get; init; }
        public Point GlowPosition { get; private set; }
        public ActorRenderStyle Initial { get; init; } = ActorRenderStyle.Normal;
        public VisualStyle Visual { get; init; }
        public Sector ResolveFakeFlat(Sector sector, Area area) => Fake ?? sector;
        public int CheckSpriteGlow(Sector sector, int level, Point playerPosition)
        {
            GlowPosition = playerPosition;
            return level + 5;
        }
        public (ActorRenderStyle Style, float Alpha) GetLayerStyle(Bob.Layer layer, Owner owner, double fraction) => (Initial, 0.5f);
        public VisualStyle AlterWeaponSprite(Owner owner, VisualStyle visual) => Visual;
        public void SetBobMode(Bob.BobMode mode) => throw new NotSupportedException();
        public double ModifyFraction(double fraction) => throw new NotSupportedException();
        public double ModifyLayerFraction(Bob.Layer layer, double fraction) => throw new NotSupportedException();
        public Vector2 InterpolateFlatBob(double fraction) => throw new NotSupportedException();
        public (Vector3 Translation, Vector3 Rotation) InterpolateSpatialBob(double fraction) => throw new NotSupportedException();
        public Bob.Layer? FindWeaponLayer() => throw new NotSupportedException();
        public Vector3? GetWeaponBobPivot(object caller) => throw new NotSupportedException();
        public Bob.TextureBrightness? FindFrameBrightness(int sprite, int frame) => null;
    }
}
