using static HCDE.Client.VmCCvars1383Slice;
using Song = HCDE.Client.VmMusicStreams1418Slice.Song;

namespace HCDE.Client.Tests;

public class VmMusicSynthConfig1436SliceTests
{
    private sealed class Capture : VmMusicSynthConfig1436Slice.Backend
    {
        public List<(string Key, Song? Song, object Value)> Calls { get; } = [];
        public int? IntegerResult { get; set; }
        public float? FloatResult { get; set; }
        public bool Restart { get; set; }

        public override bool ChangeInteger(string key, Song? song, int requested, out int actual)
        {
            Calls.Add((key, song, requested));
            actual = IntegerResult ?? requested;
            return Restart;
        }

        public override bool ChangeFloat(string key, Song? song, float requested, out float actual)
        {
            Calls.Add((key, song, requested));
            actual = FloatResult ?? requested;
            return Restart;
        }

        public override bool ChangeString(string key, Song? song, string requested)
        {
            Calls.Add((key, song, requested));
            return Restart;
        }
    }

    [Fact]
    public void RegistersNativeDefaultsAndPreservesLiteAvailability()
    {
        var backend = new Capture();
        var config = new VmMusicSynthConfig1436Slice(backend, () => null, () => false, _ => { });
        var full = new VmCCvars1383Slice();
        full.Init(0, config.CreateDeclarations("hcde", false));
        Assert.Equal(41, full.Map.Count);
        Assert.Equal("hcde", full.Find("fluid_patchset")?.GenericString);
        Assert.Equal("0.61", full.Find("fluid_reverb_roomsize")?.GenericString);
        Assert.Equal("5000", full.Find("timidity_min_sustain_time")?.GenericString);
        Assert.Equal("32", full.Find("midi_voices")?.GenericString);
        Assert.Equal(1 | (1 << 10) | (1 << 17) | (1 << 21),
            full.Find("midi_config")!.Flags & ~IsDefault);
        full.UseCallback = true;
        foreach (var cvar in full.Map.Values.Cast<CVar>())
        {
            full.ForceSet(cvar, cvar.GenericString, cvar.Kind, false);
            var key = cvar.VarName switch
            {
                "midi_config" => "gus_config",
                "midi_dmxgus" => "gus_dmxgus",
                "midi_voices" => "gus_midi_voices",
                _ => cvar.VarName
            };
            Assert.Equal(key, backend.Calls[^1].Key);
        }
        Assert.Equal(41, backend.Calls.Count);

        var lite = new VmCCvars1383Slice();
        lite.Init(0, config.CreateDeclarations("hcde", true));
        Assert.Equal(19, lite.Map.Count);
        Assert.Null(lite.Find("midi_config"));
        Assert.Null(lite.Find("timidity_modulation_wheel"));
        Assert.Equal("hcde", lite.Find("timidity_config")?.GenericString);
    }

    [Fact]
    public void ForwardsAliasesAndStoresNormalizedValuesBeforeRestart()
    {
        var song = new Song(14);
        var backend = new Capture { Restart = true };
        var cvars = new VmCCvars1383Slice { UseCallback = true };
        var restarts = new List<(int Device, string? Value)>();
        var config = new VmMusicSynthConfig1436Slice(backend, () => song, () => false,
            device => restarts.Add((device, cvars.Find("midi_voices")?.GenericString)));
        cvars.Init(0, config.CreateDeclarations("hcde", false));

        backend.IntegerResult = 32;
        var voices = cvars.Find("midi_voices")!;
        cvars.ForceSet(voices, "999", Kind.Int, false);
        Assert.Equal(("gus_midi_voices", song, 999), Assert.Single(backend.Calls));
        Assert.Equal((-1, "32"), Assert.Single(restarts));
        Assert.Equal("32", voices.SafeValue);

        backend.Restart = false;
        backend.IntegerResult = -2;
        cvars.ForceSet(cvars.Find("midi_dmxgus")!, "true", Kind.Bool, false);
        Assert.Equal(("gus_dmxgus", song, 1), backend.Calls[^1]);
        Assert.Equal("true", cvars.Find("midi_dmxgus")?.GenericString);
        cvars.ForceSet(cvars.Find("midi_config")!, "bank.cfg", Kind.String, false);
        Assert.Equal(("gus_config", song, "bank.cfg"), backend.Calls[^1]);
        backend.FloatResult = 1.25f;
        cvars.ForceSet(cvars.Find("timidity_tempo_adjust")!, "4", Kind.Float, false);
        Assert.Equal(("timidity_tempo_adjust", song, 4f), backend.Calls[^1]);
        Assert.Equal("1.25", cvars.Find("timidity_tempo_adjust")?.GenericString);
        Assert.Single(restarts);
    }

    [Fact]
    public void FluidReplayGainForwardsDefaultWithoutOverwritingPreferenceOrRestarting()
    {
        var backend = new Capture { Restart = true, FloatResult = 0.75f };
        var replayGain = true;
        var restarts = new List<int>();
        var cvars = new VmCCvars1383Slice { UseCallback = true };
        var config = new VmMusicSynthConfig1436Slice(backend, () => null, () => replayGain, restarts.Add);
        cvars.Init(0, config.CreateDeclarations("hcde", false));
        var gain = cvars.Find("fluid_gain")!;
        cvars.ForceSet(gain, "1.25", Kind.Float, false);
        Assert.Equal(("fluid_gain", null, 0.5f), Assert.Single(backend.Calls));
        Assert.Equal("1.25", gain.SafeValue);
        Assert.Empty(restarts);

        replayGain = false;
        cvars.ForceSet(gain, "1.25", Kind.Float, false);
        Assert.Equal(("fluid_gain", null, 1.25f), backend.Calls[^1]);
        Assert.Equal("0.75", gain.SafeValue);
        Assert.Equal(-1, Assert.Single(restarts));
    }
}
