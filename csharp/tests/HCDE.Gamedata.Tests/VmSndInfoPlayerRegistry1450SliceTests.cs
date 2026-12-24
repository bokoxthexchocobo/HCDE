namespace HCDE.Gamedata.Tests;

public class VmSndInfoPlayerRegistry1450SliceTests
{
    [Fact]
    public void DirectAssignmentRedirectsCompatibilityAndResetsInheritedRandomLimits()
    {
        var registry = new VmSndInfoPlayerRegistry1450Slice(Parse("""
            $playersound base male *death DSOLD
            $playercompat base male *death legacy
            $random group { first second }
            """));
        Assert.True(registry.TrySetResource("legacy", "DSNEW", out var error), error);
        var target = registry.Current.PlayerSounds[0].Target;
        Assert.Equal(target, registry.Current.Aliases["legacy"]);
        Assert.Equal("DSNEW", registry.Current.Sounds[target]);
        Assert.True(registry.TrySetResource("group", "DSGROUP", out error), error);
        Assert.False(registry.Current.RandomGroups.ContainsKey("group"));
        Assert.Equal("DSGROUP", registry.Current.Sounds["group"]);
        Assert.Equal(2, registry.Current.Settings["group"].NearLimit);
        Assert.Equal(65536, registry.Current.Settings["group"].LimitRange);
        Assert.False(registry.TrySetResource("*death", "DSINVALID", out error));
        Assert.Contains("reserved for players", error);
    }

    [Fact]
    public void SkinReplayKeepsCapturedTargetsAndRegistrationOrder()
    {
        var definitions = Parse("""
            $playersound zbase male *death DSBASE
            $playersound zbase male *pain DSPAIN
            $playersound alpha male *death DSALPHA
            """);
        var registry = new VmSndInfoPlayerRegistry1450Slice(definitions);
        var first = registry.RegisterLump("skin", 0, "*death", "DSSKIN1", fromSkin: true)!;
        Assert.Equal(first, registry.RegisterAlias("skin", 0, "*pain", first, fromSkin: true));
        var second = registry.RegisterLump("skin", 0, "*death", "DSSKIN2", fromSkin: true)!;
        Assert.NotEqual(first, second);
        Assert.Equal("DSSKIN1", registry.Current.Sounds[first]);
        Assert.Equal("DSSKIN2", registry.Current.Sounds[second]);
        Assert.Equal("zbase", registry.DefaultClass);
        Assert.Equal(new[] { "alpha", "skin", "zbase" }, registry.GetSortedClasses());

        registry.Reload(definitions);
        Assert.Equal(first, registry.Current.PlayerSounds.Single(sound => sound.ClassName == "skin" && sound.Slot == "*pain").Target);
        Assert.Equal(second, registry.Current.PlayerSounds.Single(sound => sound.ClassName == "skin" && sound.Slot == "*death").Target);
        Assert.Equal("DSSKIN1", registry.Current.Sounds[first]);
        registry.Reload(definitions);
        Assert.Equal(5, registry.Current.PlayerSounds.Count);
        Assert.Null(registry.RegisterLump("skin", 0, "*missing", "DSNONE"));
    }

    [Fact]
    public void DuplicationCapturesTheChosenTargetAndPrecacheUsesTheDefaultMaleList()
    {
        var registry = new VmSndInfoPlayerRegistry1450Slice(Parse("""
            $playersound base male *death DSBASE
            $playersound base female *death DSFEM
            $playersound base male *copy DSCOPY
            """));
        var male = registry.Current.PlayerSounds[0].Target;
        Assert.Equal(male, registry.Duplicate("skin", 0, "*copy", "*death"));
        var marked = new List<string>();
        registry.MarkPlayerSounds("missing", marked.Add);
        Assert.Equal(new[] { male, registry.Current.PlayerSounds[2].Target }, marked);
        Assert.Equal(male, registry.Current.PlayerSounds.Single(sound => sound.ClassName == "skin").Target);
        Assert.Throws<ArgumentOutOfRangeException>(() => registry.RegisterAlias("skin", -1, "*copy", male));
    }

    [Fact]
    public void DuplicationPreservesAnOrdinarySoundId()
    {
        var registry = new VmSndInfoPlayerRegistry1450Slice(Parse("""
            $playersound base male *copy DSCOPY
            direct DSDIRECT
            $alias linked direct
            $random varied { direct linked }
            """));
        Assert.Equal("direct", registry.Duplicate("skin", 0, "*copy", "direct"));
        Assert.Equal("linked", registry.Duplicate("skin", 0, "*copy", "linked"));
        Assert.Equal("varied", registry.Duplicate("skin", 0, "*copy", "varied"));
        Assert.Equal("", registry.Duplicate("skin", 0, "*copy", "missing"));
    }

    private static SndInfoData Parse(string text)
    {
        Assert.True(SndInfoMapMusicParser.TryParseData(text, out var data, out var error), error);
        return data;
    }
}
