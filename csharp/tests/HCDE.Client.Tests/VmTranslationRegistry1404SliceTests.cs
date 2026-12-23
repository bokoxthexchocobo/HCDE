using System.Text;
using System.Text.RegularExpressions;
using HCDE.Scripting;
using static HCDE.Client.VmTranslationRegistry1404Slice;
using PlayerTable = HCDE.Client.VmPlayerTranslation1403Slice.PlayerTable;
using Skin = HCDE.Client.VmPlayerTranslation1403Slice.Skin;

namespace HCDE.Client.Tests;

public class VmTranslationRegistry1404SliceTests
{
    [Fact]
    public void Parse_NegativeResourceIndexFallsBackAndLaterErrorKeepsEarlierDefinition()
    {
        var f = new Fixture();
        var user = f.Registry.AddTranslation(f.Palette);
        f.Resources["1:1=2:2"] = new(-1, [], "missing");
        f.Tables[3 << 16].Inactive = true;
        Assert.Throws<VmScriptException>(() => f.Registry.ParseTrnslate([
            new("first", "amber:0=\"1:1=2:2\" cobalt:missing=\"1:1=2:2\"")]));
        var id = f.Registry.FindCustomTranslation("amber");
        Assert.True(f.Tables[id].Inactive);
        Assert.Equal(2, f.Tables[id].Colors.Remap[1]);
        Assert.Equal(-1, f.Registry.FindCustomTranslation("cobalt"));
        Assert.Contains(user, f.Tables.Keys);
        Assert.Empty(f.AppliedColors);
        f.Registry.ParseTrnslate([]);
        Assert.Contains(user, f.Tables.Keys);
    }

    private sealed class Fixture
    {
        public readonly uint[] Palette = Enumerable.Range(0, 256).Select(i => 0xff000000u | (uint)(i * 65793)).ToArray();
        public readonly Dictionary<int, PlayerTable> Tables = [];
        public readonly Dictionary<string, PaletteResource> Resources = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Messages = [];
        public readonly List<int> Updated = [];
        public readonly List<(int Start, int Count)> AppliedColors = [];
        public readonly VmTranslationRegistry1404Slice Registry;
        public PlayerColor CurrentPlayer = new(120, 1, 1, new Skin(112, 127, false, "PLAY"), null);
        public bool UnexpectedRangeFailure;
        public bool InvalidMatch;

        public Fixture(int game = 1)
        {
            Palette[0] = 0;
            var remap = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
            var player = new VmPlayerTranslation1403Slice(Palette, remap, Match);
            var initialized = new VmTranslationTables1402Slice(Palette, new(), Match);
            initialized.Initialize(game);
            Tables[0] = Identity();
            foreach (var slot in new[] { 1, 2, 3, 6, 9 })
            {
                var source = initialized.GetTranslations(slot);
                for (var i = 0; i < source.Count; i++)
                {
                    var table = new PlayerTable();
                    source[i].Remap.CopyTo(table.Colors.Remap, 0);
                    source[i].Palette.CopyTo(table.Colors.Palette, 0);
                    Tables[(slot << 16) | i] = table;
                }
            }
            Registry = new(game, Palette, player, new Host
            {
                Get = id => Tables[id],
                Update = (id, table) => { Updated.Add(id); Tables[id] = Clone(table); },
                Store = Store,
                ClearSlot = slot =>
                {
                    foreach (var id in Tables.Keys.Where(id => id >> 16 == slot).ToArray()) Tables.Remove(id);
                },
                GetPlayerColor = _ => CurrentPlayer,
                ResolvePalette = name => Resources.GetValueOrDefault(name),
                MatchColor = Match,
                Diagnostic = Messages.Add,
                AddRange = (table, range) =>
                {
                    if (UnexpectedRangeFailure) throw new InvalidOperationException("unexpected host failure");
                    var parsed = Regex.Match(range, @"^(\d+):(\d+)=(\d+):(\d+)$");
                    if (!parsed.Success) throw new RecoverableRangeException("Invalid index range");
                    player.SetRange(table, int.Parse(parsed.Groups[1].Value), int.Parse(parsed.Groups[2].Value),
                        int.Parse(parsed.Groups[3].Value), int.Parse(parsed.Groups[4].Value));
                },
                AddColors = (table, start, count, bytes) =>
                {
                    AppliedColors.Add((start, count));
                    if (start < 0 || start + count > 256) return; // Native AddColors rejects this range.
                    for (var i = 0; i < count; i++)
                    {
                        var index = start + i;
                        var color = ((uint)bytes[i * 3] << 16) | ((uint)bytes[i * 3 + 1] << 8) | bytes[i * 3 + 2];
                        table.Colors.Palette[index] = color | (index == 0 ? 0u : 0xff000000u);
                        table.Colors.Remap[index] = (byte)Match(bytes[i * 3], bytes[i * 3 + 1], bytes[i * 3 + 2]);
                    }
                }
            });
        }

        private int Match(int r, int g, int b) => InvalidMatch ? 256 : VmPaletteBestColor.BestColor(Palette, r, g, b, 0, 256);
        private PlayerTable Identity()
        {
            var table = new PlayerTable();
            Palette.CopyTo(table.Colors.Palette, 0);
            for (var i = 0; i < 256; i++) table.Colors.Remap[i] = (byte)i;
            return table;
        }
        private int Store(int slot, PlayerTable table)
        {
            var existing = Tables.Where(entry => entry.Key >> 16 == slot).ToArray();
            foreach (var entry in existing)
                if (entry.Value.Colors.Palette.SequenceEqual(table.Colors.Palette)) return entry.Key;
            var id = (slot << 16) | existing.Length;
            Tables[id] = Clone(table);
            return id;
        }
        private static PlayerTable Clone(PlayerTable source)
        {
            var table = new PlayerTable { Inactive = source.Inactive };
            source.Colors.Remap.CopyTo(table.Colors.Remap, 0);
            source.Colors.Palette.CopyTo(table.Colors.Palette, 0);
            return table;
        }
    }

    [Fact]
    public void Parse_InheritsCopiesOverridesAndResetsAcrossLumps()
    {
        var f = new Fixture();
        f.Registry.ParseTrnslate([new("first", "amber:0x0=\"112:127=32:47\" cobalt:amber=\"1:1=15:15\""),
            new("second", "AMBER=\"4:4=9:9\"")]);
        var amber = f.Tables[f.Registry.FindCustomTranslation("amber")];
        var cobalt = f.Tables[f.Registry.FindCustomTranslation("COBALT")];
        Assert.Equal(9, amber.Colors.Remap[4]);
        Assert.Equal(32, cobalt.Colors.Remap[112]);
        Assert.Equal(15, cobalt.Colors.Remap[1]);
        Assert.Equal(0x60, f.Tables[3 << 16].Colors.Remap[112]);
        Assert.NotSame(amber.Colors.Palette, cobalt.Colors.Palette);
        f.Registry.ParseTrnslate([]);
        Assert.Equal(-1, f.Registry.FindCustomTranslation("cobalt"));
        Assert.DoesNotContain(f.Tables.Keys, id => id >> 16 == Custom);
    }

    [Fact]
    public void Lookup_ReservedNamesTakePrecedenceAndUseExactNativeEightSlots()
    {
        var f = new Fixture();
        f.Registry.ParseTrnslate([new("script", "ice=\"1:1=2:2\"")]);
        Assert.Equal((3 << 16) | 7, f.Registry.FindCustomTranslation("ICE"));
        Assert.Equal(0, f.Registry.FindCustomTranslation("None"));
        Assert.Equal(0, f.Registry.FindCustomTranslation(""));
        for (var i = 1; i <= 8; i++)
        {
            Assert.Equal((9 << 16) | (i - 1), f.Registry.FindCustomTranslation($"rainpillar{i}"));
            Assert.Equal((1 << 16) | (i - 1), f.Registry.FindCustomTranslation($"PLAYER{i}"));
        }
        Assert.Equal(-1, f.Registry.FindCustomTranslation("Player9"));
        Assert.Equal(-1, f.Registry.FindCustomTranslation("Player01"));
    }

    [Fact]
    public void Parse_RealPaletteDecoderUsesResourceBeforeRangeAndForwardsSignedStart()
    {
        var f = new Fixture();
        f.Resources["patch.pal"] = new(4, Encoding.ASCII.GetBytes("JASC-PAL\n0100\n2\n255 0 0\n0 255 0\n"), "patch.pal");
        f.Registry.ParseTrnslate([new("script", "amber=\"patch.pal\",+10,\"1:1=2:2\" cobalt=\"patch.pal\",-2")]);
        Assert.Equal(new[] { (10, 2), (-2, 2) }, f.AppliedColors);
        var table = f.Tables[f.Registry.FindCustomTranslation("amber")];
        Assert.Equal(0xffff0000u, table.Colors.Palette[10]);
        Assert.Equal(0xff00ff00u, table.Colors.Palette[11]);
        Assert.Equal(2, table.Colors.Remap[1]);
    }

    [Fact]
    public void Parse_RecoversOnlyExpectedRangeErrorsAndContinues()
    {
        var f = new Fixture();
        f.Registry.ParseTrnslate([new("script", "amber=\"invalid\",\"1:1=2:2\" cobalt:amber=\"3:3=4:4\"")]);
        Assert.Contains("Invalid index range", Assert.Single(f.Messages));
        Assert.Equal(4, f.Tables[f.Registry.FindCustomTranslation("cobalt")].Colors.Remap[3]);
        f.UnexpectedRangeFailure = true;
        Assert.Throws<InvalidOperationException>(() => f.Registry.ParseTrnslate([new("script", "amber=\"1:1=2:2\"")]));
        Assert.Equal(-1, f.Registry.FindCustomTranslation("amber"));
    }

    [Theory]
    [InlineData("amber:7=\"1:1=2:2\"")]
    [InlineData("amber:missing=\"1:1=2:2\"")]
    [InlineData("amber=12")]
    [InlineData("amber=\"1:1=2:2\",")]
    public void Parse_RejectsMalformedDefinitionsWithoutPublishing(string script)
    {
        var f = new Fixture();
        Assert.Throws<VmScriptException>(() => f.Registry.ParseTrnslate([new("bad", script)]));
        Assert.Equal(-1, f.Registry.FindCustomTranslation("amber"));
    }

    [Fact]
    public void Build_UpdatesRealPlayerExtraAndRainTablesInNativeOrder()
    {
        var f = new Fixture(2);
        f.CurrentPlayer = new(120, 1, 1, new Skin(225, 240, false, "PLAY"), null);
        f.Registry.BuildPlayerTranslation(7);
        Assert.Equal(new[] { (1 << 16) | 7, (2 << 16) | 7, (9 << 16) | 7 }, f.Updated);
        Assert.NotEqual(f.Tables[(2 << 16) | 7].Colors.Palette[145], f.Tables[(9 << 16) | 7].Colors.Palette[145]);
        Assert.Throws<ArgumentOutOfRangeException>(() => f.Registry.BuildPlayerTranslation(64));
    }

    [Fact]
    public void GetPlayerTranslation_UsesRepresentativeColorBeforeShortLumpFallback()
    {
        var f = new Fixture();
        var skin = new Skin(112, 127, false, "PLAY");
        var colorSet = new VmPlayerTranslation1403Slice.ColorSet(0, 0, [], new byte[255]);
        var blue = f.Registry.GetPlayerTranslation(0xff0000, new(colorSet, 0x0000ff), skin).Colors.Palette[112];
        var red = f.Registry.GetPlayerTranslation(0xff0000, null, skin).Colors.Palette[112];
        Assert.True((blue & 255) > ((blue >> 16) & 255));
        Assert.True(((red >> 16) & 255) > (red & 255));
    }

    [Fact]
    public void AddTranslation_PreservesAllAlphaMatchesZeroAndStoresDeduplicatedUserTable()
    {
        var f = new Fixture();
        var colors = f.Palette.Select((color, i) => (color & 0xffffff) | ((uint)i << 24)).ToArray();
        var id = f.Registry.AddTranslation(colors);
        Assert.Equal(User << 16, id);
        Assert.Equal(colors, f.Tables[id].Colors.Palette);
        Assert.Equal(Enumerable.Range(0, 256).Select(i => (byte)i), f.Tables[id].Colors.Remap);
        Assert.Equal(id, f.Registry.AddTranslation(colors));
        colors[2] = 0;
        Assert.NotEqual(0u, f.Tables[id].Colors.Palette[2]);
        f.InvalidMatch = true;
        Assert.Throws<InvalidOperationException>(() => f.Registry.AddTranslation(colors));
        Assert.Single(f.Tables.Keys, key => key >> 16 == User);
    }
}
