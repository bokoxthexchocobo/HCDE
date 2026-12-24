using static HCDE.Client.VmCCvars1383Slice;
using Song = HCDE.Client.VmMusicStreams1418Slice.Song;

namespace HCDE.Client.Tests;

public class VmMusicSynthConfig1437SliceTests
{
    private sealed class Capture : VmMusicSynthConfig1436Slice.Backend
    {
        public List<(string Key, object Value)> Calls { get; } = [];
        public bool Restart { get; set; }
        public bool ChangeValue { get; set; }
        public override bool ChangeInteger(string key, Song? song, int requested, out int actual)
        {
            Calls.Add((key, requested));
            actual = ChangeValue ? 48000 : requested;
            return Restart;
        }
        public override bool ChangeFloat(string key, Song? song, float requested, out float actual)
        {
            Calls.Add((key, requested));
            actual = ChangeValue ? 0.75f : requested;
            return Restart;
        }
        public override bool ChangeString(string key, Song? song, string requested)
        {
            Calls.Add((key, requested));
            return Restart;
        }
    }

    [Fact]
    public void FullAndLiteRegistriesForwardNativeKeysAndKeepBankFlags()
    {
        var backend = new Capture();
        var full = Create(backend, false);
        Assert.Equal(81, full.Map.Count);
        Assert.Equal("14", full.Find("adl_bank")?.GenericString);
        Assert.Equal("-1", full.Find("opn_chan_alloc")?.GenericString);
        Assert.Equal(0, full.Find("adl_custom_bank")!.Flags & (1 << 10));
        Assert.Equal(1 << 21, full.Find("adl_custom_bank")!.Flags & (1 << 21));
        Assert.Equal(0, full.Find("opn_custom_bank")!.Flags & (1 << 21));
        foreach (var cvar in full.Map.Values.Cast<CVar>())
        {
            full.ForceSet(cvar, cvar.GenericString, cvar.Kind, false);
            var key = cvar.VarName switch
            {
                "midi_config" => "gus_config",
                "midi_dmxgus" => "gus_dmxgus",
                "midi_voices" => "gus_midi_voices",
                "opn_volume_model" => "adl_volume_model",
                "opn_chan_alloc" => "adl_chan_alloc",
                _ => cvar.VarName
            };
            Assert.Equal(key, backend.Calls[^1].Key);
        }
        Assert.Equal(81, backend.Calls.Count);
        var lite = Create(new Capture(), true);
        Assert.Equal(34, lite.Map.Count);
        Assert.Null(lite.Find("adl_gain"));
        Assert.Null(lite.Find("opn_gain"));
        Assert.Null(lite.Find("wildmidi_config"));
        Assert.NotNull(lite.Find("opl_gain"));
        Assert.NotNull(lite.Find("mod_samplerate"));
    }

    [Fact]
    public void ReplayGainUsesEachBackendOverrideWithoutSavingItOrRestarting()
    {
        var backend = new Capture { Restart = true, ChangeValue = true };
        var replayGain = true;
        var restarts = new List<int>();
        var cvars = Create(backend, false, () => replayGain, restarts.Add);
        foreach (var key in new[] { "adl_gain", "opl_gain", "opn_gain", "mod_dumb_mastervolume" })
        {
            var cvar = cvars.Find(key)!;
            cvars.ForceSet(cvar, "1.5", Kind.Float, false);
            Assert.Equal(key, backend.Calls[^1].Key);
            Assert.Equal(key == "mod_dumb_mastervolume" ? 0.5f : 1f, backend.Calls[^1].Value);
            Assert.Equal("1.5", cvar.SafeValue);
        }
        Assert.Empty(restarts);
        replayGain = false;
        cvars.ForceSet(cvars.Find("opn_gain")!, "1.5", Kind.Float, false);
        Assert.Equal(("opn_gain", 1.5f), backend.Calls[^1]);
        Assert.Equal("0.75", cvars.Find("opn_gain")!.SafeValue);
        Assert.Equal(-1, Assert.Single(restarts));
    }

    [Fact]
    public void TrackerSampleRateRejectsUnsupportedValuesBeforeCallingBackend()
    {
        var backend = new Capture { Restart = true, ChangeValue = true };
        var restarts = new List<int>();
        var cvars = Create(backend, false, restart: restarts.Add);
        var rate = cvars.Find("mod_samplerate")!;
        cvars.ForceSet(rate, "96000", Kind.Int, false);
        Assert.Empty(backend.Calls);
        Assert.Empty(restarts);
        Assert.Equal("0", rate.SafeValue);
        cvars.ForceSet(rate, "44100", Kind.Int, false);
        Assert.Equal(("mod_samplerate", 44100), Assert.Single(backend.Calls));
        Assert.Equal("48000", rate.SafeValue);
        Assert.Equal(-1, Assert.Single(restarts));
    }

    private static VmCCvars1383Slice Create(Capture backend, bool lite, Func<bool>? replayGain = null,
        Action<int>? restart = null)
    {
        var cvars = new VmCCvars1383Slice { UseCallback = true };
        var config = new VmMusicSynthConfig1436Slice(backend, () => null, replayGain ?? (() => false),
            restart ?? (_ => { }));
        cvars.Init(0, config.CreateAllDeclarations("hcde", lite));
        return cvars;
    }
}
