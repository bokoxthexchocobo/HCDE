using static HCDE.Client.VmTranslationTables1402Slice;

namespace HCDE.Client.Tests;

public class VmTranslationTables1402SliceTests
{
    [Fact]
    public void Tables_MatchExtractedNativeReferenceForSevenGamesAndSixBloodRequests()
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "translation-tables1402-native.bin"));
        using var reader = new BinaryReader(stream);
        foreach (var game in new[] { 1, 16, 2, 8, 4, 0, 3 })
        {
            var tables = new VmTranslationTables1402Slice(Palette(), Ice(), (r, g, b) => (r * 3 + g * 5 + b * 7) & 255);
            tables.Initialize(game);
            foreach (var table in tables.GetTranslations(Standard)) Compare(table);
        }
        var blood = new VmTranslationTables1402Slice(Palette(), Ice(), (r, g, b) => (r * 3 + g * 5 + b * 7) & 255);
        foreach (var color in new uint[] { 0x11804723, 0xff804723, 0, 0xff0000, 0xffffff, 0x123456 })
        {
            var id = blood.CreateBloodTranslation(color);
            Assert.Equal(reader.ReadInt32(), id);
            Compare(blood.GetTranslations(Blood)[id & 65535]);
        }
        Assert.Equal(stream.Length, stream.Position);

        void Compare(RemapTable table)
        {
            for (var i = 0; i < 256; i++)
            {
                Assert.Equal(reader.ReadByte(), table.Remap[i]);
                Assert.Equal(reader.ReadUInt32(), table.Palette[i]);
            }
        }
    }

    private static uint[] Palette() => Enumerable.Range(0, 256)
        .Select(i => (uint)((i * 47 & 255) << 16 | (i * 71 & 255) << 8 | (i * 113 & 255))).ToArray();

    private static RemapTable Ice()
    {
        var table = new RemapTable();
        for (var i = 0; i < 256; i++)
        {
            table.Remap[i] = (byte)(255 - i);
            table.Palette[i] = 0x7f000000u | (uint)i;
        }
        return table;
    }

    [Theory]
    [InlineData(1, 0x70, 0x60, 0x40, 0x20)]
    [InlineData(16, 0x7f, 0x6f, 0x4f, 0x2f)]
    [InlineData(2, 225, 114, 145, 190)]
    [InlineData(2, 240, 129, 160, 205)]
    public void Initialize_MapsGameRampsAndAllocatesAllRequiredSlots(int game, int index, int first, int second, int third)
    {
        var palette = Palette();
        var tables = new VmTranslationTables1402Slice(palette, Ice(), (_, _, _) => 1);
        tables.Initialize(game);
        Assert.Equal(65, tables.GetTranslations(Players).Count);
        Assert.Equal(64, tables.GetTranslations(PlayersExtra).Count);
        Assert.Equal(64, tables.GetTranslations(RainPillar).Count);
        Assert.Equal(32, tables.GetTranslations(PlayerCorpses).Count);
        var standard = tables.GetTranslations(Standard);
        Assert.Equal(8, standard.Count);
        var targets = new[] { first, second, third };
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(targets[i], standard[i].Remap[index]);
            Assert.Equal(palette[targets[i]] | 0xff000000u, standard[i].Palette[index]);
        }
        Assert.All(standard.Take(7), table => Assert.Equal(0u, table.Palette[0]));
        Assert.Equal(Ice().Remap, standard[7].Remap);
        Assert.Equal(Ice().Palette, standard[7].Palette);
    }

    [Fact]
    public void Initialize_StrifeIncludesMerchantHairAndSpecialEndpoints()
    {
        var tables = new VmTranslationTables1402Slice(Palette(), Ice(), (_, _, _) => 1);
        tables.Initialize(8);
        var standard = tables.GetTranslations(Standard);
        Assert.Equal(0xd0, standard[2].Remap[0x20]);
        Assert.Equal(0x1f, standard[0].Remap[0x3f]);
        Assert.Equal(0x8f, standard[4].Remap[0x5f]);
        Assert.Equal(0xb0, standard[1].Remap[0x80]);
        Assert.Equal(1, standard[6].Remap[0xc0]);
        Assert.Equal(0x10, standard[6].Remap[0xd0]);
        Assert.Equal(0xe0, standard[0].Remap[0xf1]);
        Assert.Equal(0xe5, standard[0].Remap[0xf6]);
        Assert.Equal(0xf1, standard[0].Remap[0xf7]);
        Assert.Equal(0xf5, standard[0].Remap[0xfb]);
        Assert.Equal(0xfc, standard[0].Remap[0xfc]);
    }

    [Fact]
    public void Initialize_UnknownGameKeepsIdentityAndCopiesIceAndPaletteInputs()
    {
        var palette = Palette();
        palette[0] = 0x12000000;
        var ice = Ice();
        var tables = new VmTranslationTables1402Slice(palette, ice, (_, _, _) => 1);
        palette[0] = 0;
        ice.Palette[9] = 0;
        tables.Initialize(4);
        foreach (var table in tables.GetTranslations(Standard).Take(7))
        {
            Assert.Equal(0x12000000u, table.Palette[0]);
            Assert.Equal(Enumerable.Range(0, 256).Select(i => (byte)i), table.Remap);
        }
        Assert.Equal(0x7f000009u, tables.GetTranslations(Standard)[7].Palette[9]);
        tables.GetTranslations(Players)[0].Remap[1] = 99;
        Assert.Equal(1, tables.GetTranslations(Players)[1].Remap[1]);
    }

    [Fact]
    public void Blood_UsesBrightnessIntegerTruncationTransparencyAndRgbDeduplication()
    {
        var palette = Palette();
        var calls = new List<(int R, int G, int B)>();
        var tables = new VmTranslationTables1402Slice(palette, Ice(), (r, g, b) =>
        {
            calls.Add((r, g, b));
            return VmPaletteBestColor.BestColor(palette, r, g, b, 1, 256);
        });
        Assert.Equal((Blood << 16) | 1, tables.CreateBloodTranslation(0x11804723));
        var blood = tables.GetTranslations(Blood);
        Assert.Equal(2, blood.Count);
        Assert.Equal(255, calls.Count);
        Assert.Equal(0u, blood[1].Palette[0]);
        Assert.Equal(0, blood[1].Remap[0]);
        for (var i = 1; i < 256; i++)
        {
            var color = palette[i];
            var brightness = Math.Max((color >> 16) & 255, Math.Max((color >> 8) & 255, color & 255));
            var expected = ((int)(128 * brightness / 255), (int)(71 * brightness / 255), (int)(35 * brightness / 255));
            Assert.Equal(expected, calls[i - 1]);
        }
        Assert.Equal((Blood << 16) | 1, tables.CreateBloodTranslation(0xff804723));
        Assert.Equal(255, calls.Count);
        Assert.Equal((Blood << 16) | 2, tables.CreateBloodTranslation(0));
        Assert.All(blood[2].Palette.Skip(1), color => Assert.Equal(0xff000000u, color));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(256)]
    public void Blood_MatcherFailureDoesNotPublishPartialTableOrConsumeColorId(int invalidIndex)
    {
        var fail = true;
        var tables = new VmTranslationTables1402Slice(Palette(), Ice(), (_, _, _) => fail ? invalidIndex : 2);
        Assert.Throws<InvalidOperationException>(() => tables.CreateBloodTranslation(0xff0000));
        Assert.Single(tables.GetTranslations(Blood));
        fail = false;
        Assert.Equal((Blood << 16) | 1, tables.CreateBloodTranslation(0xff0000));
        Assert.Equal(2, tables.GetTranslations(Blood).Count);
    }

    [Fact]
    public void Initialize_AppendsTablesWithoutResettingBloodCache()
    {
        var tables = new VmTranslationTables1402Slice(Palette(), Ice(), (_, _, _) => 0);
        var id = tables.CreateBloodTranslation(0x123456);
        tables.Initialize(1);
        tables.Initialize(2);
        Assert.Equal(130, tables.GetTranslations(Players).Count);
        Assert.Equal(16, tables.GetTranslations(Standard).Count);
        Assert.Equal(0x60, tables.GetTranslations(Standard)[0].Remap[0x70]);
        Assert.Equal(114, tables.GetTranslations(Standard)[8].Remap[225]);
        Assert.Equal(id, tables.CreateBloodTranslation(0xff123456));
        Assert.Equal(2, tables.GetTranslations(Blood).Count);
        Assert.All(tables.GetTranslations(Blood)[1].Remap, index => Assert.Equal(0, index));
    }
}
