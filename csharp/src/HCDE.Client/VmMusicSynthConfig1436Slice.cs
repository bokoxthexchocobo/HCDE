using System.Globalization;
using HCDE.Playsim;
using static HCDE.Client.VmCCvars1383Slice;
using Song = HCDE.Client.VmMusicStreams1418Slice.Song;

namespace HCDE.Client;

/// <summary>FluidSynth, GUS and TiMidity settings forwarded to ZMusic.</summary>
public sealed class VmMusicSynthConfig1436Slice(
    VmMusicSynthConfig1436Slice.Backend backend,
    Func<Song?> currentSong,
    Func<bool> useReplayGain,
    Action<int> midiDeviceChanged)
{
    private const int GlobalConfig = 1 << 10;
    private const int SystemOnly = 1 << 21;
    private const int SavedSetting = Archive | GlobalConfig | Virtual;
    private readonly VmCVarConvert1332 conversion = new();

    public abstract class Backend
    {
        public abstract bool ChangeInteger(string key, Song? song, int requested, out int actual);
        public abstract bool ChangeFloat(string key, Song? song, float requested, out float actual);
        public abstract bool ChangeString(string key, Song? song, string requested);
    }

    public IReadOnlyList<Decl> CreateDeclarations(string gameNameLowercase, bool lite)
    {
        List<Decl> declarations =
        [
            Text("fluid_lib", ""),
            Text("fluid_patchset", gameNameLowercase),
            Real("fluid_gain", 0.5f, ApplyFluidGain),
            Boolean("fluid_reverb", false),
            Boolean("fluid_chorus", false),
            Integer("fluid_voices", 128),
            Integer("fluid_interp", 1),
            Integer("fluid_samplerate", 0),
            Integer("fluid_threads", 1),
            Real("fluid_reverb_roomsize", 0.61f),
            Real("fluid_reverb_damping", 0.23f),
            Real("fluid_reverb_width", 0.76f),
            Real("fluid_reverb_level", 0.57f),
            Integer("fluid_chorus_voices", 3),
            Real("fluid_chorus_level", 1.2f),
            Real("fluid_chorus_speed", 0.3f),
            Real("fluid_chorus_depth", 8f),
            Integer("fluid_chorus_type", 0)
        ];
        if (!lite)
        {
            declarations.AddRange(
            [
                Text("midi_config", "", "gus_config"),
                Boolean("midi_dmxgus", false, "gus_dmxgus"),
                Text("gus_patchdir", ""),
                Integer("midi_voices", 32, "gus_midi_voices"),
                Integer("gus_memsize", 0),
                Boolean("timidity_modulation_wheel", true),
                Boolean("timidity_portamento", true),
                Integer("timidity_reverb", 0),
                Integer("timidity_reverb_level", 0),
                Integer("timidity_chorus", 0),
                Boolean("timidity_surround_chorus", false),
                Boolean("timidity_channel_pressure", false),
                Integer("timidity_lpf_def", 1),
                Boolean("timidity_temper_control", true),
                Boolean("timidity_modulation_envelope", true),
                Boolean("timidity_overlap_voice_allow", true),
                Boolean("timidity_drum_effect", false),
                Boolean("timidity_pan_delay", false),
                Real("timidity_drum_power", 1f),
                Integer("timidity_key_adjust", 0),
                Real("timidity_tempo_adjust", 1f),
                Real("timidity_min_sustain_time", 5000f)
            ]);
        }
        declarations.Add(Text("timidity_config", gameNameLowercase));
        return declarations;
    }

    private Decl Text(string name, string initial, string? key = null) => new()
    {
        Name = name,
        Type = Kind.String,
        StringDefault = initial,
        Flags = SavedSetting | SystemOnly,
        Callback = (cvar, _) =>
        {
            if (backend.ChangeString(key ?? name, currentSong(), cvar.GenericString ?? ""))
                midiDeviceChanged(-1);
        }
    };

    private Decl Boolean(string name, bool initial, string? key = null) => new()
    {
        Name = name,
        Type = Kind.Bool,
        BoolDefault = initial,
        Flags = SavedSetting,
        Callback = (cvar, _) =>
        {
            var requested = conversion.ToBool(new() { Text = cvar.GenericString ?? "" }, VmCVarConvert1332.String);
            var restart = backend.ChangeInteger(key ?? name, currentSong(), requested ? 1 : 0, out var actual);
            SetEffectiveValue(cvar, actual != 0 ? "true" : "false", restart);
        }
    };

    private Decl Integer(string name, int initial, string? key = null) => new()
    {
        Name = name,
        Type = Kind.Int,
        IntDefault = initial,
        Flags = SavedSetting,
        Callback = (cvar, _) =>
        {
            var requested = conversion.ToInt(new() { Text = cvar.GenericString ?? "" }, VmCVarConvert1332.String);
            var restart = backend.ChangeInteger(key ?? name, currentSong(), requested, out var actual);
            SetEffectiveValue(cvar, actual.ToString(CultureInfo.InvariantCulture), restart);
        }
    };

    private Decl Real(string name, float initial, Action<CVar>? apply = null) => new()
    {
        Name = name,
        Type = Kind.Float,
        FloatDefault = initial,
        Flags = SavedSetting,
        Callback = (cvar, _) =>
        {
            if (apply is null) ApplyFloat(cvar, name);
            else apply(cvar);
        }
    };

    private void ApplyFluidGain(CVar cvar)
    {
        if (useReplayGain())
        {
            // Leave the archived user preference in place while replay gain is active.
            backend.ChangeFloat("fluid_gain", currentSong(), 0.5f, out _);
            return;
        }
        ApplyFloat(cvar, "fluid_gain");
    }

    private void ApplyFloat(CVar cvar, string key)
    {
        var requested = conversion.ToFloat(new() { Text = cvar.GenericString ?? "" }, VmCVarConvert1332.String);
        var restart = backend.ChangeFloat(key, currentSong(), requested, out var actual);
        SetEffectiveValue(cvar, actual.ToString(CultureInfo.InvariantCulture), restart);
    }

    private void SetEffectiveValue(CVar cvar, string value, bool restart)
    {
        cvar.ValueText = value;
        cvar.GenericString = value;
        if (restart) midiDeviceChanged(-1);
    }
}
