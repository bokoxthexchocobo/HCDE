using static HCDE.Client.VmPaletteContainer1407Slice;
using PlayerTable = HCDE.Client.VmPlayerTranslation1403Slice.PlayerTable;

namespace HCDE.Client.Tests;

public class VmPaletteContainer1407SliceTests
{
    private sealed class Matcher(bool deterministic = false) : IColorMatcher
    {
        public uint[] Palette = [];
        public byte[]? Map;
        public int Configurations;
        public void SetPalette(uint[] colors) { Palette = colors; Configurations++; }
        public void SetIndexMap(byte[]? indices) => Map = indices;
        public int Pick(int r, int g, int b) => deterministic ? (r * 3 + g * 5 + b * 7) & 255
            : VmPaletteBestColor.BestColor(Palette, r, g, b, 0, 256, Map.AsSpan());
    }
    private static byte[] Rgb() => Enumerable.Range(0, 768).Select(i => (byte)(i / 3)).ToArray();
    private static byte[] Ice() => Enumerable.Range(0, 48).Select(i => (byte)((i / 3 * 17 + i % 3 * 23) & 255)).ToArray();
    private static VmPaletteContainer1407Slice Create(Matcher? matcher = null)
    {
        var container = new VmPaletteContainer1407Slice(matcher ?? new(), Ice());
        container.Init(12);
        container.SetPalette(Rgb(), 0);
        return container;
    }
    private static Entry Colored(uint color = 0xff123456)
    {
        var entry = new Entry();
        for (var i = 0; i < 256; i++) { entry.Colors.Remap[i] = (byte)i; entry.Colors.Palette[i] = color; }
        return entry;
    }

    [Fact]
    public void SetPalette_MatchesFiveNativeDerivedMapCases() => CompareNativeMaps(false);

    [Fact]
    public void SetPalette_ChromaticMapsMatchNativeLuminanceWeights() => CompareNativeMaps(true);

    private static void CompareNativeMaps(bool chromatic)
    {
        var filename = chromatic ? "palette-container1407-chromatic-native.bin" : "palette-container1407-native.bin";
        using var reader = new BinaryReader(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", filename)));
        var container = Create(new Matcher(true));
        var colors = chromatic ? Enumerable.Range(0, 768).Select(i => (byte)(i / 3 * (i % 3 == 0 ? 47 : i % 3 == 1 ? 71 : 113) & 255)).ToArray() : Rgb();
        foreach (var transparent in new[] { -1, 0, 17, 255, 256 })
        {
            container.SetPalette(colors, transparent);
            Assert.Equal(reader.ReadInt32(), container.WhiteIndex);
            Assert.Equal(reader.ReadInt32(), container.BlackIndex);
            for (var i = 0; i < 256; i++)
            {
                Assert.Equal(reader.ReadUInt32(), container.RawColors[i]);
                Assert.Equal(reader.ReadUInt32(), container.BaseColors[i]);
            }
            Assert.Equal(reader.ReadBytes(256), container.Remap);
            Assert.Equal(reader.ReadBytes(256), container.GrayMap);
            foreach (var table in new[] { container.GrayRamp, container.GrayscaleMap, container.IceMap, container.Unique[0] })
                for (var i = 0; i < 256; i++)
                {
                    Assert.Equal(reader.ReadByte(), table.Colors.Remap[i]);
                    Assert.Equal(reader.ReadUInt32(), table.Colors.Palette[i]);
                }
            if (!chromatic) Assert.Equal(254, container.WhiteIndex); // Native search excludes entry 255.
            Assert.True(container.Unique[0].Inactive);
            Assert.Equal(VmNativeCrc32.Calc(System.Runtime.InteropServices.MemoryMarshal.AsBytes(container.Unique[0].Colors.Palette.AsSpan())),
                container.Unique[0].Checksum);
        }
        Assert.Equal(reader.BaseStream.Length, reader.BaseStream.Position);
    }

    [Fact]
    public void Init_ConfiguresMatcherClonesIndexMapAndClearReleasesOwnedRegistries()
    {
        var matcher = new Matcher();
        var container = Create(matcher);
        var map = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        container.HasGlobalBrightmap = true;
        container.Init(0, map);
        Assert.False(container.HasGlobalBrightmap);
        Assert.Single(container.Unique);
        Assert.Equal(1, container.NumTranslations(0));
        Assert.Same(container.BaseColors, matcher.Palette);
        map[1] = 99;
        Assert.Equal(1, matcher.Map![1]);
        Assert.Equal(2, matcher.Configurations);
        container.Clear();
        Assert.Empty(container.Unique);
        Assert.Throws<InvalidOperationException>(() => container.SetPalette(Rgb()));
        container.Init(12);
        container.SetPalette(Rgb());
        Assert.NotEmpty(container.Unique);
    }

    [Fact]
    public void AddRemap_CopiesInputsAndDeduplicatesByPaletteCountAndInactiveNotRemap()
    {
        var container = Create();
        var input = Colored();
        var stored = container.AddRemap(input);
        var same = Colored();
        same.Colors.Remap[1] = 99;
        Assert.Same(stored, container.AddRemap(same));
        Assert.NotSame(input, stored);
        input.Colors.Palette[0] = 0;
        Assert.Equal(0xff123456u, stored.Colors.Palette[0]);
        same.Inactive = true;
        Assert.NotSame(stored, container.AddRemap(same));
        var shortFirst = Colored(); shortFirst.NumEntries = 4;
        var shortSecond = Colored(); shortSecond.NumEntries = 4; shortSecond.Colors.Palette[200] ^= 1;
        Assert.NotSame(container.AddRemap(shortFirst), container.AddRemap(shortSecond)); // Full-array CRC, as native.
        Assert.Throws<NotSupportedException>(() => shortFirst.ToPlayerTable());
        Assert.Same(container.Unique[0], container.AddRemap(null));
    }

    [Fact]
    public void StoreUpdateCopyAndLookupPreserveNativeSlotAndAliasRules()
    {
        var container = Create();
        var first = Colored();
        var id = container.StoreTranslation(10, first);
        var inactive = Colored(); inactive.Inactive = true;
        Assert.Equal(id, container.StoreTranslation(10, inactive)); // Store equality ignores inactive; pool equality does not.
        var alias = container.TranslationToTable(id);
        var count = container.Unique.Count;
        container.CopyTranslation((2 << 16) | 5, id);
        Assert.Same(alias, container.TranslationToTable((2 << 16) | 5));
        Assert.Equal(count, container.Unique.Count);
        Assert.Null(container.TranslationToTable((2 << 16) | 3));
        container.UpdateTranslation((2 << 16) | 3, Colored(0xff654321));
        Assert.Equal(0xff654321u, container.TranslationToTable((2 << 16) | 3)!.Colors.Palette[0]);
        Assert.Same(container.Unique[0], container.TranslationToTable(-1));
        Assert.Null(container.TranslationToTable(1 << 30));
        container.CopyTranslation((2 << 16) | 6, 1 << 30);
        Assert.Null(container.TranslationToTable((2 << 16) | 6));
        container.ClearTranslationSlot(10);
        Assert.Equal(0, container.NumTranslations(10));
        Assert.True(container.Unique.Count >= count);
    }

    [Fact]
    public void StoreLimitStillAllowsDuplicatesAndLowLevelAddGuardsIndexOverflow()
    {
        var container = Create();
        container.AddTranslation(10, Enumerable.Repeat<Entry?>(null, 65535).ToArray());
        Assert.Equal(10 << 16, container.StoreTranslation(10, container.Unique[0]));
        Assert.Throws<InvalidOperationException>(() => container.StoreTranslation(10, Colored()));
        Assert.Equal((10 << 16) | 65535, container.AddTranslation(10, (Entry?)null));
        Assert.Throws<InvalidOperationException>(() => container.AddTranslation(10, (Entry?)null));
    }

    [Fact]
    public void RegistryCanUseTheRealContainerForStorageUpdatesAndInheritance()
    {
        var matcher = new Matcher();
        var container = Create(matcher);
        var initialized = new VmTranslationTables1402Slice(container.BaseColors, container.IceMap.Colors, matcher.Pick);
        initialized.Initialize(1);
        foreach (var slot in new[] { 1, 2, 3, 6, 9 })
            foreach (var colors in initialized.GetTranslations(slot))
            {
                var entry = new Entry(); colors.Remap.CopyTo(entry.Colors.Remap, 0); colors.Palette.CopyTo(entry.Colors.Palette, 0);
                container.AddTranslation(slot, entry);
            }
        var operations = new VmRemapRanges1405Slice(container.BaseColors, container.Remap, matcher.Pick, _ => { });
        var parser = new VmRemapParser1406Slice(container.BaseColors, operations);
        var player = new VmPlayerTranslation1403Slice(container.BaseColors, container.Remap, matcher.Pick);
        var registry = new VmTranslationRegistry1404Slice(1, container.BaseColors, player, new()
        {
            Get = id => container.TranslationToTable(id)!.ToPlayerTable(),
            Update = (id, table) => container.UpdateTranslation(id, Entry.FromPlayerTable(table)),
            Store = (slot, table) => container.StoreTranslation(slot, Entry.FromPlayerTable(table)),
            ClearSlot = container.ClearTranslationSlot,
            GetPlayerColor = _ => new(120, 1, 1, new(112, 127, false, "PLAY"), null),
            ResolvePalette = _ => null,
            AddColors = (table, start, count, bytes) => Assert.True(operations.AddColors(table.Colors, start, count, bytes)),
            AddRange = parser.ApplyRegistryRange,
            MatchColor = matcher.Pick,
            Diagnostic = message => throw new InvalidOperationException(message)
        });
        registry.ParseTrnslate([new("script", "amber=\"1:3=20:21\" cobalt:amber=\"4:4=40:40\"")]);
        Assert.Equal(21, container.TranslationToTable(registry.FindCustomTranslation("amber"))!.Colors.Remap[2]);
        Assert.Equal(40, container.TranslationToTable(registry.FindCustomTranslation("cobalt"))!.Colors.Remap[4]);
        registry.BuildPlayerTranslation(7);
        Assert.Equal(0xff3aff3au, container.TranslationToTable((1 << 16) | 7)!.Colors.Palette[112]);
        Assert.Equal(11 << 16, registry.AddTranslation(container.RawColors));
    }
}
