using Flat = HCDE.Client.VmSwFakeFlat1497Slice;
using Hardware = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;

namespace HCDE.Client.Tests;

public class VmSwFakeFlat1497SliceTests
{
    [Fact]
    public void VisibleWaterWindowLatchesUnderwaterAndTransfersTexturesAndLights()
    {
        var renderer = new Flat(99);
        var control = Sector(8, 32, 10, 11, 72);
        var source = Sector(0, 64, 1, 2, 144) with { HeightSector = control };
        var viewer = Sector(0, 64, 1, 2, 144);
        var window = new Flat.Window(default, new(1, 1, 0), 7, 8, false, 0, 2,
            new short[] { 4, 5 }, new short[] { 4, 8 });

        var hidden = renderer.FakeFlat(source, viewer, new(0, 0, 16), window with { Stop = 1 });
        Assert.Equal(Flat.WaterSide.Center, hidden.Side);
        Assert.False(renderer.FakingUnderwater);

        var visible = renderer.FakeFlat(source, viewer, new(0, 0, 16), window);
        Assert.True(renderer.FakingUnderwater);
        Assert.Equal(Flat.WaterSide.BelowFloor, visible.Side);
        Assert.Equal((10, 11, 72, 73, 74), (visible.Sector.Floor.Texture, visible.Sector.Ceiling.Texture,
            visible.Sector.Light, visible.FloorLight, visible.CeilingLight));
        Assert.Equal(8 - 1.0 / 65536, visible.Sector.Ceiling.Plane.HeightAt(default));
        Assert.Equal(Flat.WaterSide.BelowFloor, renderer.FakeFlat(source, viewer, new(0, 0, 16), null).Side);
    }

    [Fact]
    public void AboveCeilingUsesFlippedControlPlaneAndPreservesLightWhenRequested()
    {
        var renderer = new Flat(99);
        var control = Sector(8, 32, 99, 11, 72) with { NoFakeLight = true };
        var source = Sector(0, 64, 1, 2, 144) with { HeightSector = control };
        var result = renderer.FakeFlat(source, source, new Point(0, 0, 40), null);
        Assert.Equal(Flat.WaterSide.AboveCeiling, result.Side);
        Assert.Equal(32 + 1.0 / 65536, result.Sector.Floor.Plane.HeightAt(default));
        Assert.Equal(32, result.Sector.Ceiling.Plane.HeightAt(default));
        Assert.Equal((11, 11, 144, 145, 146), (result.Sector.Floor.Texture, result.Sector.Ceiling.Texture,
            result.Sector.Light, result.FloorLight, result.CeilingLight));
        Assert.Equal(control.Colormap, result.Sector.Colormap);
    }

    [Fact]
    public void RejectedClippedFloorOnlyPlaneKeepsGeometryAndTransfersUnderwaterColor()
    {
        var renderer = new Flat(99);
        var control = Sector(-8, 32, 10, 11, 72) with { ClipFakePlanes = true, FakeFloorOnly = true };
        var source = Sector(0, 64, 1, 2, 144) with { HeightSector = control };
        Assert.Same(source, renderer.FakeFlat(source, source, new(0, 0, 16), null).Sector);
        var result = renderer.FakeFlat(source, source, new(0, 0, -10), null);
        Assert.Equal(Flat.WaterSide.BelowFloor, result.Side);
        Assert.Equal(source.Floor, result.Sector.Floor);
        Assert.Equal(source.Ceiling, result.Sector.Ceiling);
        Assert.Equal(control.Colormap, result.Sector.Colormap);
        Assert.Equal((73, 74), (result.FloorLight, result.CeilingLight));
    }

    private static Hardware.Sector Sector(double floor, double ceiling, int floorTexture, int ceilingTexture, int light)
        => new(light, new(new(new(0, 0, 1), -floor), floorTexture, floor, default, light + 1, 0, 0, 0, []),
            new(new(new(0, 0, -1), ceiling), ceilingTexture, ceiling, default, light + 2, 0, 0, 0, []),
            0, 0, light, new((uint)light, 0, 0, 0, 0), []);
}
