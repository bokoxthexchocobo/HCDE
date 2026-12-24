using static HCDE.MapLoader.VmDoomPlayerSound1448Slice;

namespace HCDE.MapLoader.Tests;

public class VmDoomPlayerSound1448SliceTests
{
    private static PlayLevel Level() => new()
    {
        PlayerSounds =
        [
            new("player", 0, "*death", "base"),
            new("fighter", 0, "*death", "fighter"),
            new("fighter", 1, "*death", "fighter/female"),
            new("customskin", 0, "*death", "skin")
        ],
        SoundDefinitions = new Dictionary<string, string>
        {
            ["base"] = "DSBASE",
            ["fighter"] = "DSFIGHT",
            ["fighter/female"] = "DSFEM",
            ["skin"] = "DSSKIN",
            ["pain-hard"] = "DSPAINH",
            ["pain"] = "DSPAIN"
        },
        SoundAliases = new Dictionary<string, string>
        {
            ["entry"] = "alias",
            ["alias"] = "*death",
            ["randomalias"] = "random",
            ["cycle1"] = "cycle2",
            ["cycle2"] = "cycle1"
        },
        RandomSoundGroups = new Dictionary<string, IReadOnlyList<string>> { ["random"] = ["fighter"] }
    };

    [Fact]
    public void SkinOverrideAndHexenFallbackSelectTheExpectedSoundClass()
    {
        var level = Level();
        string[] skins = ["base1", "base2", "base3", "customskin"];
        var actor = new Actor("fighter", new Player(0, 3));
        Assert.Equal("customskin", GetSoundClass(level, actor, skins));
        Assert.True(TryResolveForActor(level, "*death", actor, skins, false, out var sound, out var error), error);
        Assert.Equal("skin", sound);
        Assert.Equal("fighter", GetSoundClass(level, actor with { Player = new Player(0, 3, PawnDisallowsSkins: true) }, skins));
        var overrideActor = actor with { Player = new Player(1, 3, "fighter") };
        Assert.True(TryResolveForActor(level, "*death", overrideActor, skins, false, out sound, out error), error);
        Assert.Equal("fighter/female", sound);
        Assert.True(TryResolveForActor(level, "*death", null, skins, true, out sound, out error), error);
        Assert.Equal("fighter", sound);
        Assert.True(TryResolveForActor(level, "*death", null, skins, false, out sound, out error), error);
        Assert.Equal("base", sound);
    }

    [Fact]
    public void ExtendedSoundUsesTheVariantOnlyWhenTheNameExists()
    {
        var level = Level();
        Assert.True(TryResolveExtended(level, "pain", "hard", null, [], false, out var sound, out var error), error);
        Assert.Equal("pain-hard", sound);
        Assert.True(TryResolveExtended(level, "pain", "other", null, [], false, out sound, out error), error);
        Assert.Equal("pain", sound);
        Assert.True(TryResolveExtended(level, "missing", "hard", null, [], false, out sound, out error), error);
        Assert.Empty(sound);
    }

    [Fact]
    public void EquivalenceTraversesAliasesAndPlayerSlotsWithoutPickingRandomSounds()
    {
        var level = Level();
        var actor = new Actor("fighter", new Player(1, -1));
        Assert.True(TryAreEquivalent(level, "entry", "FIGHTER/FEMALE", actor, [], false, out var same, out var error), error);
        Assert.True(same);
        Assert.True(TryAreEquivalent(level, "randomalias", "random", actor, [], false, out same, out error), error);
        Assert.True(same);
        Assert.True(TryAreEquivalent(level, "random", "fighter", actor, [], false, out same, out error), error);
        Assert.False(same);
        Assert.False(TryAreEquivalent(level, "cycle1", "base", actor, [], false, out same, out error));
        Assert.Equal("sound-alias-cycle: cycle1", error);
        Assert.False(same);
    }
}
