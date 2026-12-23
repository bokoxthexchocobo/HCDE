using HCDE.Scripting;
using RemapTable = HCDE.Client.VmTranslationTables1402Slice.RemapTable;
using PlayerTable = HCDE.Client.VmPlayerTranslation1403Slice.PlayerTable;

namespace HCDE.Client.Tests;

public class VmRemapParser1406SliceTests
{
    [Fact]
    public void CountLimitedEqualityIgnoresUnusedPaletteAndZeroIdentityDoesNotWrite()
    {
        var parser = Parser();
        var left = new RemapTable();
        var right = new RemapTable();
        parser.MakeIdentity(left);
        parser.MakeIdentity(right);
        right.Palette[200] ^= 1;
        Assert.True(VmRemapParser1406Slice.TablesEqual(left, right, 4, 4));
        Assert.False(VmRemapParser1406Slice.TablesEqual(left, right));
        var before = right.Palette.ToArray();
        parser.MakeIdentity(right, 0);
        Assert.Equal(before, right.Palette);
    }

    [Fact]
    public void RegistryAdapterDoesNotRecoverUnexpectedMatcherFailures()
    {
        var operations = new VmRemapRanges1405Slice(Palette(), Mapping(),
            (_, _, _) => throw new InvalidOperationException("matcher failed"), _ => { });
        var parser = new VmRemapParser1406Slice(Palette(), operations);
        Assert.Throws<InvalidOperationException>(() => parser.ApplyRegistryRange(new(), "1:2=[0,0,0]:[255,255,255]"));
    }

    private static uint[] Palette() => Enumerable.Range(0, 256).Select(i =>
        0x12000000u | (uint)((i * 47 & 255) << 16 | (i * 71 & 255) << 8 | (i * 113 & 255))).ToArray();
    private static byte[] Mapping() => Enumerable.Range(0, 256).Select(i => (byte)((i + 7) & 255)).ToArray();
    private static VmRemapParser1406Slice Parser(List<string>? messages = null)
    {
        var operations = new VmRemapRanges1405Slice(Palette(), Mapping(), (r, g, b) => (r * 3 + g * 5 + b * 7) & 255,
            message => messages?.Add(message));
        return new(Palette(), operations);
    }

    [Fact]
    public void Parser_Matches20ExtractedNativeCasesIncludingErrorsAndTrailingText()
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "remap-parser1406-native.bin"));
        using var reader = new BinaryReader(stream);
        var count = reader.ReadInt32();
        Assert.Equal(20, count);
        var parser = Parser();
        for (var caseIndex = 0; caseIndex < count; caseIndex++)
        {
            var range = System.Text.Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadInt32()));
            var expected = reader.ReadByte();
            var table = new RemapTable();
            parser.MakeIdentity(table);
            if (expected == 2) Assert.Throws<VmScriptException>(() => parser.AddToTranslation(table, range));
            else Assert.Equal(expected != 0, parser.AddToTranslation(table, range));
            for (var i = 0; i < 256; i++)
            {
                Assert.Equal(reader.ReadByte(), table.Remap[i]);
                Assert.Equal(reader.ReadUInt32(), table.Palette[i]);
            }
        }
        Assert.Equal(stream.Length, stream.Position);
    }

    [Fact]
    public void MakeIdentity_RespectsEntryCountAndAlphaWithoutClearingUnusedEntries()
    {
        var table = new RemapTable();
        Array.Fill(table.Remap, (byte)99);
        Array.Fill(table.Palette, 0x44332211u);
        Parser().MakeIdentity(table, 4);
        Assert.Equal(new byte[] { 0, 1, 2, 3, 99 }, table.Remap.Take(5));
        Assert.Equal(Palette()[0], table.Palette[0]);
        for (var i = 1; i < 4; i++) Assert.Equal(Palette()[i] | 0xff000000u, table.Palette[i]);
        Assert.Equal(0x44332211u, table.Palette[4]);
        Assert.Throws<ArgumentOutOfRangeException>(() => Parser().MakeIdentity(table, 257));
    }

    [Fact]
    public void EqualityUsesPaletteAndEntryCountWhileIdentityUsesAllRemapBytes()
    {
        var parser = Parser();
        var left = new RemapTable();
        var right = new RemapTable();
        parser.MakeIdentity(left);
        parser.MakeIdentity(right);
        right.Remap[255] = 0;
        Assert.True(VmRemapParser1406Slice.TablesEqual(left, right));
        Assert.False(VmRemapParser1406Slice.IsIdentity(right));
        left.Palette[0] = 0;
        Assert.True(VmRemapParser1406Slice.IsIdentity(left));
        Assert.False(VmRemapParser1406Slice.TablesEqual(left, right));
        Assert.True(VmRemapParser1406Slice.TablesEqual(left, left));
        Assert.False(VmRemapParser1406Slice.TablesEqual(left, right, 3, 4));
        Assert.True(VmRemapParser1406Slice.TablesEqual(left, right, 0, 0));
    }

    [Fact]
    public void BadTargetReturnsFalseWithDiagnosticsAndMalformedSyntaxIsRecoverable()
    {
        var messages = new List<string>();
        var parser = Parser(messages);
        var table = new PlayerTable();
        parser.MakeIdentity(table.Colors);
        Assert.False(parser.AddToTranslation(table.Colors, "1:2=300:0"));
        Assert.Contains("300", Assert.Single(messages));
        Assert.Throws<VmTranslationRegistry1404Slice.RecoverableRangeException>(() => parser.ApplyRegistryRange(table, "invalid"));
        Assert.True(parser.AddToTranslation(table.Colors, "1:3=20:21 ignored"));
        Assert.Equal(28, table.Colors.Remap[9]);
    }

    [Fact]
    public void RegistryCanApplyAllFiveRangeFormsAndContinueAfterBadRange()
    {
        var palette = Palette();
        var messages = new List<string>();
        var operations = new VmRemapRanges1405Slice(palette, Mapping(), (r, g, b) => (r * 3 + g * 5 + b * 7) & 255, messages.Add);
        var parser = new VmRemapParser1406Slice(palette, operations);
        var player = new VmPlayerTranslation1403Slice(palette, Mapping(), (_, _, _) => 3);
        var tables = new Dictionary<int, PlayerTable>();
        var next = 0;
        var registry = new VmTranslationRegistry1404Slice(1, palette, player, new()
        {
            Get = id => tables[id],
            Update = (id, table) => tables[id] = table,
            Store = (slot, table) => { var id = (slot << 16) | next++; tables[id] = table; return id; },
            ClearSlot = _ => { tables.Clear(); next = 0; },
            GetPlayerColor = _ => throw new InvalidOperationException("Unexpected player"),
            ResolvePalette = _ => null,
            AddColors = (table, start, count, bytes) => Assert.True(operations.AddColors(table.Colors, start, count, bytes)),
            AddRange = parser.ApplyRegistryRange,
            MatchColor = (_, _, _) => 3,
            Diagnostic = messages.Add
        });
        registry.ParseTrnslate([new("script", "amber=\"invalid\",\"1:3=20:21\",\"4:6=[0,0,0]:[255,0,0]\",\"7:9=%[0,0,0]:[1,1,1]\",\"10:12=#[0,255,0]\",\"13:15=@50[0,0,255]\" cobalt:amber=\"1:1=30:30\"")]);
        Assert.Contains("translation", Assert.Single(messages));
        var amber = tables[registry.FindCustomTranslation("amber")].Colors;
        var cobalt = tables[registry.FindCustomTranslation("cobalt")].Colors;
        Assert.Equal(28, amber.Remap[9]);
        Assert.Equal(0xffff0000u, amber.Palette[13]);
        Assert.Equal(37, cobalt.Remap[8]);
        Assert.NotEqual(amber.Palette[8], cobalt.Palette[8]);
        Assert.True(amber.Palette[17] != palette[17]);
        Assert.NotSame(amber.Palette, cobalt.Palette);
    }
}
