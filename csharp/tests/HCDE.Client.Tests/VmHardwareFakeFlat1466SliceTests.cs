using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;

namespace HCDE.Client.Tests;

public class VmHardwareFakeFlat1466SliceTests
{
    private const int Sky = 99;

    private static Fake.Surface Surface(bool ceiling, int height, int texture, int buffer, double pipeline) =>
        new(new(new(0, 0, ceiling ? -1 : 1), ceiling ? height : -height), texture, height,
            new(texture, 0, 0, 1, 1, 0, 0), texture, (uint)texture, texture, buffer, [pipeline, pipeline + 1, 999]);

    private static Fake.Sector Sector(int id, int low, int high, int floor, int ceiling) =>
        new(id, Surface(false, low, floor, 10, low), Surface(true, high, ceiling, 11, high), 12, 13,
            id * 10, new((uint)id, (uint)id + 1, 1, 2, 3), [(uint)id + 2]);

    [Fact]
    public void BelowWaterUsesTheControlFloorAsCeilingAndKeepsNativeGeometryBindings()
    {
        var control = Sector(2, 32, 96, 20, Sky);
        var source = Sector(1, 0, 128, 10, 11) with { HeightSector = control };
        var resolver = new Fake(Sky, 2);
        var result = resolver.GetSector(source, Fake.Area.Below, useLocalCopy: true);
        Assert.Equal(20, result.Floor.Texture);
        Assert.Equal(20, result.Ceiling.Texture);
        Assert.Equal(32d, result.Ceiling.Plane.HeightAt(default));
        Assert.Equal(-1d, result.Ceiling.Plane.Normal.Z);
        Assert.Equal(control.Floor.Transform, result.Ceiling.Transform);
        Assert.Equal(source.Floor.Portal, result.Floor.Portal);
        Assert.Equal(0, result.Ceiling.Portal);
        Assert.Equal(10, result.Floor.IndexBuffer);
        Assert.Equal(12, result.Ceiling.IndexBuffer);
        Assert.Equal(new double[] { 32, 33, 999 }, result.Ceiling.PipelineHeights);
        Assert.Equal(control.Light, result.Light);
        Assert.Equal(control.Colormap, result.Colormap);
        Assert.Equal(control.Ceiling.Flags, result.Ceiling.Flags);
    }

    [Fact]
    public void AboveWaterKeepsSurfaceLightingWhenFakeLightIsDisabled()
    {
        var control = Sector(2, 32, 96, 20, 21) with { NoFakeLight = true };
        var source = Sector(1, 0, 128, 10, 11) with { HeightSector = control };
        var result = new Fake(Sky, 2).GetSector(source, Fake.Area.Above);
        Assert.Equal(96d, result.Floor.Plane.HeightAt(default));
        Assert.Equal(128d, result.Ceiling.Plane.HeightAt(default));
        Assert.Equal(new double[] { 128, 129, 999 }, result.Floor.PipelineHeights);
        Assert.Equal(new double[] { 96, 97, 999 }, result.Ceiling.PipelineHeights);
        Assert.Equal(13, result.Floor.IndexBuffer);
        Assert.Equal((20, 21), (result.Floor.Texture, result.Ceiling.Texture));
        Assert.Equal(source.Light, result.Light);
        Assert.Equal(source.Floor.Light, result.Floor.Light);
        Assert.Equal(control.Colormap, result.Colormap);
    }

    [Fact]
    public void ClippedFloorOnlyTransfersRequireAValidPlaneAndDowngradeAboveWater()
    {
        var control = Sector(2, 32, 96, 20, 21) with { ClipFakePlanes = true, FakeFloorOnly = true };
        var source = Sector(1, 0, 128, 10, 11) with { HeightSector = control };
        var resolver = new Fake(Sky, 2);
        var normal = resolver.GetSector(source, Fake.Area.Above, useLocalCopy: true);
        Assert.Equal(32d, normal.Floor.Plane.HeightAt(default));
        Assert.Equal(20, normal.Floor.Texture);
        Assert.Same(source.Ceiling, normal.Ceiling);
        Assert.Equal(source.Colormap, normal.Colormap);

        var rejected = source with { HeightSector = control with { Floor = Surface(false, -16, 20, 10, -16) } };
        Assert.Same(rejected, resolver.GetSector(rejected, Fake.Area.Normal, useLocalCopy: true));
        var below = resolver.GetSector(rejected, Fake.Area.Below, useLocalCopy: true);
        Assert.Equal(rejected.Floor.Plane, below.Floor.Plane);
        Assert.Equal(control.Colormap, below.Colormap);
    }

    [Fact]
    public void CachedTransferColorsDoNotAliasTheControlSector()
    {
        uint[] colors = [0xff112233];
        var control = Sector(2, 32, 96, 20, 21) with { SpecialColors = colors };
        var source = Sector(1, 0, 128, 10, 11) with { HeightSector = control };
        var resolver = new Fake(Sky, 2);
        var result = resolver.GetSector(source, Fake.Area.Below);
        colors[0] = 0xffabcdef;
        Assert.Equal(0xff112233u, Assert.Single(result.SpecialColors));
        Assert.Same(result, resolver.GetSector(source, Fake.Area.Below));
        resolver.Clear();
        Assert.Equal(0xffabcdefu, Assert.Single(resolver.GetSector(source, Fake.Area.Below).SpecialColors));
    }

    [Fact]
    public void OverlappingBackSectorReusesItsCopyUntilTheCacheClears()
    {
        var source = Sector(1, 32, 16, 10, 11) with { Overlapping = true };
        var resolver = new Fake(Sky, 2);
        Assert.Same(source, resolver.GetSector(source, Fake.Area.Normal));
        var back = resolver.GetSector(source, Fake.Area.Normal, back: true);
        Assert.Equal(16d, back.Floor.Plane.HeightAt(default));
        Assert.Equal(16d, back.Floor.TextureZ);
        Assert.Equal(0, back.Floor.Portal);
        Assert.Equal(0, back.Ceiling.Portal);
        Assert.Same(back, resolver.GetSector(source, Fake.Area.Normal, back: true, useLocalCopy: true));
        resolver.Clear();
        Assert.NotSame(back, resolver.GetSector(source, Fake.Area.Normal, back: true, useLocalCopy: true));
    }
}
