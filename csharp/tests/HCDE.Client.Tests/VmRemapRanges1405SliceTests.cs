using static HCDE.Client.VmRemapRanges1405Slice;
using RemapTable = HCDE.Client.VmTranslationTables1402Slice.RemapTable;

namespace HCDE.Client.Tests;

public class VmRemapRanges1405SliceTests
{
    [Fact]
    public void IndexHalfStepsRoundUpAndEmptyImportsKeepNativeReturnRules()
    {
        var palette = Palette();
        var mapping = Mapping();
        var messages = new List<string>();
        var operations = new VmRemapRanges1405Slice(palette, mapping, (_, _, _) => throw new InvalidOperationException("Unexpected match"), messages.Add);
        var table = Identity(palette);
        var sourceColor = palette[28];
        palette[28] = 0;
        mapping[2] = 0;
        Assert.True(operations.AddIndexRange(table, 1, 3, 20, 21));
        Assert.Equal(28, table.Remap[9]);
        Assert.Equal(sourceColor | 0xff000000u, table.Palette[9]);
        var before = table.Palette.ToArray();
        Assert.True(operations.AddColors(table, 1, 0, []));
        Assert.False(operations.AddColors(table, 0, 0, []));
        Assert.Contains("-1", Assert.Single(messages));
        Assert.Equal(before, table.Palette);
    }

    private static uint[] Palette(int mode = 0) => Enumerable.Range(0, 256).Select(i => mode == 1 ? 0x42ffffffu
        : 0x12000000u | (uint)((i * 47 & 255) << 16 | (i * 71 & 255) << 8 | (i * 113 & 255))).ToArray();
    private static byte[] Mapping() => Enumerable.Range(0, 256).Select(i => (byte)((i + 7) & 255)).ToArray();
    private static RemapTable Identity(uint[] palette)
    {
        var table = new RemapTable();
        for (var i = 0; i < 256; i++)
        {
            table.Remap[i] = (byte)i;
            table.Palette[i] = i == 0 ? palette[i] : palette[i] | 0xff000000u;
        }
        return table;
    }

    [Fact]
    public void Operations_MatchAll84ExtractedNativeTablesAndReturnValues()
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "remap-ranges1405-native.bin"));
        using var reader = new BinaryReader(stream);
        (int Start, int End)[] ranges = [(0, 255), (255, 0), (1, 1), (12, 17), (17, 12), (-1, 12), (10, 256)];
        var bytes = Enumerable.Range(0, 768).Select(i => (byte)(i * 29 & 255)).ToArray();
        for (var mode = 0; mode < 2; mode++)
        {
            var palette = Palette(mode);
            var messages = new List<string>();
            var operations = new VmRemapRanges1405Slice(palette, Mapping(), (r, g, b) => (r * 3 + g * 5 + b * 7) & 255, messages.Add);
            for (var operation = 0; operation < 6; operation++)
            foreach (var (start, end) in ranges)
            {
                var table = Identity(palette);
                var success = operation switch
                {
                    0 => operations.AddIndexRange(table, start, end, 20, 200),
                    1 => operations.AddColorRange(table, start, end, new(-10, 256, 511), new(250, 1, 3)),
                    2 => operations.AddDesaturation(table, start, end, new(-1, 0.25, 3), new(1.25, 1, 0)),
                    3 => operations.AddColourisation(table, start, end, new(-10, 256, 511)),
                    4 => operations.AddTint(table, start, end, new(-10, 256, 511), mode == 1 ? 130 : -30),
                    _ => operations.AddColors(table, start, end - start + 1, bytes, 9)
                };
                Assert.Equal(reader.ReadByte() != 0, success);
                for (var i = 0; i < 256; i++)
                {
                    Assert.Equal(reader.ReadByte(), table.Remap[i]);
                    Assert.Equal(reader.ReadUInt32(), table.Palette[i]);
                }
            }
            Assert.NotEmpty(messages);
        }
        Assert.Equal(stream.Length, stream.Position);
    }

    [Fact]
    public void IndexValidation_ReportsEveryInvalidArgumentWithoutMutatingTable()
    {
        var messages = new List<string>();
        var operations = new VmRemapRanges1405Slice(Palette(), Mapping(), (_, _, _) => throw new InvalidOperationException("Matcher must not run"), messages.Add);
        var table = Identity(Palette());
        var expected = table.Palette.ToArray();
        Assert.False(operations.AddIndexRange(table, -1, 256, 300, -3));
        Assert.Equal(new[] { -1, 256, 300, -3 }.Select(index => $"Palette index {index} is out of range [0..255]\n"), messages);
        Assert.Equal(expected, table.Palette);
    }

    [Fact]
    public void SingleIndexRangeUsesFirstTargetAndTintPreservesExclusiveEnd()
    {
        var operations = new VmRemapRanges1405Slice(Palette(), Mapping(), (_, _, _) => 2, _ => { });
        var table = Identity(Palette());
        Assert.True(operations.AddIndexRange(table, 1, 1, 20, 200));
        Assert.Equal(27, table.Remap[8]);
        var last = table.Palette[9];
        Assert.True(operations.AddTint(table, 1, 2, new(255, 0, 0), 100));
        Assert.Equal(0xffff0000u, table.Palette[8]);
        Assert.Equal(last, table.Palette[9]);
        Assert.True(operations.AddColourisation(table, 2, 1, new(255, 0, 0)));
        Assert.Equal(last, table.Palette[9]);
    }

    [Fact]
    public void AddColors_UsesMappedDestinationTransparencyAndChecksInputLength()
    {
        var mapping = Mapping();
        mapping[0] = 9;
        mapping[1] = 4;
        mapping[2] = 0;
        var operations = new VmRemapRanges1405Slice(Palette(), mapping, (_, _, _) => 3, _ => { });
        var table = Identity(Palette());
        Assert.True(operations.AddColors(table, 0, 3, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, 9));
        Assert.Equal(0x00010203u, table.Palette[9]);
        Assert.Equal(0xff040506u, table.Palette[4]);
        Assert.Equal(0xff070809u, table.Palette[0]);
        var before = table.Palette.ToArray();
        Assert.Throws<ArgumentException>(() => operations.AddColors(table, 0, 3, new byte[8]));
        Assert.Equal(before, table.Palette);
    }

    [Fact]
    public void Operations_RespectNativeMatcherWriteOrderAndRejectNonfiniteFactors()
    {
        var table = Identity(Palette());
        var original = table.Palette[8];
        var sawOld = false;
        var operations = new VmRemapRanges1405Slice(Palette(), Mapping(), (_, _, _) =>
        {
            sawOld = table.Palette[8] == original;
            return 2;
        }, _ => { });
        operations.AddDesaturation(table, 1, 1, new(0, 0, 0), new(1, 1, 1));
        Assert.True(sawOld);
        original = table.Palette[8];
        operations.AddColorRange(table, 1, 1, new(255, 0, 0), new(0, 0, 0));
        Assert.False(sawOld);
        Assert.Throws<ArgumentOutOfRangeException>(() => operations.AddDesaturation(table, 1, 1, new(double.NaN, 0, 0), new(1, 1, 1)));
    }

    [Fact]
    public void RegistryPaletteDispatchCanBindToRealAddColorsOperation()
    {
        var palette = Palette();
        var operations = new VmRemapRanges1405Slice(palette, Mapping(), (_, _, _) => 3, _ => { });
        var player = new VmPlayerTranslation1403Slice(palette, Mapping(), (_, _, _) => 3);
        RemapTable? stored = null;
        var registry = new VmTranslationRegistry1404Slice(1, palette, player, new()
        {
            Get = _ => throw new InvalidOperationException("Unexpected base"),
            Update = (_, _) => throw new InvalidOperationException("Unexpected player update"),
            Store = (slot, table) => { stored = table.Colors; return slot << 16; },
            ClearSlot = _ => stored = null,
            GetPlayerColor = _ => throw new InvalidOperationException("Unexpected player"),
            ResolvePalette = _ => new(1, System.Text.Encoding.ASCII.GetBytes("JASC-PAL\n0100\n1\n1 2 3\n"), "palette"),
            AddColors = (table, start, count, bytes) => Assert.True(operations.AddColors(table.Colors, start, count, bytes)),
            AddRange = (_, _) => throw new InvalidOperationException("Unexpected range"),
            MatchColor = (_, _, _) => 3,
            Diagnostic = message => throw new InvalidOperationException(message)
        });
        registry.ParseTrnslate([new("script", "amber=\"palette\",2")]);
        Assert.NotNull(stored);
        Assert.Equal(0xff010203u, stored.Palette[9]);
        Assert.Equal(3, stored.Remap[9]);
    }
}
