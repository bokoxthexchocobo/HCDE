using Song = HCDE.Client.VmMusicStreams1418Slice.Song;
using FileHandle = HCDE.Client.VmSoundFontReaders1416Slice.FileHandle;
using CustomReader = HCDE.Client.VmMusicInit1415Slice.CustomReader;

namespace HCDE.Client;

/// <summary>Song switching and changemus/stopmus console behavior from music.cpp.</summary>
public sealed class VmMusicChange1420Slice
{
    public sealed record DeviceSetting(int Device, string Arguments);
    public sealed class Host
    {
        public required VmMusicLifecycle1419Slice Lifecycle { get; init; }
        public required VmMusicStreams1418Slice Streams { get; init; }
        public required VmMusicLifecycle1419Slice.Playlist Playlist { get; init; }
        public required Func<Song, bool> IsLooping { get; init; }
        public required Func<Song, int, bool> SetSubsong { get; init; }
        public required Func<Song, bool> IsPlaying { get; init; }
        public required Func<Song, int, bool, bool> StartSong { get; init; }
        public required Func<float> MusicVolume { get; init; }
        public required Func<bool> MusicEnabled { get; init; }
        public required Func<FileHandle, ReadOnlyMemory<byte>> ReadAll { get; init; }
        public required Action<FileHandle> Rewind { get; init; }
        public required Func<int, DeviceSetting?> MidiDevice { get; init; }
        public required Func<int, int?> ModPlayer { get; init; }
        public required Func<int, float?> VolumeOverride { get; init; }
        public required Action<string, int, string> CheckReplayGain { get; init; }
        // Successful wrapping takes file ownership, matching native GetMusicReader.
        public required Func<FileHandle, CustomReader> WrapReader { get; init; }
        public required Func<int> PreferredModPlayer { get; init; }
        public required Action<Song?, int> SetModPlayer { get; init; }
        public required Func<int> MidiDeviceCvar { get; init; }
        public required Func<CustomReader, int, string, Song?> OpenSong { get; init; }
        public required Func<string?> LastError { get; init; }
        public required Func<string, int> ParseOrder { get; init; }
        public required Action<string> Debug { get; init; }
        public required Action<string> Print { get; init; }
    }
    private readonly Host host;
    public VmMusicChange1420Slice(Host host)
    {
        ArgumentNullException.ThrowIfNull(host);
        this.host = host;
    }
    public bool ChangeMusic(string? name, int order = 0, bool looping = true, bool force = false)
    {
        var life = host.Lifecycle; var streams = host.Streams;
        host.Debug($"S_ChangeMusic enter musicname='{name ?? "(null)"}' order={order} looping={(looping ? 1 : 0)} force={(force ? 1 : 0)}");
        if (life.MusicEnabled() == 0) return false;
        if (!force && host.Playlist.Count != 0) return true;
        if (life.MusicCallbacks.LookupFile is { } lookup)
        {
            name = lookup(name!, ref order);
            host.Debug($"S_ChangeMusic after LookupFileName musicname='{name ?? "(null)"}'");
        }
        if (string.IsNullOrEmpty(name))
        {
            life.StopMusic(true); life.Name = string.Empty; life.LastSong = string.Empty; return true;
        }
        var song = streams.PlayingSong;
        if (life.Name.Length > 0 && song is not null && string.Equals(life.Name, name, StringComparison.OrdinalIgnoreCase) && host.IsLooping(song) == looping)
        {
            if (order != life.BaseOrder)
            {
                if (host.SetSubsong(song, order)) life.BaseOrder = order;
            }
            else if (!host.IsPlaying(song))
            {
                if (!host.StartSong(song, order, looping)) host.Print($"Unable to start {life.Name}: {host.LastError()}\n");
                streams.CreateStream();
            }
            return true;
        }
        if (name.StartsWith("file://", StringComparison.Ordinal)) name = name[7..];
        var reader = life.OpenMusic(name);
        if (reader is null) return false;
        var transferred = false;
        try
        {
            _ = host.ReadAll(reader); host.Rewind(reader);
            life.StopMusic(true);
            if (host.MusicVolume() <= 0 || !host.MusicEnabled())
            {
                life.Looping = looping; life.Name = name; life.BaseOrder = order; life.LastSong = name; return true;
            }
            var lump = life.MusicCallbacks.FindMusic?.Invoke(name) ?? -1;
            var device = host.MidiDevice(lump); var player = host.ModPlayer(lump); var volume = host.VolumeOverride(lump);
            if (volume is { } value) streams.MusicVolume = value;
            else host.CheckReplayGain(name, device?.Device ?? -1, device?.Arguments ?? string.Empty);
            var wrapped = host.WrapReader(reader); transferred = true;
            var modPlayer = player ?? host.PreferredModPlayer();
            host.SetModPlayer(streams.PlayingSong, modPlayer);
            var requestedDevice = device?.Device ?? -1; var arguments = device?.Arguments ?? string.Empty;
            host.Debug($"ZMusic_OpenSong music='{name}' lump={lump} requested_device={requestedDevice} args='{arguments}' snd_mididevice={host.MidiDeviceCvar()}");
            streams.PlayingSong = host.OpenSong(wrapped, requestedDevice, arguments);
            if (streams.PlayingSong is null)
            {
                var error = host.LastError();
                host.Debug($"ZMusic_OpenSong FAILED for '{name}': {error ?? "(no error)"}");
                host.Print($"Unable to load {life.Name}: {error ?? string.Empty}\n");
            }
            else host.Debug($"ZMusic_OpenSong OK handle=0x{streams.PlayingSong.Id:x} music='{name}'");
            life.Looping = looping; life.Name = name; life.BaseOrder = 0; life.LastSong = string.Empty;
            song = streams.PlayingSong;
            if (song is null) return false;
            if (!streams.StartMusicPlaying(song, looping, 1, order))
            {
                host.Print($"Unable to start {life.Name}: {host.LastError()}\n"); return false;
            }
            streams.CreateStream(); life.BaseOrder = order; return true;
        }
        finally { if (!transferred) reader.Dispose(); }
    }
    public void ChangeCommand(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var life = host.Lifecycle;
        if (life.MusicEnabled() == 0) { host.Print("Music is disabled\n"); return; }
        if (arguments.Count > 1)
        {
            host.Playlist.Clear(); ChangeMusic(arguments[1], arguments.Count > 2 ? host.ParseOrder(arguments[2]) : 0);
        }
        else host.Print(life.Name.Length > 0 ? $"currently playing {life.Name}\n" : "no music playing\n");
    }
    public void StopCommand()
    {
        host.Playlist.Clear(); host.Lifecycle.StopMusic(false); host.Lifecycle.LastSong = string.Empty;
    }
}
