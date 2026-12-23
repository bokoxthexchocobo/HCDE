using System.Runtime.InteropServices;

namespace HCDE.Client;

/// <summary>Custom/music streams, PCM conversion and pause/start lifecycle from music.cpp.</summary>
public sealed class VmMusicStreams1418Slice
{
    public enum SampleType { UInt8, Int16, Float32 }
    public enum Channels { Mono, Stereo }
    public sealed record Song(int Id);
    public sealed record StreamInfo(int BufferSize, int SampleRate, SampleType SampleType, Channels Channels);
    public delegate bool StreamCallback(AudioStream stream, Span<byte> buffer, object? userData);
    public delegate bool FillCallback(Song song, Span<byte> buffer);
    public sealed record Request(StreamCallback Callback, int BufferSize, SampleType SampleType,
        Channels Channels, int SampleRate, object? UserData);
    public abstract class AudioStream : IDisposable
    {
        public abstract void Play(bool looping, float volume);
        public abstract void Stop();
        public abstract void SetPaused(bool paused);
        public abstract void Dispose();
    }
    public sealed class Host
    {
        public required Func<Request, AudioStream?> CreateStream { get; init; }
        public required Func<Song, StreamInfo> GetStreamInfo { get; init; }
        public required FillCallback Fill { get; init; }
        public required Action<Song> StopSong { get; init; }
        public required Func<Song, int, bool, bool> StartSong { get; init; }
        public required Action<Song> PauseSong { get; init; }
        public required Action<Song> ResumeSong { get; init; }
        public required Action FluidGainCallback { get; init; }
        public required Action ModGainCallback { get; init; }
        public required Action MusicVolumeCallback { get; init; }
        public required Func<float> RelativeVolume { get; init; }
        public required Action<float> SetRelativeVolume { get; init; }
        public required Func<string?> LastError { get; init; }
        public required Action<bool> StopMusic { get; init; }
        public required Action<string> Debug { get; init; }
    }
    private readonly Host host;
    private readonly List<AudioStream> customStreams = [];
    private AudioStream? musicStream;
    private short[] convert = [];
    private bool customPaused;
    public Song? PlayingSong { get; set; }
    public bool IsFloat { get; set; }
    public float MusicVolume { get; set; } = 1;
    public float SavedRelativeVolume { get; set; } = 1;
    public bool UseReplayGain { get; set; }
    public bool MusicPaused { get; private set; }
    public IReadOnlyList<AudioStream> CustomStreams => customStreams.AsReadOnly();
    public AudioStream? MusicStream => musicStream;
    public VmMusicStreams1418Slice(Host host)
    {
        ArgumentNullException.ThrowIfNull(host);
        this.host = host;
    }
    public AudioStream? CreateCustomStream(ulong size, int sampleRate, int channels, bool floatSamples,
        StreamCallback callback, object? userData)
    {
        if (channels is not (1 or 2)) return null;
        var stream = host.CreateStream(new(callback, unchecked((int)size), floatSamples ? SampleType.Float32 : SampleType.Int16,
            channels == 1 ? Channels.Mono : Channels.Stereo, sampleRate, userData));
        if (stream is not null)
        {
            stream.Play(true, 1); customStreams.Add(stream);
        }
        return stream;
    }
    public void StopCustomStream(AudioStream? stream)
    {
        if (stream is null) return;
        stream.Stop();
        var index = customStreams.FindIndex(candidate => ReferenceEquals(candidate, stream));
        if (index >= 0) customStreams.RemoveAt(index);
        stream.Dispose();
    }
    public void PauseAllCustomStreams(bool paused)
    {
        if (customPaused == paused) return;
        customPaused = paused;
        foreach (var stream in customStreams) stream.SetPaused(paused);
    }
    public bool FillStream(AudioStream stream, Span<byte> buffer, object? userData)
    {
        var song = PlayingSong ?? throw new InvalidOperationException("Music stream has no active song.");
        bool written;
        var floats = MemoryMarshal.Cast<byte, float>(buffer);
        if (IsFloat)
        {
            written = host.Fill(song, buffer);
            if (MusicVolume != 1)
                for (var i = 0; i < floats.Length; i++) floats[i] *= MusicVolume;
        }
        else
        {
            Array.Resize(ref convert, buffer.Length / 2);
            written = host.Fill(song, MemoryMarshal.AsBytes(convert.AsSpan())[..(buffer.Length / 2)]);
            for (var i = 0; i < floats.Length; i++) floats[i] = convert[i] * MusicVolume * (1f / 32768f);
        }
        if (written) return true;
        buffer.Clear(); return false;
    }
    public void CreateStream()
    {
        var song = PlayingSong;
        if (song is null) return;
        var info = host.GetStreamInfo(song);
        IsFloat = info.SampleType == SampleType.Float32;
        var size = IsFloat ? info.BufferSize : unchecked(info.BufferSize * 2);
        host.Debug($"S_CreateStream handle=0x{song.Id:x} bufsize={size} sampleRate={info.SampleRate} channels={(int)info.Channels} isfloat={(IsFloat ? 1 : 0)}");
        if (size > 0)
        {
            var replacement = host.CreateStream(new(FillStream, size, SampleType.Float32, info.Channels, info.SampleRate, null));
            var previous = musicStream; musicStream = replacement; previous?.Dispose();
            host.Debug("S_CreateStream GSnd->CreateStream returned " + (musicStream is null ? "NULL" : "stream-ok"));
            musicStream?.Play(true, 1);
        }
        else host.Debug("S_CreateStream skipped (device handles its own output)");
    }
    public void PauseStream(bool paused) => musicStream?.SetPaused(paused);
    public void StopStream()
    {
        if (musicStream is null) return;
        musicStream.Stop(); var owned = musicStream; musicStream = null; owned.Dispose();
    }
    public bool StartMusicPlaying(Song song, bool loop, float relativeVolume, int subsong)
    {
        if (relativeVolume > 0 && !UseReplayGain)
        {
            var factor = host.RelativeVolume() / SavedRelativeVolume;
            SavedRelativeVolume = relativeVolume; host.SetRelativeVolume(SavedRelativeVolume * factor);
        }
        host.StopSong(song); host.FluidGainCallback(); host.ModGainCallback();
        if (!host.StartSong(song, subsong, loop))
        {
            var error = host.LastError();
            host.Debug($"ZMusic_Start FAILED handle=0x{song.Id:x} subsong={subsong} loop={(loop ? 1 : 0)} err={error ?? "(no error)"}");
            return false;
        }
        host.Debug($"ZMusic_Start OK handle=0x{song.Id:x} subsong={subsong} loop={(loop ? 1 : 0)}");
        host.MusicVolumeCallback(); return true;
    }
    public void PauseMusic()
    {
        if (PlayingSong is null || MusicPaused) return;
        host.PauseSong(PlayingSong); PauseStream(true); MusicPaused = true;
    }
    public void ResumeMusic()
    {
        if (PlayingSong is null || !MusicPaused) return;
        host.ResumeSong(PlayingSong); PauseStream(false); MusicPaused = false;
    }
    public void ResetMusic()
    {
        if (MusicPaused) host.StopMusic(true);
        MusicPaused = false;
    }
}
