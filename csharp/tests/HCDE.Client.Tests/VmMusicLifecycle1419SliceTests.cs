using System.Text.Json;
using static HCDE.Client.VmMusicLifecycle1419Slice;
using Streams = HCDE.Client.VmMusicStreams1418Slice;
using FileHandle = HCDE.Client.VmSoundFontReaders1416Slice.FileHandle;

namespace HCDE.Client.Tests;

public class VmMusicLifecycle1419SliceTests
{
    private sealed class File(Capture owner, string id) : FileHandle
    {
        public string Id { get; } = id;
        public int Closed { get; private set; }
        public override void Dispose() { Closed++; owner.Trace.Add("file:close:" + Id); }
    }
    private sealed class Audio(Capture owner) : Streams.AudioStream
    {
        public int Closed { get; private set; }
        public override void Play(bool looping, float volume) => owner.Trace.Add($"play:1:{(looping ? 1 : 0)}:{BitConverter.SingleToUInt32Bits(volume)}");
        public override void Stop() { owner.Trace.Add("stop:1"); owner.Fail("streamstop"); }
        public override void SetPaused(bool paused) => owner.Trace.Add("pause:1:" + (paused ? 1 : 0));
        public override void Dispose() { Closed++; owner.Trace.Add("dispose:1"); }
    }
    private sealed class Songs(Capture owner) : Playlist
    {
        public override int Count { get { owner.Trace.Add("playlist:count"); owner.Fail("count"); return owner.Items.Count; } }
        public override int Position { get { owner.Trace.Add("playlist:position"); return owner.Position; } }
        public override string? GetSong(int position)
        {
            owner.Trace.Add("playlist:song:" + position); return position >= 0 && position < owner.Items.Count ? owner.Items[position] : null;
        }
        public override int Advance()
        {
            owner.Position = owner.Items.Count == 0 ? 0 : (owner.Position + 1) % owner.Items.Count;
            owner.Trace.Add("playlist:next:" + owner.Position); return owner.Position;
        }
        public override int Backup()
        {
            owner.Position = owner.Items.Count == 0 ? 0 : (owner.Position + owner.Items.Count - 1) % owner.Items.Count;
            owner.Trace.Add("playlist:back:" + owner.Position); return owner.Position;
        }
        public override void Clear() { owner.Trace.Add("playlist:clear"); owner.Items.Clear(); owner.Position = 0; }
    }
    private sealed class Capture
    {
        private readonly JsonElement? options;
        public List<string> Trace { get; } = [];
        public List<string> Items { get; } = ["bad", "good", "last"];
        public HashSet<string> Playable { get; } = new(StringComparer.Ordinal) { "good" };
        public List<File> Files { get; } = [];
        public List<Audio> AudioStreams { get; } = [];
        public List<ChangeRequest> Changes { get; } = [];
        public VmMusicLifecycle1419Slice Engine { get; }
        public Streams StreamEngine { get; }
        public int Position { get; set; }
        public string Failure { get; set; } = "";
        public bool RuntimeFailure { get; set; } = true;
        public bool Thrown { get; private set; }
        public Action<string>? FailureHook { get; set; }
        public Action<ChangeRequest>? ChangeHook { get; set; }
        public Action? CloseHook { get; set; }
        public bool B(string key, bool fallback = true) => options is { } c ? c.GetProperty(key).GetBoolean() : fallback;
        public int I(string key, int fallback = 0) => options is { } c ? c.GetProperty(key).GetInt32() : fallback;
        public string S(string key, string fallback = "") => options is { } c ? c.GetProperty(key).GetString()! : fallback;
        public Capture(JsonElement? options = null)
        {
            this.options = options;
            if (options is { } c)
            {
                Items.Clear(); Items.AddRange(c.GetProperty("songs").EnumerateArray().Select(s => s.GetString()!));
                Playable.Clear(); Playable.UnionWith(c.GetProperty("playable").EnumerateArray().Select(s => s.GetString()!));
            }
            Position = I("position");
            StreamEngine = new(new Streams.Host {
                CreateStream = request => {
                    Trace.Add($"create:music:{request.BufferSize}:{(int)request.SampleType}:{(int)request.Channels}:{request.SampleRate}:0");
                    var audio = new Audio(this); AudioStreams.Add(audio); return audio;
                },
                GetStreamInfo = song => { Trace.Add("info:" + song.Id); return new(16, 44100, Streams.SampleType.Float32, Streams.Channels.Stereo); },
                Fill = (song, buffer) => { buffer.Clear(); return false; },
                StopSong = StopSong, StartSong = (song, sub, loop) => Playable.Contains("good"),
                PauseSong = song => Trace.Add("song:pause:" + song.Id),
                ResumeSong = song => { Trace.Add("song:resume:" + song.Id); Fail("resume"); },
                FluidGainCallback = () => Trace.Add("cvar:fluid"), ModGainCallback = () => Trace.Add("cvar:mod"),
                MusicVolumeCallback = () => Trace.Add("cvar:volume"), RelativeVolume = () => 1,
                SetRelativeVolume = value => Trace.Add("relative:" + BitConverter.SingleToUInt32Bits(value)),
                LastError = () => Failure, StopMusic = StopMusic, Debug = text => Trace.Add("debug:" + text)
            }) { PlayingSong = B("handle") ? new(1) : null };
            Engine = new(new Host {
                Streams = StreamEngine, Playlist = new Songs(this),
                MusicEnabled = () => B("enabled"), NoMusic = () => I("nomusic"),
                MusicVolume = () => options is { } c ? c.GetProperty("volume").GetSingle() : 1,
                FileExists = name => { Trace.Add("exists:" + name); return B("external", false); },
                OpenExternal = name => { Trace.Add("file:open:" + name); return B("read") ? NewFile("external:" + name) : null; },
                CheckMusicLump = name => { Trace.Add("lump:check:" + name); return I("fallback", 4); },
                LumpLength = lump => { Trace.Add("lump:length:" + lump); return options is { } c ? c.GetProperty("length").GetInt64() : 64; },
                ReopenLump = lump => { Trace.Add("lump:reopen:" + lump); return B("read") ? NewFile("lump:" + lump) : null; },
                Print = text => Trace.Add("print:" + text),
                ChangeMusic = request => {
                    Trace.Add($"change:{request.Name ?? "(null)"}:{request.Order}:{(request.Looping ? 1 : 0)}:{(request.Force ? 1 : 0)}");
                    Changes.Add(request); ChangeHook?.Invoke(request); Fail("change"); return request.Name is not null && Playable.Contains(request.Name);
                },
                UpdateSong = song => { Trace.Add("song:update:" + song.Id); Fail("update"); },
                IsPlaying = song => { Trace.Add("song:playing:" + song.Id); Fail("playing"); return B("playing", false); },
                IsMidi = song => { Trace.Add("song:midi:" + song.Id); Fail("midi"); return B("midi"); },
                StopSong = StopSong,
                CloseSong = song => { Trace.Add($"song:close:{song.Id}:{StreamEngine.PlayingSong?.Id ?? 0}"); CloseHook?.Invoke(); Fail("close"); }
            }) { Name = S("name", "old"), LastSong = S("last", "remember"), BaseOrder = I("order", 7), Looping = B("loop") };
            Engine.SetMusicCallbacks(new(Lookup, B("callback") ? name => { Trace.Add("find:" + name); return I("find", -1); } : null));
        }
        private static string Lookup(string name, ref int order) => name;
        private void StopSong(Streams.Song song) { Trace.Add("song:stop:" + song.Id); Fail("songstop"); }
        private void StopMusic(bool force) => Engine.StopMusic(force);
        private File NewFile(string id) { var file = new File(this, id); Files.Add(file); return file; }
        public void Fail(string stage)
        {
            FailureHook?.Invoke(stage);
            if (Thrown || Failure != stage) return;
            Thrown = true;
            if (RuntimeFailure) throw new BackendException("backend:" + stage);
            throw new InvalidOperationException("logic:" + stage);
        }
    }

    [Fact]
    public void LookupPlaylistAndSharedStreamLifecycleMatchThirtySixExtractedNativeCases()
    {
        using var fixture = JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures/music-lifecycle1419-native.json")));
        var cases = fixture.RootElement.GetProperty("cases"); var expected = fixture.RootElement.GetProperty("expected");
        Assert.Equal(36, cases.GetArrayLength());
        for (var i = 0; i < cases.GetArrayLength(); i++)
        {
            var c = cases[i]; var e = expected[i]; var capture = new Capture(c); var engine = capture.Engine; var streams = capture.StreamEngine;
            var enabled = engine.MusicEnabled(); var nullExists = engine.MusicExists(null); var exists = engine.MusicExists("probe"); string opened;
            using (var file = engine.OpenMusic("probe")) opened = file is null ? "" : Assert.IsType<File>(file).Id;
            if (c.GetProperty("stream").GetBoolean()) streams.CreateStream();
            if (c.GetProperty("paused").GetBoolean()) streams.PauseMusic();
            var before = engine.GetMusic(); capture.Failure = c.GetProperty("failure").GetString()!; capture.RuntimeFailure = c.GetProperty("runtime").GetBoolean();
            var started = false; var error = "";
            try
            {
                switch (c.GetProperty("op").GetString())
                {
                    case "stop": engine.StopMusic(c.GetProperty("force").GetBoolean()); break;
                    case "restart": engine.RestartMusic(); break;
                    case "midi": engine.MidiDeviceChanged(12); break;
                    case "update": engine.UpdateMusic(); break;
                    case "activate": engine.ActivatePlaylist(c.GetProperty("back").GetBoolean()); break;
                    case "start": started = engine.StartMusic("good"); break;
                    default: throw new InvalidOperationException("Unknown fixture operation");
                }
            }
            catch (Exception exception) when (exception is BackendException or InvalidOperationException) { error = exception.Message; }
            var after = engine.GetMusic();
            Assert.Equal(e.GetProperty("trace").EnumerateArray().Select(s => s.GetString()), capture.Trace);
            Assert.Equal(e.GetProperty("enabled").GetInt32(), enabled);
            Assert.Equal(e.GetProperty("exists")[0].GetBoolean(), nullExists); Assert.Equal(e.GetProperty("exists")[1].GetBoolean(), exists);
            Assert.Equal(e.GetProperty("opened").GetString(), opened);
            Assert.Equal(e.GetProperty("before")[0].GetString(), before.Name); Assert.Equal(e.GetProperty("before")[1].GetInt32(), before.Order);
            Assert.Equal(e.GetProperty("after")[0].GetString(), after.Name); Assert.Equal(e.GetProperty("after")[1].GetInt32(), after.Order);
            var state = e.GetProperty("state"); Assert.Equal(state[0].GetString(), engine.Name); Assert.Equal(state[1].GetString(), engine.LastSong);
            Assert.Equal(state.EnumerateArray().Skip(2).Select(s => s.GetInt32()), new[] {
                engine.BaseOrder, engine.Looping ? 1 : 0, streams.PlayingSong?.Id ?? 0, streams.MusicPaused ? 1 : 0,
                streams.MusicStream is null ? 0 : 1, capture.Position, capture.Items.Count });
            Assert.Equal(e.GetProperty("started").GetBoolean(), started); Assert.Equal(e.GetProperty("error").GetString(), error);
            streams.StopStream(); Assert.All(capture.Files, file => Assert.Equal(1, file.Closed));
            Assert.All(capture.AudioStreams, audio => Assert.Equal(1, audio.Closed));
        }
    }

    [Fact]
    public void RuntimeStopRecoveryClearsHandleBeforeCloseAndPreservesPreviousLastSong()
    {
        var c = new Capture { Failure = "songstop" }; c.Engine.StopMusic(true);
        Assert.Null(c.StreamEngine.PlayingSong); Assert.Equal("", c.Engine.Name); Assert.Equal("remember", c.Engine.LastSong);
        Assert.Equal("song:close:1:0", c.Trace[^1]); Assert.True(c.Thrown);
    }

    [Fact]
    public void FailureDuringRecoveryClosePropagatesAfterClearingHandle()
    {
        var c = new Capture { FailureHook = stage => { if (stage is "songstop" or "close") throw new BackendException(stage); } };
        Assert.Equal("close", Assert.Throws<BackendException>(() => c.Engine.StopMusic(true)).Message);
        Assert.Null(c.StreamEngine.PlayingSong); Assert.Equal("old", c.Engine.Name); Assert.Equal("remember", c.Engine.LastSong);
    }

    [Fact]
    public void OtherExceptionTypesPropagateWithoutEnteringRuntimeRecovery()
    {
        var c = new Capture { Failure = "songstop", RuntimeFailure = false };
        Assert.Throws<InvalidOperationException>(() => c.Engine.StopMusic(true));
        Assert.NotNull(c.StreamEngine.PlayingSong); Assert.Equal("old", c.Engine.Name);
        Assert.DoesNotContain(c.Trace, s => s.StartsWith("song:close:"));
    }

    [Fact]
    public void RestartClearsPendingSongBeforeChangeCallback()
    {
        var c = new Capture(); c.ChangeHook = request => Assert.Equal("", c.Engine.LastSong);
        c.Engine.RestartMusic(); Assert.Equal(new ChangeRequest("remember", 7, true, true), Assert.Single(c.Changes));
        Assert.Equal("", c.Engine.LastSong);
    }

    [Fact]
    public void PlaylistExhaustionVisitsOneCycleThenClearsAndReportsFailure()
    {
        var c = new Capture(); c.Playable.Clear(); c.Engine.ActivatePlaylist(false);
        Assert.Equal(3, c.Changes.Count); Assert.Empty(c.Items); Assert.Equal(0, c.Position);
        Assert.Equal("print:Cannot play anything in the playlist.\n", c.Trace[^1]);
    }

    [Fact]
    public void MissingFinderUsesDefaultAndStoredLookupCallbackKeepsIdentity()
    {
        var c = new Capture(); LookupFileName lookup = (string name, ref int order) => { order++; return name + ".mus"; };
        c.Engine.SetMusicCallbacks(new(lookup, null)); Assert.Same(lookup, c.Engine.MusicCallbacks.LookupFile);
        using var file = c.Engine.OpenMusic("probe"); Assert.NotNull(file);
        Assert.DoesNotContain(c.Trace, s => s.StartsWith("find:")); Assert.Contains("lump:check:probe", c.Trace);
    }
}
