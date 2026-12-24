namespace HCDE.Gamedata.Tests;

public class VmSndInfoQueries1451SliceTests
{
    [Fact]
    public void DurationLoadsTheLongestRandomChoiceAndResolvesPlayerSlots()
    {
        var data = Parse("""
            shorty DSSHORT
            longish DSLONG
            $alias indirect longish
            $random varied { shorty indirect }
            $playersound player male *death DSDEATH
            """);
        var queries = new VmSndInfoQueries1451Slice(data);
        var loaded = new List<string>();
        uint Load(string resource)
        {
            loaded.Add(resource);
            return resource switch { "DSSHORT" => 250, "DSLONG" => 1500, "DSDEATH" => 650, _ => 0 };
        }
        string? Player(string slot) => data.PlayerSounds.Single(entry => entry.Slot == slot).Target;
        Assert.Equal(1.5, queries.GetSeconds("varied", Player, Load));
        Assert.Equal(650u, queries.GetMilliseconds("*death", Player, Load));
        Assert.Equal(0u, queries.GetMilliseconds("missing", Player, Load));
        Assert.Equal(new[] { "DSSHORT", "DSLONG", "DSDEATH" }, loaded);
    }

    [Fact]
    public void SilentResourcesDoNotReachTheDurationLoader()
    {
        var data = Parse("""
            silent dsempty
            $alias linked silent
            $playersound player male *death DSEMPTY
            """);
        var queries = new VmSndInfoQueries1451Slice(data);
        string Player(string _) => data.PlayerSounds[0].Target;
        uint Load(string resource) => throw new InvalidOperationException($"Unexpected resource {resource}");
        Assert.Equal(0u, queries.GetMilliseconds("linked", Player, Load));
        Assert.Equal(0u, queries.GetMilliseconds("*death", Player, Load));
    }

    [Fact]
    public void ReportsAliasesAndAllReservedSlotsForEachRegisteredList()
    {
        var queries = new VmSndInfoQueries1451Slice(Parse("""
            direct DSDIRECT
            $alias linked direct
            $random varied { direct linked }
            $playersound zbase female *pain DSPAIN
            $playeralias alpha male *death direct
            """));
        Assert.Equal(new[] { "linked -> direct" }, queries.DescribeSoundLinks());
        Assert.Equal(new[]
        {
            "\nalpha, male:", " *pain           { no sound }", " *death          direct",
            "\nzbase, female:", " *pain           __player/zbase/1/*pain", " *death          { no sound }"
        }, queries.DescribePlayerSounds());
    }

    [Fact]
    public void ArchiveRegistrationResolvesFullNamesAndMissingLumps()
    {
        var registry = new VmSndInfoPlayerRegistry1450Slice(Parse("$playersound base male *death DSOLD"));
        var requested = new List<string>();
        var archive = new VmSndInfoArchiveSounds1451(registry, name =>
        {
            requested.Add(name);
            return name == "sounds/custom.ogg" ? "archive/custom.ogg" : null;
        });
        Assert.True(archive.TryAddSound("direct", "sounds/custom.ogg", out var error), error);
        Assert.Equal("archive/custom.ogg", registry.Current.Sounds["direct"]);
        var target = archive.AddPlayerSound("skin", 0, "*death", "missing.ogg")!;
        Assert.Equal("", registry.Current.Sounds[target]);
        Assert.NotNull(archive.AddPlayerSound("skin", 0, "*death", null));
        Assert.Equal(new[] { "sounds/custom.ogg", "missing.ogg" }, requested);
    }

    [Fact]
    public void MusInfoAppliesOrderedPositiveEntriesAndReportsUnknownMaps()
    {
        var reports = new List<string>();
        Assert.True(VmMusInfo1451.TryParse(
            ["MAP01 0 ignored 1 FIRST 0x2 \"music/alternate.ogg\" UNKNOWN 1 SKIP",
             "// new settings\n map01 01 FINAL -1 ignored"],
            map => map.Equals("MAP01", StringComparison.OrdinalIgnoreCase), reports.Add, out var entries, out var error), error);
        Assert.Single(entries);
        Assert.Equal("FINAL", entries["MAP01"][1]);
        Assert.Equal("music/alternate.ogg", entries["map01"][2]);
        Assert.Equal("Unknown map 'UNKNOWN'", Assert.Single(reports));
        Assert.False(VmMusInfo1451.TryParse(["MAP01 1"], _ => true, reports.Add, out entries, out error));
        Assert.Empty(entries);
        Assert.Contains("Missing", error);
    }

    private static SndInfoData Parse(string text)
    {
        Assert.True(SndInfoMapMusicParser.TryParseData(text, out var data, out var error), error);
        return data;
    }
}
