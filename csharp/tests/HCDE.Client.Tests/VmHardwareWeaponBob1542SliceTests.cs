using System.Numerics;
using HCDE.Client;
using Xunit;
using static HCDE.Client.VmHardwareWeaponBob1542Slice;

namespace HCDE.Client.Tests;

public sealed class VmHardwareWeaponBob1542SliceTests
{
    [Fact]
    public void TextureCanForceOrDisableStateFullbright()
    {
        var host = new Host { Brightness = new(false, true) };
        Assert.False(IsBright(host, new Layer(), true));
        Assert.False(IsBright(host, new Layer { StateFullbright = false }, false));
        Assert.True(IsBright(host, new Layer { StateFullbright = false }, true));
        host.Brightness = new(true, true);
        Assert.False(IsBright(host, new Layer { StateFullbright = true }, true));
        host.Brightness = null;
        Assert.True(IsBright(host, new Layer { StateFullbright = true }, true));
    }

    [Fact]
    public void FlatPositionUsesSmoothGlobalFractionAndSeparateLayerFraction()
    {
        var host = new Host { Weapon = new Layer { X = 8, Y = 16 } };
        FlatPosition result = GetWeaponPosition2D(host, 0.5, true);
        Assert.Equal(BobMode.Flat, host.Mode);
        Assert.Equal(new Vector2(0.15625f, 3), result.Bob);
        Assert.Equal(new Vector2(6, 12), result.Offset);
        Assert.Same(host.Weapon, result.Weapon);
    }

    [Fact]
    public void SpatialPositionUsesFirstTicCoordinatesAndCallerPivot()
    {
        var host = new Host { Weapon = new Layer { X = 8, Y = 16, FirstTic = true, Caller = new object() } };
        SpatialPosition result = GetWeaponPosition3D(host, 0.5);
        Assert.Equal(BobMode.Spatial, host.Mode);
        Assert.Equal(new Vector2(8, 16), result.Offset);
        Assert.Equal(new Vector3(0.25f, 2, 3), result.Translation);
        Assert.Equal(new Vector3(4, 5, 6), result.Rotation);
        Assert.Equal(new Vector3(7, 8, 9), result.Pivot);
        Assert.True(host.Weapon.FirstTic);
        host.Weapon = null;
        Assert.Equal(Vector3.Zero, GetWeaponPosition3D(host, 0.5).Pivot);
    }

    [Fact]
    public void FlatBobResetsFirstTicAndAddsMirroredBobAndWeaponOffset()
    {
        var layer = new Layer
        {
            Id = 2, FirstTic = true, InterpolateTic = true, X = 8, Y = 10,
            Flags = LayerFlags.Mirror | LayerFlags.AddBob | LayerFlags.AddWeapon,
            Vertices = [new(2, 3)]
        };
        Assert.Equal(new Vector2(11, 22), BobWeapon2D(new(null, new(5, 7), new(2, 5)), layer, 0.25));
        Assert.False(layer.FirstTic);
        Assert.False(layer.InterpolateTic);
        Assert.Equal(layer.Vertices, layer.PreviousVertices);
        Assert.NotSame(layer.Vertices, layer.PreviousVertices);
    }

    [Fact]
    public void SpatialBobMirrorsEachTransformAndSkipsOwnWeaponOffset()
    {
        var weapon = new SpatialPosition(null, new(10, 20), new(1, 2, 3), new(4, 5, 6), new(7, 8, 9));
        var layer = new Layer { Id = 1, X = 8, Y = 12, Flags = LayerFlags.AddWeapon | LayerFlags.AddBob | LayerFlags.Mirror };
        Assert.Equal(new SpatialBob(new(4, 6), new(-1, 2, 3), new(-4, 5, 6), new(-7, 8, 9)),
            BobWeapon3D(weapon, layer, 0.5));
        Assert.Equal(new SpatialBob(new(10, 20), default, default, default),
            BobWeapon3D(weapon, new Layer { Id = 2, Flags = LayerFlags.AddWeapon }, 0.5));
    }

    private sealed class Host : IHost
    {
        public BobMode Mode { get; private set; }
        public Layer? Weapon { get; set; }
        public TextureBrightness? Brightness { get; set; }
        public void SetBobMode(BobMode mode) => Mode = mode;
        public double ModifyFraction(double fraction) => fraction / 2;
        public double ModifyLayerFraction(Layer layer, double fraction) => fraction + 0.25;
        public Vector2 InterpolateFlatBob(double fraction) => new((float)fraction, 3);
        public (Vector3 Translation, Vector3 Rotation) InterpolateSpatialBob(double fraction) =>
            (new((float)fraction, 2, 3), new(4, 5, 6));
        public Layer? FindWeaponLayer() => Weapon;
        public Vector3? GetWeaponBobPivot(object caller) => new Vector3(7, 8, 9);
        public TextureBrightness? FindFrameBrightness(int sprite, int frame) => Brightness;
    }
}
