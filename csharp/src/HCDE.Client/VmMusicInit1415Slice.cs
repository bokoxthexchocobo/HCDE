namespace HCDE.Client;

/// <summary>Music initialization, backend callbacks and MIDI source loading from audio/music/i_music.cpp.</summary>
public sealed class VmMusicInit1415Slice
{
    public enum EntryNamespace { Global, Music }
    public enum TextColor { Plain, Red, Yellow }
    public sealed record SoundFontInfo(string Filename);
    public sealed record CustomReader(int Id);
    public sealed record MidiSource(int Id);
    public sealed record SoundFontReader(Func<string, CustomReader?> OpenInterface, Action<string> AddPath, Action Close);
    public abstract class MusicReader : IDisposable
    {
        public abstract int Read(Span<byte> destination);
        public abstract int SeekRelative(int offset);
        public abstract ReadOnlyMemory<byte> ReadRemaining();
        public abstract void Dispose();
    }
    public sealed record Callbacks(Action<int, string> Message, Func<string, string> NicePath,
        Func<string, int, string?> PathForSoundFont, Func<string, int, SoundFontReader?> OpenSoundFont,
        Func<SoundFontReader, string, CustomReader?> OpenFile, Action<SoundFontReader, string> AddPath, Action<SoundFontReader> Close);
    public sealed class Host
    {
        public required Action InitSoundFonts { get; init; }
        public required Action ApplyMusicVolume { get; init; }
        public required Action ApplyMusicEnabled { get; init; }
        public required Action ApplyMidiDevice { get; init; }
        public required Action<Callbacks> SetCallbacks { get; init; }
        public required Func<string, Exception> FatalError { get; init; }
        public required Action<TextColor, string> Print { get; init; }
        public required Action<string> Debug { get; init; }
        public required Func<string, string> NicePath { get; init; }
        public required Func<string, int, SoundFontInfo?> FindSoundFont { get; init; }
        public required Func<string, int, SoundFontReader?> OpenSoundFont { get; init; }
        public required Func<string, EntryNamespace, int> CheckEntry { get; init; }
        public required Func<string, int> CheckFullName { get; init; }
        public required Func<int, ReadOnlyMemory<byte>> ReadFile { get; init; }
        public required Action<ReadOnlyMemory<byte>> SetGenMidi { get; init; }
        public required Action<ReadOnlyMemory<byte>> SetDmxGus { get; init; }
        public required Action<ReadOnlyMemory<byte>> SetWgOpn { get; init; }
        public required Action<float> ChangeRelativeSetting { get; init; }
        public required Func<string> CurrentSongName { get; init; }
        public required Func<int, MusicReader> OpenReader { get; init; }
        public required Func<ReadOnlyMemory<byte>, int> IdentifyMidi { get; init; }
        public required Func<ReadOnlyMemory<byte>, int, MidiSource?> CreateMidiSource { get; init; }
        public required Func<string> LastError { get; init; }
    }
    private readonly Host host;
    private readonly bool lite;
    private string nicePath = string.Empty;
    public int NoMusic { get; private set; }
    public float RelativeVolume { get; private set; } = 1;
    public VmMusicInit1415Slice(Host host, bool lite = false)
    {
        ArgumentNullException.ThrowIfNull(host);
        this.host = host; this.lite = lite;
    }

    public void Message(int severity, string message)
    {
        if (severity >= 666) throw host.FatalError(message);
        if (severity >= 100) host.Print(TextColor.Red, message + "\n");
        else if (severity >= 50) host.Print(TextColor.Yellow, message + "\n");
        else if (severity >= 10) host.Print(TextColor.Plain, message + "\n");
        else if (severity >= 1) host.Debug(message + "\n");
    }

    public string NicePath(string path)
    {
        nicePath = host.NicePath(path);
        return nicePath;
    }
    public string? PathForSoundFont(string name, int type) => host.FindSoundFont(name, type)?.Filename;
    public SoundFontReader? OpenSoundFont(string name, int type) => host.OpenSoundFont(name, type);
    public CustomReader? OpenSoundFontFile(SoundFontReader reader, string filename) => reader.OpenInterface(filename);
    public void AddSoundFontPath(SoundFontReader reader, string path) => reader.AddPath(path);
    public void CloseSoundFont(SoundFontReader reader) => reader.Close();

    public void SetupGenMidi()
    {
        var lump = host.CheckEntry("GENMIDI", EntryNamespace.Global);
        if (lump < 0)
        {
            host.Print(TextColor.Plain, "No GENMIDI lump found. OPL playback not available.\n");
            return;
        }
        var payload = VmMusicStartupData.GetGenMidiPayload(host.ReadFile(lump));
        if (payload is { } bank)
            host.SetGenMidi(bank[..(VmMusicGenMidiBank.InstrumentCount * VmMusicGenMidiBank.InstrumentSize)]);
    }
    public void SetupWgOpn()
    {
        var lump = host.CheckFullName("xg.wopn");
        if (lump < 0) return;
        host.SetWgOpn(host.ReadFile(lump));
    }
    public void SetupDmxGus()
    {
        var lump = host.CheckEntry("DMXGUSC", EntryNamespace.Global);
        if (lump < 0) lump = host.CheckEntry("DMXGUS", EntryNamespace.Global);
        if (lump < 0) return;
        host.SetDmxGus(host.ReadFile(lump));
    }

    public void InitMusic(int musicState)
    {
        host.InitSoundFonts();
        host.ApplyMusicVolume();
        host.ApplyMusicEnabled();
        NoMusic = musicState;
        host.ApplyMidiDevice();
        host.SetCallbacks(new(Message, NicePath, PathForSoundFont, OpenSoundFont, OpenSoundFontFile, AddSoundFontPath, CloseSoundFont));
        if (!lite)
        {
            SetupGenMidi();
            SetupDmxGus();
            SetupWgOpn();
        }
    }

    public void SetRelativeVolume(float volume)
    {
        RelativeVolume = volume;
        host.ChangeRelativeSetting(volume);
        host.ApplyMusicVolume();
    }
    public void SetMusicVolume(double factor)
    {
        factor = Math.Clamp(factor, 0, 2);
        SetRelativeVolume((float)factor);
    }

    public MidiSource? GetMidiSource(string filename)
    {
        var name = filename == "*" ? host.CurrentSongName() : filename;
        var lump = host.CheckEntry(name, EntryNamespace.Music);
        if (lump < 0) lump = host.CheckFullName(name);
        if (lump < 0)
        {
            host.Print(TextColor.Plain, $"Cannot find MIDI lump {name}.\n");
            return null;
        }
        using var reader = host.OpenReader(lump);
        var header = new byte[32];
        if (reader.Read(header) != 32 || reader.SeekRelative(-32) != 0)
        {
            host.Print(TextColor.Plain, $"Unable to read lump {name}\n");
            return null;
        }
        var type = host.IdentifyMidi(header);
        if (type == 0)
        {
            host.Print(TextColor.Plain, $"{name} is not MIDI-based.\n");
            return null;
        }
        var source = host.CreateMidiSource(reader.ReadRemaining(), type);
        if (source is null) host.Print(TextColor.Plain, $"Unable to open {name}: {host.LastError()}\n");
        return source;
    }
}
