using Song = HCDE.Client.VmMusicStreams1418Slice.Song;
using FileHandle = HCDE.Client.VmSoundFontReaders1416Slice.FileHandle;

namespace HCDE.Client;

/// <summary>Music lookup, playlist advancement and stop/restart lifecycle from music.cpp.</summary>
public sealed class VmMusicLifecycle1419Slice
{
    public sealed class BackendException(string message) : Exception(message);
    public delegate string LookupFileName(string name, ref int order);
    public sealed record Callbacks(LookupFileName? LookupFile, Func<string, int>? FindMusic);
    public sealed record ChangeRequest(string? Name, int Order, bool Looping, bool Force);
    public sealed record CurrentMusic(string? Name, int Order);
    public abstract class Playlist
    {
        public abstract int Count { get; }
        public abstract int Position { get; }
        public abstract string? GetSong(int position);
        public abstract int Advance();
        public abstract int Backup();
        public abstract void Clear();
    }
    public sealed class Host
    {
        public required VmMusicStreams1418Slice Streams { get; init; }
        public required Playlist Playlist { get; init; }
        public required Func<bool> MusicEnabled { get; init; }
        public required Func<int> NoMusic { get; init; }
        public required Func<float> MusicVolume { get; init; }
        public required Func<string, bool> FileExists { get; init; }
        public required Func<string, FileHandle?> OpenExternal { get; init; }
        public required Func<string, int> CheckMusicLump { get; init; }
        public required Func<int, long> LumpLength { get; init; }
        public required Func<int, FileHandle?> ReopenLump { get; init; }
        public required Action<string> Print { get; init; }
        public required Func<ChangeRequest, bool> ChangeMusic { get; init; }
        public required Action<Song> UpdateSong { get; init; }
        public required Func<Song, bool> IsPlaying { get; init; }
        public required Func<Song, bool> IsMidi { get; init; }
        public required Action<Song> StopSong { get; init; }
        public required Action<Song> CloseSong { get; init; }
    }
    private readonly Host host;
    private Callbacks callbacks = new(null, null);
    public string Name { get; set; } = string.Empty;
    public string LastSong { get; set; } = string.Empty;
    public int BaseOrder { get; set; }
    public bool Looping { get; set; }
    public Callbacks MusicCallbacks => callbacks;
    public VmMusicLifecycle1419Slice(Host host)
    {
        ArgumentNullException.ThrowIfNull(host);
        this.host = host;
    }
    // A missing managed callback has the native DefaultFindMusic result.
    private int FindMusic(string name) => callbacks.FindMusic?.Invoke(name) ?? -1;
    public FileHandle? OpenMusic(string name)
    {
        if (host.FileExists(name)) return host.OpenExternal(name);
        var lump = FindMusic(name);
        if (lump == -1) lump = host.CheckMusicLump(name);
        if (lump == -1) host.Print($"Music \"{name}\" not found\n");
        else if (host.LumpLength(lump) != 0) return host.ReopenLump(lump);
        return null;
    }
    public bool MusicExists(string? name)
    {
        if (name is null) return false;
        if (host.FileExists(name)) return true;
        var lump = FindMusic(name);
        if (lump == -1) lump = host.CheckMusicLump(name);
        return lump != -1 && host.LumpLength(lump) != 0;
    }
    public void SetMusicCallbacks(Callbacks value)
    {
        ArgumentNullException.ThrowIfNull(value);
        callbacks = value;
    }
    public int MusicEnabled() => host.MusicEnabled() && host.NoMusic() == 0 ? 1 : 0;
    public void UpdateMusic()
    {
        if (host.Streams.PlayingSong is null) return;
        host.UpdateSong(host.Streams.PlayingSong);
        if (host.IsPlaying(host.Streams.PlayingSong!)) return;
        if (host.Playlist.Count != 0)
        {
            host.Playlist.Advance(); ActivatePlaylist(false);
        }
        else StopMusic(true);
    }
    public void ActivatePlaylist(bool goBack)
    {
        var start = host.Playlist.Position;
        var position = start;
        StopMusic(true);
        while (!host.ChangeMusic(new(host.Playlist.GetSong(position), 0, false, true)))
        {
            position = goBack ? host.Playlist.Backup() : host.Playlist.Advance();
            if (position != start) continue;
            host.Playlist.Clear();
            host.Print("Cannot play anything in the playlist.\n"); return;
        }
    }
    public bool StartMusic(string? name) => host.ChangeMusic(new(name, 0, false, false));
    public void RestartMusic()
    {
        if (host.MusicVolume() <= 0) return;
        if (LastSong.Length > 0 && host.MusicEnabled())
        {
            var song = LastSong; LastSong = string.Empty;
            host.ChangeMusic(new(song, BaseOrder, Looping, true));
        }
        else StopMusic(true);
    }
    public void MidiDeviceChanged(int newDevice)
    {
        var song = host.Streams.PlayingSong;
        if (song is null || !host.IsMidi(song) || !host.IsPlaying(song)) return;
        var name = Name; var order = BaseOrder; var looping = Looping;
        StopMusic(true); host.ChangeMusic(new(name, order, looping, false));
    }
    public CurrentMusic GetMusic() => Name.Length > 0 ? new(Name, BaseOrder) : new(null, 0);
    public void StopMusic(bool force)
    {
        try
        {
            if (!(force || host.Playlist.Count == 0) || Name.Length == 0) return;
            if (host.Streams.PlayingSong is not null)
            {
                host.Streams.ResumeMusic(); host.Streams.StopStream();
                host.StopSong(host.Streams.PlayingSong!);
                var owned = host.Streams.PlayingSong!; host.Streams.PlayingSong = null; host.CloseSong(owned);
            }
            LastSong = Name; Name = string.Empty;
        }
        catch (BackendException)
        {
            if (host.Streams.PlayingSong is not null)
            {
                var owned = host.Streams.PlayingSong; host.Streams.PlayingSong = null; host.CloseSong(owned);
            }
            Name = string.Empty;
        }
    }
}
