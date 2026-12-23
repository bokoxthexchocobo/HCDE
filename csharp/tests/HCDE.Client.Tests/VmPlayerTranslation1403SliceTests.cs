using static HCDE.Client.VmPlayerTranslation1403Slice;

namespace HCDE.Client.Tests;

public class VmPlayerTranslation1403SliceTests
{
    [Fact]
    public void Create_ReusedMainTableReactivatesAndHexenCopiesPredefinedInactiveState()
    {
        var host = CreateHost();
        var table = new PlayerTable();
        var alt = new PlayerTable();
        var identity = new ColorSet(164, 185, []);
        host.Create(4, 120, 1, 1, identity, new Skin(164, 185, false, "MAGE"), table, alt);
        Assert.True(table.Inactive);
        Assert.True(alt.Inactive);
        Assert.Equal(table.Colors.Remap, alt.Colors.Remap);
        Assert.Equal(table.Colors.Palette, alt.Colors.Palette);
        host.Create(1, 0, 0, 1, null, new Skin(112, 127, false, "PLAY"), table);
        Assert.False(table.Inactive);
        Assert.Equal(0xffffffffu, table.Colors.Palette[112]);
        Assert.NotEqual(table.Colors.Palette[112], alt.Colors.Palette[112]);
    }

    private static uint[] Palette()
    {
        var colors = Enumerable.Range(0, 256).Select(i => (uint)((i * 47 & 255) << 16 | (i * 71 & 255) << 8 | (i * 113 & 255))).ToArray();
        colors[0] = 0x12000000;
        return colors;
    }

    private static byte[] GlobalRemap() => Enumerable.Range(0, 256).Select(i => (byte)((i + 7) & 255)).ToArray();
    private static VmPlayerTranslation1403Slice CreateHost() => new(Palette(), GlobalRemap(), (r, g, b) => (r * 3 + g * 5 + b * 7) & 255);

    private static VmTranslationTables1402Slice.RemapTable Foreign()
    {
        var table = new VmTranslationTables1402Slice.RemapTable();
        for (var i = 0; i < 256; i++)
        {
            table.Remap[i] = (byte)(255 - i);
            table.Palette[i] = 0x44000000u | (uint)((i * 11 & 255) << 16 | (i * 13 & 255) << 8 | (i * 17 & 255));
        }
        return table;
    }

    [Fact]
    public void Create_Matches144ExtractedNativeCasesAcrossAllGameAndColorSetBranches()
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "player-translation1403-native.bin"));
        using var reader = new BinaryReader(stream);
        var host = CreateHost();
        var cases = 0;
        foreach (var game in new[] { 1, 2, 4, 8, 16, 0 })
        for (var mode = 0; mode < 6; mode++)
        for (var fighter = 0; fighter < 2; fighter++)
        for (var foreign = 0; foreign < 2; foreign++)
        {
            byte start = mode == 5 ? (byte)0 : game == 2 ? (byte)225 : game == 4 ? (byte)164 : (byte)112;
            byte end = mode == 5 ? (byte)0 : game == 2 ? (byte)240 : game == 4 ? (byte)185 : (byte)127;
            ColorSet? set = null;
            if (mode is >= 1 and <= 4)
            {
                byte[]? lump = mode is 2 or 3 ? Enumerable.Range(0, mode == 3 ? 255 : 256).Select(i => (byte)(255 - i)).ToArray() : null;
                ColorRange[] extras = mode == 1 ? [new(1, 1, 11, 19), new(10, 13, 30, 20)] : [];
                set = new(mode == 4 ? start : (byte)64, mode == 4 ? end : (byte)32, extras, lump);
            }
            var table = new PlayerTable();
            var alt = new PlayerTable();
            var pillar = new PlayerTable();
            host.Create(game, 137.5f, 0.72f, 0.83f, set, new Skin(start, end, foreign != 0, fighter != 0 ? "PLAY" : "MAGE", Foreign()), table, alt, pillar);
            Compare(table);
            Compare(alt);
            Compare(pillar);
            cases++;
        }
        Assert.Equal(144, cases);
        Assert.Equal(stream.Length, stream.Position);

        void Compare(PlayerTable table)
        {
            Assert.Equal(reader.ReadByte() != 0, table.Inactive);
            for (var i = 0; i < 256; i++)
            {
                Assert.Equal(reader.ReadByte(), table.Colors.Remap[i]);
                Assert.Equal(reader.ReadUInt32(), table.Colors.Palette[i]);
            }
        }
    }

    [Fact]
    public void SetRange_HandlesSingleDescendingAndIdentityBeforeGlobalRemapping()
    {
        var host = CreateHost();
        var table = new PlayerTable();
        Assert.False(host.SetRange(table, 1, 1, 11, 19));
        Assert.Equal(22, table.Colors.Remap[1]);
        Assert.False(host.SetRange(table, 10, 13, 30, 20));
        Assert.Equal(new byte[] { 37, 34, 31, 27 }, table.Colors.Remap.Skip(10).Take(4));
        Assert.True(host.SetRange(table, 10, 13, 10, 13));
        Assert.Equal(17, table.Colors.Remap[10]);
    }

    [Fact]
    public void Create_ZeroRangeDisablesAndPreservesForeignTransparentEntry()
    {
        var table = new PlayerTable();
        var alt = new PlayerTable();
        CreateHost().Create(4, 120, 1, 1, null, new Skin(0, 0, true, "PLAY", Foreign()), table, alt);
        Assert.True(table.Inactive);
        Assert.Equal(0x44000000u, table.Colors.Palette[0]);
        Assert.Equal(255, table.Colors.Remap[0]);
        Assert.Equal(0x12000000u, alt.Colors.Palette[0]);
        Assert.Equal(1, alt.Colors.Remap[1]);
    }

    [Fact]
    public void SetRemap_TruncatesAndClampsChannelsBeforeRequiredMatcher()
    {
        var host = new VmPlayerTranslation1403Slice(Palette(), GlobalRemap(), (r, g, b) =>
        {
            Assert.Equal((0, 127, 255), (r, g, b));
            return 42;
        });
        var table = new PlayerTable();
        host.SetRemap(table, 12, -0.5f, 0.5f, 2);
        Assert.Equal(42, table.Colors.Remap[12]);
        Assert.Equal(0xff007fffu, table.Colors.Palette[12]);
    }

    [Fact]
    public void Create_HexenMagePreservesNativeLastSaturationZero()
    {
        var table = new PlayerTable();
        CreateHost().Create(4, 120, 1, 1, null, new Skin(164, 181, false, "MAGE"), table);
        Assert.Equal(0xffffffffu, table.Colors.Palette[181]);
    }

    [Fact]
    public void Create_RejectsInvalidInputsAndMissingHereticPillar()
    {
        var host = CreateHost();
        Assert.Throws<ArgumentException>(() => host.Create(2, 120, 1, 1, null, new Skin(225, 240, false, "PLAY"), new(), new()));
        Assert.Throws<ArgumentException>(() => host.Create(1, 120, 1, 1, null, new Skin(5, 4, false, "PLAY"), new()));
        Assert.Throws<ArgumentException>(() => host.Create(1, 120, 1, 1, null, new Skin(4, 5, true, "PLAY"), new()));
        Assert.Throws<ArgumentOutOfRangeException>(() => host.Create(1, float.NaN, 1, 1, null, new Skin(4, 5, false, "PLAY"), new()));
    }
}
