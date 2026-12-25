using Maps = HCDE.Client.VmSwDynamicColormap1476Slice;

namespace HCDE.Client.Tests;

public class VmSwDynamicColormap1476SliceTests
{
    [Fact]
    public async Task ConcurrentLookupsPublishOneCompleteEntryAndFreeUnlinksIt()
    {
        var cache = new Maps(new uint[256], (red, green, blue) => 17);
        var tasks = Enumerable.Range(0, 16).Select(_ => Task.Run(() => cache.GetSpecialLights(0x00ffffff, 0, 0)));
        var entries = await Task.WhenAll(tasks);
        Assert.All(entries, entry => Assert.Same(entries[0], entry));
        Assert.All(entries[0].Current.Maps!.Value.ToArray(), value => Assert.Equal(17, value));
        Assert.Same(cache.Normal, cache.GetSpecialLights(0xffffffff, 0xff000000, 0));
        cache.FreeSpecialLights();
        Assert.NotSame(entries[0], cache.GetSpecialLights(0x00ffffff, 0, 0));
    }

    [Fact]
    public void BuildsDesaturatedFadedColoredRowsWithNativeIntegerRounding()
    {
        var palette = new uint[256];
        palette[0] = 0x00ff0000;
        var observed = new List<(int Red, int Green, int Blue)>();
        var cache = new Maps(palette, (r, g, b) =>
        {
            observed.Add((r, g, b));
            return (byte)r;
        });
        var entry = cache.GetSpecialLights(0x0080ffff, 0x00204060, -255);
        Assert.Equal((38, 76, 76), observed[0]);
        Assert.Equal((37, 75, 76), observed[256]);
        Assert.Equal((16, 64, 95), observed[31 * 256]);
        Assert.Equal(38, entry.Current.Maps!.Value.Span[0]);
        Assert.Equal(16, entry.Current.Maps!.Value.Span[31 * 256]);
    }

    [Fact]
    public void ChangesUseNativeClampingAndRebuildOnlyAllocatedOrMissingTables()
    {
        var picks = 0;
        var cache = new Maps(new uint[256], (red, green, blue) =>
        {
            picks++;
            return (byte)red;
        });
        cache.Normal.ChangeColor(0x00ffffff, 500);
        cache.Normal.ChangeFade(0x00ff0000);
        cache.Normal.BuildLights();
        Assert.Equal(255, cache.Normal.Current.Desaturation);
        Assert.Null(cache.Normal.Current.Maps);
        Assert.Equal(0, picks);

        cache.RebuildAllLights();
        Assert.Equal(8192, picks);
        Assert.Equal(247, cache.Normal.Current.Maps!.Value.Span[31 * 256]);
        cache.RebuildAllLights();
        cache.Normal.ChangeFade(0x00ff0000);
        Assert.Equal(8192, picks);

        cache.Normal.ChangeColorFade(0x0000ffff, 0x00ff0000);
        Assert.Equal(255, cache.Normal.Current.Desaturation);
        Assert.Equal(16384, picks);
        Assert.Equal(0, cache.Normal.Current.Maps!.Value.Span[31 * 256]);
        Assert.Same(cache.Normal, cache.GetSpecialLights(0x0000ffff, 0x00ff0000, 255));
    }
}
