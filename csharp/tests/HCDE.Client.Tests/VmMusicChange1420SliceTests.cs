using System.Globalization;
using System.Text.Json;
using static HCDE.Client.VmMusicChange1420Slice;
using Streams = HCDE.Client.VmMusicStreams1418Slice;
using Life = HCDE.Client.VmMusicLifecycle1419Slice;
using FileHandle = HCDE.Client.VmSoundFontReaders1416Slice.FileHandle;

namespace HCDE.Client.Tests;

public class VmMusicChange1420SliceTests
{
    private static long Bits(float value) => BitConverter.SingleToUInt32Bits(value);
    private sealed class File(Capture owner, string id) : FileHandle
    {
        public string Id { get; } = id;
        public int Closed { get; private set; }
        public override void Dispose() { Closed++; owner.Trace.Add("file:close:" + Id); }
    }
    private sealed class Audio(Capture owner, int id) : Streams.AudioStream
    {
        public int Closed { get; private set; }
        public override void Play(bool loop, float volume) => owner.Trace.Add($"play:{id}:{(loop ? 1 : 0)}:{Bits(volume)}");
        public override void Stop() => owner.Trace.Add("stop:" + id);
        public override void SetPaused(bool paused) => owner.Trace.Add($"pause:{id}:{(paused ? 1 : 0)}");
        public override void Dispose() { Closed++; owner.Trace.Add("dispose:" + id); }
    }
    private sealed class Playlist(Capture owner) : Life.Playlist
    {
        public override int Count { get { owner.Trace.Add("playlist:count"); return owner.Items.Count; } }
        public override int Position => 0;
        public override string? GetSong(int position) => position >= 0 && position < owner.Items.Count ? owner.Items[position] : null;
        public override int Advance() => owner.Items.Count == 0 ? 0 : 1 % owner.Items.Count;
        public override int Backup() => owner.Items.Count == 0 ? 0 : owner.Items.Count - 1;
        public override void Clear() { owner.Trace.Add("playlist:clear"); owner.Items.Clear(); }
    }
    private sealed class Capture
    {
        private readonly JsonElement? options;
        private File? ownedFile;
        public List<string> Trace { get; } = [];
        public List<string> Items { get; } = [];
        public List<File> Files { get; } = [];
        public List<Audio> AudioStreams { get; } = [];
        public Streams StreamEngine { get; }
        public Life Lifecycle { get; }
        public VmMusicChange1420Slice Scene { get; }
        public bool Enabled { get; set; }
        public bool StartSuccess { get; set; }
        public float Relative { get; private set; } = 1.25f;
        public string Failure { get; set; } = "";
        public bool B(string key, bool fallback = true) => options is { } c ? c.GetProperty(key).GetBoolean() : fallback;
        public int I(string key, int fallback = 0) => options is { } c ? c.GetProperty(key).GetInt32() : fallback;
        public string S(string key, string fallback = "") => options is { } c ? c.GetProperty(key).GetString()! : fallback;
        public Capture(JsonElement? options = null)
        {
            this.options = options; Enabled = B("enabled"); StartSuccess = B("start");
            if (options is { } data) Items.AddRange(data.GetProperty("songs").EnumerateArray().Select(s => s.GetString()!));
            StreamEngine = new(new Streams.Host {
                CreateStream = request => {
                    Trace.Add($"create:music:{request.BufferSize}:{(int)request.SampleType}:{(int)request.Channels}:{request.SampleRate}:0");
                    if (!B("create")) return null;
                    var stream = new Audio(this, AudioStreams.Count + 1); AudioStreams.Add(stream); return stream;
                },
                GetStreamInfo = song => { Trace.Add("info:" + song.Id); return new(16, 44100, Streams.SampleType.Float32, Streams.Channels.Stereo); },
                Fill = (song, buffer) => { buffer.Clear(); return false; },
                StopSong = song => Trace.Add("song:stop:" + song.Id), StartSong = StartSong,
                PauseSong = song => Trace.Add("song:pause:" + song.Id), ResumeSong = song => Trace.Add("song:resume:" + song.Id),
                FluidGainCallback = () => Trace.Add("cvar:fluid"), ModGainCallback = () => Trace.Add("cvar:mod"), MusicVolumeCallback = () => Trace.Add("cvar:volume"),
                RelativeVolume = () => Relative, SetRelativeVolume = value => { Relative = value; Trace.Add("relative:" + Bits(value)); },
                LastError = LastError, StopMusic = StopMusic, Debug = text => Trace.Add("debug:" + text)
            }) { PlayingSong = B("handle") ? new(1) : null, MusicVolume = 0.75f, SavedRelativeVolume = 0.5f };
            var playlist = new Playlist(this);
            Lifecycle = new(new Life.Host {
                Streams = StreamEngine, Playlist = playlist, MusicEnabled = () => Enabled, NoMusic = () => I("nomusic"), MusicVolume = MusicVolume,
                FileExists = name => { Trace.Add("exists:" + name); return B("external"); },
                OpenExternal = name => { Trace.Add("file:open:" + name); return B("read") ? NewFile("external:" + name) : null; },
                CheckMusicLump = name => { Trace.Add("lump:check:" + name); return I("fallback", 4); },
                LumpLength = id => { Trace.Add("lump:length:" + id); return options is { } c ? c.GetProperty("length").GetInt64() : 64; },
                ReopenLump = id => { Trace.Add("lump:reopen:" + id); return B("read") ? NewFile("lump:" + id) : null; },
                Print = text => Trace.Add("print:" + text), ChangeMusic = Change,
                UpdateSong = song => Trace.Add("song:update:" + song.Id), IsPlaying = IsPlaying, IsMidi = song => song.Id > 0,
                StopSong = song => Trace.Add("song:stop:" + song.Id), CloseSong = song => Trace.Add($"song:close:{song.Id}:{StreamEngine.PlayingSong?.Id ?? 0}")
            }) { Name = S("name", "old"), LastSong = S("last", "remember"), BaseOrder = I("base", 7), Looping = B("oldloop") };
            Lifecycle.SetMusicCallbacks(new(B("lookup", false) ? Lookup : null,
                B("callback") ? name => { Trace.Add("find:" + name); return I("find", 4); } : null));
            Scene = new(new Host {
                Lifecycle = Lifecycle, Streams = StreamEngine, Playlist = playlist,
                IsLooping = song => { Trace.Add("song:looping:" + song.Id); return B("oldloop"); },
                SetSubsong = (song, order) => { Trace.Add($"song:subsong:{song.Id}:{order}"); return B("subsong"); },
                IsPlaying = IsPlaying, StartSong = StartSong, MusicVolume = MusicVolume, MusicEnabled = () => Enabled,
                ReadAll = file => { var typed = Assert.IsType<File>(file); Trace.Add("reader:all:" + typed.Id); Fail("read"); return new byte[32]; },
                Rewind = file => { Trace.Add("reader:seek:" + Assert.IsType<File>(file).Id + ":0:0"); Fail("rewind"); if (B("disable", false)) Enabled = false; },
                MidiDevice = id => { Trace.Add("map:device:" + id); return B("device", false) ? new(4, "bank.sf2") : null; },
                ModPlayer = id => { Trace.Add("map:mod:" + id); return B("mod", false) ? 3 : null; },
                VolumeOverride = id => { Trace.Add("map:volume:" + id); return B("override", false) ? 0.25f : null; },
                CheckReplayGain = (name, device, arguments) => { Trace.Add($"replay:{name}:{device}:{arguments}"); Fail("replay"); StreamEngine.MusicVolume = 1.5f; },
                WrapReader = file => { Trace.Add("wrap:" + Assert.IsType<File>(file).Id); Fail("wrap"); ownedFile = Assert.IsType<File>(file); return new(42); },
                PreferredModPlayer = () => 7, SetModPlayer = (song, player) => Trace.Add($"setting:{song?.Id ?? 0}:{player}"), MidiDeviceCvar = () => -5,
                OpenSong = (reader, device, arguments) => {
                    Trace.Add($"open:{reader.Id}:{device}:{arguments}"); Assert.NotNull(ownedFile); ownedFile.Dispose(); ownedFile = null;
                    return B("open") ? new(2) : null;
                },
                LastError = LastError, ParseOrder = ParseOrder, Debug = text => Trace.Add("debug:" + text), Print = text => Trace.Add("print:" + text)
            });
        }
        private bool Change(Life.ChangeRequest request) => Scene.ChangeMusic(request.Name, request.Order, request.Looping, request.Force);
        private void StopMusic(bool force) => Lifecycle.StopMusic(force);
        private bool IsPlaying(Streams.Song song) { Trace.Add("song:playing:" + song.Id); return B("playing", false); }
        private bool StartSong(Streams.Song song, int order, bool loop) { Trace.Add($"song:start:{song.Id}:{order}:{(loop ? 1 : 0)}"); return StartSuccess; }
        private float MusicVolume() => options is { } c ? c.GetProperty("volume").GetSingle() : 1;
        private string? LastError() { Trace.Add("last-error"); return options is { } c ? c.GetProperty("error").GetString() : "backend failed"; }
        private string Lookup(string name, ref int order)
        {
            Trace.Add($"lookup:{name ?? "(null)"}:{order}"); order += I("delta");
            return options is { } c && c.GetProperty("mapped").ValueKind != JsonValueKind.Null ? c.GetProperty("mapped").GetString()! : name ?? "";
        }
        private File NewFile(string id) { var file = new File(this, id); Files.Add(file); return file; }
        private void Fail(string stage) { if (stage == Failure) throw new IOException(stage + " failed"); }
        private static int ParseOrder(string text)
        {
            var value = text.TrimStart(); var end = value.Length > 0 && value[0] is '+' or '-' ? 1 : 0;
            while (end < value.Length && char.IsAsciiDigit(value[end])) end++;
            return int.TryParse(value[..end], NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0;
        }
    }

    [Fact]
    public void SwitchingAndConsoleControlsMatchThirtyEightExtractedNativeCases()
    {
        using var fixture = JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures/music-change1420-native.json")));
        var cases = fixture.RootElement.GetProperty("cases"); var expected = fixture.RootElement.GetProperty("expected");
        Assert.Equal(38, cases.GetArrayLength());
        for (var i = 0; i < cases.GetArrayLength(); i++)
        {
            var c = cases[i]; var e = expected[i]; var capture = new Capture(c); var life = capture.Lifecycle; var streams = capture.StreamEngine;
            if (c.GetProperty("stream").GetBoolean()) streams.CreateStream();
            if (c.GetProperty("paused").GetBoolean()) streams.PauseMusic();
            bool? result = null;
            switch (c.GetProperty("op").GetString())
            {
                case "change": result = capture.Scene.ChangeMusic(c.GetProperty("request").GetString(), c.GetProperty("order").GetInt32(), c.GetProperty("loop").GetBoolean(), c.GetProperty("force").GetBoolean()); break;
                case "command": capture.Scene.ChangeCommand(c.GetProperty("args").EnumerateArray().Select(s => s.GetString()!).ToArray()); break;
                case "stop": capture.Scene.StopCommand(); break;
                default: throw new InvalidOperationException("Unknown fixture operation");
            }
            Assert.Equal(e.GetProperty("trace").EnumerateArray().Select(s => s.GetString()), capture.Trace);
            var nativeResult = e.GetProperty("result"); Assert.Equal(nativeResult.ValueKind == JsonValueKind.Null ? (bool?)null : nativeResult.GetBoolean(), result);
            var state = e.GetProperty("state"); Assert.Equal(state[0].GetString(), life.Name); Assert.Equal(state[1].GetString(), life.LastSong);
            Assert.Equal(state.EnumerateArray().Skip(2).Select(s => s.GetInt64()), new long[] {
                life.BaseOrder, life.Looping ? 1 : 0, streams.PlayingSong?.Id ?? 0, streams.MusicPaused ? 1 : 0, streams.MusicStream is null ? 0 : 1,
                Bits(streams.MusicVolume), Bits(capture.Relative), Bits(streams.SavedRelativeVolume), capture.Items.Count });
            streams.StopStream(); Assert.All(capture.Files, file => Assert.Equal(1, file.Closed)); Assert.All(capture.AudioStreams, stream => Assert.Equal(1, stream.Closed));
        }
    }

    [Theory]
    [InlineData("read")]
    [InlineData("rewind")]
    [InlineData("wrap")]
    [InlineData("replay")]
    public void FailureBeforeOwnershipTransferDisposesFileAndPropagates(string stage)
    {
        var c = new Capture { Failure = stage };
        Assert.Equal(stage + " failed", Assert.Throws<IOException>(() => c.Scene.ChangeMusic("new", force: true)).Message);
        Assert.Equal(1, Assert.Single(c.Files).Closed);
        if (stage is "read" or "rewind") { Assert.Equal("old", c.Lifecycle.Name); Assert.Equal(1, c.StreamEngine.PlayingSong!.Id); }
    }

    [Fact]
    public void NewSongStartFailureKeepsLoadedHandleAndLeavesBaseOrderZero()
    {
        var c = new Capture { StartSuccess = false };
        Assert.False(c.Scene.ChangeMusic("new", 9, true, true)); Assert.Equal(2, c.StreamEngine.PlayingSong!.Id);
        Assert.Equal("new", c.Lifecycle.Name); Assert.Equal(0, c.Lifecycle.BaseOrder); Assert.Null(c.StreamEngine.MusicStream);
        Assert.Equal("print:Unable to start new: backend failed\n", c.Trace[^1]);
    }

    [Fact]
    public void SameSongRestartFailureStillCreatesStreamAndReportsSuccess()
    {
        var c = new Capture { StartSuccess = false };
        Assert.True(c.Scene.ChangeMusic("OLD", 7, true, true)); Assert.Equal(1, c.StreamEngine.PlayingSong!.Id);
        Assert.NotNull(c.StreamEngine.MusicStream); Assert.Empty(c.Files);
        Assert.Contains("print:Unable to start old: backend failed\n", c.Trace); c.StreamEngine.StopStream();
    }

    [Fact]
    public void LifecycleStartAndConsoleStopUseTheRealSwitchController()
    {
        var c = new Capture(); Assert.True(c.Lifecycle.StartMusic("new")); Assert.Equal("new", c.Lifecycle.Name);
        Assert.Equal(2, c.StreamEngine.PlayingSong!.Id); Assert.False(c.Lifecycle.Looping);
        c.Scene.StopCommand(); Assert.Null(c.StreamEngine.PlayingSong); Assert.Null(c.StreamEngine.MusicStream);
        Assert.Equal("", c.Lifecycle.Name); Assert.Equal("", c.Lifecycle.LastSong);
    }
}
