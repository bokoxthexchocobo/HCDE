using Dynamic = HCDE.Client.VmSwDynamicColormap1476Slice;
using Setup = HCDE.Client.VmSwColormapSetup1477Slice;

namespace HCDE.Client.Tests;

public class VmSwColormapSetup1477SliceTests
{
    private const int MapLength = Dynamic.PaletteSize * Dynamic.ShadeCount;

    [Fact]
    public void FixedLightsRequiresARareColorThatSurvivesEveryShade()
    {
        var rows = new byte[MapLength];
        for (var row = 0; row < Dynamic.ShadeCount; row++)
        {
            rows.AsSpan(row * 256, 256).Fill((byte)row);
            rows[row * 256 + 91] = 200;
        }
        Assert.True(Setup.HasFixedLights(rows));
        rows[91] = 0;
        Assert.False(Setup.HasFixedLights(rows));

        var allOneColor = new byte[MapLength];
        Assert.True(Setup.HasFixedLights(allOneColor));
    }

    [Fact]
    public void InitializeRemapsDefaultAndBoomRowsAndKeepsAnIndependentFullbrightCopy()
    {
        var resources = new MemoryResources();
        resources.Global["COLORMAP"] = 1;
        resources.Namespaced["new-map"] = 2;
        resources.Lumps[1] = Rows(extraRow: false, first: 11, second: 3);
        resources.Lumps[2] = Rows(extraRow: false, first: 29, second: 7);
        resources.Lumps[3] = Rows(extraRow: true, first: 11, second: 4);
        resources.Lumps[4] = Rows(extraRow: false, first: 99, second: 99);
        var remap = Identity();
        (remap[0], remap[9]) = (remap[9], remap[0]);
        (remap[1], remap[2]) = (remap[2], remap[1]);
        var lighting = NewLighting();
        var setup = new Setup(resources, lighting, remap, [new("", -1), new("FOG", 3), new("SHORT", 4)]);
        var special = new ReadOnlyMemory<byte>(new byte[] { 12 });
        setup.Initialize([special]);
        Assert.DoesNotContain(4, resources.OpenedLumps);

        var normal = lighting.Normal.Current.Maps!.Value.Span;
        Assert.Equal(3, normal[2]);
        Assert.Equal(11, normal[9]);
        Assert.Equal(0, normal[MapLength]);
        Assert.Equal(4, normal[MapLength + 2]);
        Assert.Equal(11, normal[MapLength + 9]);
        Assert.Equal(0, normal[2 * MapLength + 2]);
        Assert.Equal(special, Assert.Single(setup.SpecialColormaps));

        setup.SetDefaultColormap("new-map");
        Assert.Equal(7, lighting.Normal.Current.Maps!.Value.Span[2]);
        Assert.Equal(4, lighting.Normal.Current.Maps!.Value.Span[MapLength + 2]);
        Assert.Equal(3, setup.FullNormal.Maps!.Value.Span[2]);

        var cached = lighting.GetSpecialLights(0x00123456, 0, 0);
        setup.Deinitialize();
        Assert.Null(lighting.Normal.Current.Maps);
        Assert.Null(setup.FullNormal.Maps);
        Assert.Empty(setup.SpecialColormaps);
        Assert.NotSame(cached, lighting.GetSpecialLights(0x00123456, 0, 0));
    }

    [Fact]
    public void BuildPaletteForcesGenerationAndFailedReplacementKeepsThePreviousTable()
    {
        var resources = new MemoryResources { HasBuildPalette = true };
        resources.Namespaced["COLORMAP"] = 1;
        resources.Lumps[1] = Rows(false, 100, 100);
        var lighting = NewLighting();
        var setup = new Setup(resources, lighting, Identity(), [new("", -1)]);
        setup.Initialize([]);
        Assert.Equal(1, resources.Generated);
        Assert.Equal(31, lighting.Normal.Current.Maps!.Value.Span[0]);

        resources.HasBuildPalette = false;
        resources.Namespaced["truncated"] = 2;
        resources.Lumps[2] = new byte[8];
        var previous = lighting.Normal.Current;
        Assert.Throws<InvalidDataException>(() => setup.SetDefaultColormap("truncated"));
        Assert.Same(previous, lighting.Normal.Current);
    }

    private static Dynamic NewLighting() => new(new uint[256], (_, _, _) => 31);

    private static byte[] Identity() => Enumerable.Range(0, 256).Select(index => (byte)index).ToArray();

    private static byte[] Rows(bool extraRow, byte first, byte second)
    {
        var rows = new byte[MapLength + (extraRow ? 256 : 0)];
        for (var row = 0; row < Dynamic.ShadeCount; row++)
        {
            rows[row * 256] = first;
            rows[row * 256 + 1] = second;
        }
        return rows;
    }

    private sealed class MemoryResources : Setup.Resources
    {
        public Dictionary<string, int> Namespaced { get; } = [];
        public Dictionary<string, int> Global { get; } = [];
        public Dictionary<int, byte[]> Lumps { get; } = [];
        public bool HasBuildPalette { get; set; }
        public int Generated { get; private set; }
        public int FindColormap(string fullName) => Namespaced.GetValueOrDefault(fullName, -1);
        public int FindGlobal(string name) => Global.GetValueOrDefault(name, -1);
        public bool HasFullName(string name) => name == "palette.dat" && HasBuildPalette;
        public List<int> OpenedLumps { get; } = [];
        public int GetLumpLength(int index) => Lumps[index].Length;
        public ReadOnlyMemory<byte> ReadLump(int index)
        {
            OpenedLumps.Add(index);
            return Lumps[index];
        }
        public void NotifyGeneratedColormap() => Generated++;
    }
}
