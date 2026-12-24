using static HCDE.Gamedata.VmSndInfoLifecycle1449Slice;

namespace HCDE.Gamedata.Tests;

public class VmSndInfoLifecycle1449SliceTests
{
    [Fact]
    public void GlobalLoadResetsDefinitionsAndRegistersOnlyRelevantNamespaces()
    {
        var calls = new List<string>();
        var loader = new VmSndInfoLifecycle1449Slice(calls.Add, () => calls.Add("reset"), () => calls.Add("ready"));
        Assert.True(loader.TryParseGlobal([
            new("SNDINFO", Namespace.Other, "ignore DSIGNORE"),
            new("SNDINFO", Namespace.Global, "motor DSOLD"),
            new("SNDINFO", Namespace.Global, "MOTOR DSNEW\n$alias ordinary motor"),
            new("VOICE1", Namespace.StrifeVoices, ResourceName: "voices/VOICE1")
        ], false, out var error), error);
        Assert.Equal("DSEMPTY", loader.Current.Sounds["{ no sound }"]);
        Assert.Equal("DSNEW", loader.Current.Sounds["motor"]);
        Assert.Equal("motor", loader.Current.Aliases["ordinary"]);
        Assert.Equal("voices/VOICE1", loader.Current.Sounds["svox/voice1"]);
        Assert.False(loader.Current.Sounds.ContainsKey("ignore"));
        Assert.Equal(new[] { "reset", "ready" }, calls);
        loader.Clear();
        Assert.Empty(loader.Current.Sounds);
        Assert.Equal("reset", calls[^1]);
    }

    [Fact]
    public void MixedCyclesDisableOnlyTheirOwnersAfterAllLumpsLoad()
    {
        var reports = new List<string>();
        var loader = new VmSndInfoLifecycle1449Slice(reports.Add, () => { }, () => { });
        Assert.True(loader.TryParseGlobal([
            new("SNDINFO", Namespace.Global, "$alias entrance a\n$alias a group"),
            new("SNDINFO", Namespace.Global, "$random group { leaf a }\nleaf DSLEAF")
        ], false, out var error), error);
        Assert.Equal("a", loader.Current.Aliases["entrance"]);
        Assert.Equal("{ no sound }", loader.Current.Aliases["a"]);
        Assert.Equal("{ no sound }", loader.Current.Aliases["group"]);
        Assert.Empty(loader.Current.RandomGroups);
        Assert.Equal("DSLEAF", loader.Current.Sounds["leaf"]);
        Assert.Contains("Recursive sound $random found for a: a -> group -> a", reports);
        Assert.Contains("Recursive sound $alias found for group: group -> a -> group", reports);
        Assert.DoesNotContain("Sound entrance has been disabled", reports);
    }

    [Fact]
    public void LocalReloadIsTransactionalAndHonorsTheCompatibilityLock()
    {
        var calls = new List<string>();
        var loader = new VmSndInfoLifecycle1449Slice(calls.Add, () => calls.Add("reset"), () => calls.Add("ready"));
        Assert.True(loader.TryParseGlobal([new("SNDINFO", Namespace.Global, "motor DSBASE")], false, out _));
        Assert.True(loader.TryAddLocal(new("LOCAL", Namespace.Global, "motor DSLOCAL"), out var error), error);
        var current = loader.Current;
        Assert.Equal("DSLOCAL", current.Sounds["motor"]);
        Assert.False(loader.TryAddLocal(new("BROKEN", Namespace.Global, "$alias broken"), out error));
        Assert.StartsWith("BROKEN:", error);
        Assert.Same(current, loader.Current);

        loader.LockLocal();
        Assert.True(loader.TryAddLocal(new("LOCAL", Namespace.Global, "motor DSIGNORED"), out _));
        Assert.True(loader.TryParseGlobal([new("SNDINFO", Namespace.Global, "motor DSREDEFINE")], true, out _));
        Assert.Same(current, loader.Current);
        Assert.Equal(new[] { "reset", "ready", "ready", "Local SNDINFO cannot be combined with DSDHacked sounds!" }, calls);
    }

    [Fact]
    public void StrifeVoiceRegistrationRespectsPlayerSlotsAndCompatibilityLinks()
    {
        var loader = new VmSndInfoLifecycle1449Slice(_ => { }, () => { }, () => { });
        var voice = new Lump("VOICE1", Namespace.StrifeVoices, ResourceName: "voices/VOICE1");
        Assert.True(loader.TryParseGlobal([
            new("SNDINFO", Namespace.Global, """
                $playersound player male *death DSOLD
                $playercompat player male *death svox/VOICE1
                """),
            voice
        ], false, out var error), error);
        var compatible = loader.Current;
        var target = compatible.PlayerSounds[0].Target;
        Assert.Equal(target, compatible.Aliases["svox/VOICE1"]);
        Assert.Equal("voices/VOICE1", compatible.Sounds[target]);
        Assert.False(loader.TryParseGlobal([
            new("SNDINFO", Namespace.Global, "$playersound player male svox/VOICE1 DSOLD"), voice
        ], false, out error));
        Assert.Contains("reserved for players", error);
        Assert.Same(compatible, loader.Current);
    }
}
