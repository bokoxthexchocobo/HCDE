using System.Globalization;
using HCDE.Playsim;
using static HCDE.Client.VmCCvars1383Slice;

namespace HCDE.Client;

public sealed partial class VmMusicSynthConfig1436Slice
{
    private const int GameSetting = Archive | Virtual;

    /// <summary>Creates software synth and decoder CVar declarations for the selected ZMusic build.</summary>
    public IReadOnlyList<Decl> CreateAllDeclarations(string gameNameLowercase, bool lite)
    {
        var declarations = new List<Decl>();
        if (!lite) declarations.AddRange(CreateAdlDeclarations());
        declarations.AddRange(CreateDeclarations(gameNameLowercase, lite));
        declarations.AddRange(CreateOplDeclarations());
        if (!lite)
        {
            declarations.AddRange(CreateOpnDeclarations());
            declarations.AddRange(CreateWildMidiDeclarations());
        }
        declarations.AddRange(CreateDecoderDeclarations());
        return declarations;
    }

    private IReadOnlyList<Decl> CreateAdlDeclarations() =>
    [
        Integer("adl_chips_count", 6),
        Integer("adl_emulator_id", 0),
        Boolean("adl_run_at_pcm_rate", false),
        Boolean("adl_fullpan", true),
        Integer("adl_bank", 14, flags: GameSetting),
        Boolean("adl_use_custom_bank", false, flags: GameSetting),
        Boolean("adl_use_genmidi", false, flags: GameSetting),
        Text("adl_custom_bank", "", flags: GameSetting | SystemOnly),
        Integer("adl_volume_model", 0),
        Integer("adl_chan_alloc", 0),
        Boolean("adl_auto_arpeggio", false),
        Gain("adl_gain", 1f, 1f)
    ];

    private IReadOnlyList<Decl> CreateOplDeclarations() =>
    [
        Integer("opl_numchips", 2),
        Integer("opl_core", 0),
        Boolean("opl_fullpan", true),
        Gain("opl_gain", 1f, 1f)
    ];

    private IReadOnlyList<Decl> CreateOpnDeclarations() =>
    [
        Integer("opn_chips_count", 8),
        Integer("opn_emulator_id", 0),
        Boolean("opn_run_at_pcm_rate", false),
        Boolean("opn_fullpan", true),
        Boolean("opn_use_custom_bank", false),
        Text("opn_custom_bank", "", flags: SavedSetting),
        // Both OPN callbacks explicitly use the ADL backend keys in the native source.
        Integer("opn_volume_model", 0, "adl_volume_model"),
        Integer("opn_chan_alloc", -1, "adl_chan_alloc"),
        Boolean("opn_auto_arpeggio", false),
        Gain("opn_gain", 1f, 1f)
    ];

    private IReadOnlyList<Decl> CreateWildMidiDeclarations() =>
    [
        Text("wildmidi_config", ""),
        Boolean("wildmidi_reverb", false),
        Boolean("wildmidi_enhanced_resampling", true)
    ];

    private IReadOnlyList<Decl> CreateDecoderDeclarations() =>
    [
        Boolean("snd_midiprecache", false),
        Real("gme_stereodepth", 0f),
        Integer("snd_streambuffersize", 64),
        Integer("mod_samplerate", 0, apply: ApplyModuleSampleRate),
        Integer("mod_volramp", 2),
        Integer("mod_interp", 2),
        Boolean("mod_autochip", false),
        Integer("mod_autochip_size_force", 100),
        Integer("mod_autochip_size_scan", 500),
        Integer("mod_autochip_scan_threshold", 12),
        Gain("mod_dumb_mastervolume", 1f, 0.5f)
    ];

    private Decl Gain(string key, float initial, float replayGainValue) => Real(key, initial, cvar =>
    {
        if (useReplayGain())
        {
            // Keep the user preference and skip the restart signal from the replay gain override.
            backend.ChangeFloat(key, currentSong(), replayGainValue, out _);
        }
        else ApplyFloat(cvar, key);
    });

    private int ReadInteger(CVar cvar) =>
        conversion.ToInt(new() { Text = cvar.GenericString ?? "" }, VmCVarConvert1332.String);

    private void ApplyInteger(CVar cvar, string key, int requested)
    {
        var restart = backend.ChangeInteger(key, currentSong(), requested, out var actual);
        SetEffectiveValue(cvar, actual.ToString(CultureInfo.InvariantCulture), restart);
    }

    private void ApplyModuleSampleRate(CVar cvar)
    {
        var rate = ReadInteger(cvar);
        if (rate is 0 or 11025 or 22050 or 44100 or 48000)
            ApplyInteger(cvar, "mod_samplerate", rate);
        else
            SetEffectiveValue(cvar, "0", false);
    }
}
