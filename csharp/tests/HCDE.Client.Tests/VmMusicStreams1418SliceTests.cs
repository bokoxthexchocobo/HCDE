using System.Runtime.InteropServices;
using System.Text.Json;
using static HCDE.Client.VmMusicStreams1418Slice;

namespace HCDE.Client.Tests;

public class VmMusicStreams1418SliceTests
{
    private static long Bits(float value) => BitConverter.SingleToUInt32Bits(value);
    private sealed class Stream(Capture owner, int id) : AudioStream
    {
        public int Id { get; } = id;
        public int Closed { get; private set; }
        public override void Play(bool looping, float volume) => owner.Trace.Add($"play:{Id}:{(looping ? 1 : 0)}:{Bits(volume)}");
        public override void Stop() => owner.Trace.Add("stop:" + Id);
        public override void SetPaused(bool paused)
        {
            owner.Trace.Add($"pause:{Id}:{(paused ? 1 : 0)}");
            if (owner.FailPause) throw new IOException("pause failed");
        }
        public override void Dispose() { Closed++; owner.Trace.Add("dispose:" + Id); }
    }
    private sealed class Capture
    {
        public List<string> Trace { get; } = [];
        public List<Request> Requests { get; } = [];
        public List<Stream> Streams { get; } = [];
        public VmMusicStreams1418Slice Scene { get; }
        public StreamInfo Info { get; set; }
        public float Relative { get; private set; }
        public bool FillResult { get; set; }
        public bool FailPause { get; set; }
        public bool FailStopMusic { get; set; }
        public Capture(JsonElement? options = null)
        {
            bool B(string key, bool fallback = true) => options is { } c ? c.GetProperty(key).GetBoolean() : fallback;
            int I(string key, int fallback = 0) => options is { } c ? c.GetProperty(key).GetInt32() : fallback;
            float F(string key, float fallback = 0) => options is { } c ? c.GetProperty(key).GetSingle() : fallback;
            Relative = F("relative", 1.25f); FillResult = B("fill");
            Info = new(I("buffer", 16), I("fmtrate", 44100), (SampleType)I("sample", 2), (Channels)I("fmtchannels", 1));
            Scene = new(new Host {
                CreateStream = request => {
                    Requests.Add(request);
                    Trace.Add($"create:{(request.UserData is null ? "music" : "custom")}:{request.BufferSize}:{(int)request.SampleType}:{(int)request.Channels}:{request.SampleRate}:{(request.UserData is null ? 0 : 5)}");
                    if (!B("create")) return null;
                    var stream = new Stream(this, Streams.Count + 1); Streams.Add(stream); return stream;
                },
                GetStreamInfo = song => { Trace.Add("info:" + song.Id); return Info; },
                Fill = Fill,
                StopSong = song => Trace.Add("song:stop:" + song.Id),
                StartSong = (song, subsong, loop) => { Trace.Add($"song:start:{song.Id}:{subsong}:{(loop ? 1 : 0)}"); return B("start"); },
                PauseSong = song => Trace.Add("song:pause:" + song.Id), ResumeSong = song => Trace.Add("song:resume:" + song.Id),
                FluidGainCallback = () => Trace.Add("cvar:fluid"), ModGainCallback = () => Trace.Add("cvar:mod"),
                MusicVolumeCallback = () => Trace.Add("cvar:volume"), RelativeVolume = () => Relative,
                SetRelativeVolume = value => { Relative = value; Trace.Add("relative:" + Bits(value)); },
                LastError = () => { Trace.Add("last-error"); return options is { } c ? c.GetProperty("error").GetString() : "backend failed"; },
                StopMusic = force => { Trace.Add("music:stop:" + (force ? 1 : 0)); if (FailStopMusic) throw new IOException("stop failed"); },
                Debug = text => Trace.Add("debug:" + text)
            }) {
                PlayingSong = B("handle") ? new(1) : null, IsFloat = Info.SampleType == SampleType.Float32,
                MusicVolume = F("volume", 0.5f), SavedRelativeVolume = F("saved", 0.5f), UseReplayGain = B("replay", false)
            };
        }
        private bool Fill(Song song, Span<byte> buffer)
        {
            Trace.Add($"fill:{song.Id}:{buffer.Length}");
            float[] floats = [-2, 0.5f, 1.25f, BitConverter.UInt32BitsToSingle(0x80000000), 32768, 0.000001f];
            short[] integers = [-32768, -12345, 0, 1, 12345, 32767];
            var bytes = Scene.IsFloat ? MemoryMarshal.AsBytes(floats.AsSpan()) : MemoryMarshal.AsBytes(integers.AsSpan());
            for (var i = 0; i < buffer.Length; i++) buffer[i] = bytes[i % bytes.Length];
            return FillResult;
        }
    }
    private static bool CustomCallback(AudioStream stream, Span<byte> buffer, object? userData) => userData is not null;

    [Fact]
    public void PcmAndStreamLifecycleMatchTwentyEightExtractedNativeCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures/music-streams1418-native.json")));
        var cases = fixture.RootElement.GetProperty("cases"); var expected = fixture.RootElement.GetProperty("expected");
        Assert.Equal(28, cases.GetArrayLength());
        for (var i = 0; i < cases.GetArrayLength(); i++)
        {
            var c = cases[i]; var e = expected[i]; var capture = new Capture(c); var scene = capture.Scene; var token = new object();
            var first = scene.CreateCustomStream(c.GetProperty("size").GetUInt64(), c.GetProperty("rate").GetInt32(), c.GetProperty("channels").GetInt32(), c.GetProperty("customfloat").GetBoolean(), CustomCallback, token);
            scene.PauseAllCustomStreams(true); scene.PauseAllCustomStreams(true);
            var second = scene.CreateCustomStream(32, 22050, 2, false, CustomCallback, token);
            scene.PauseAllCustomStreams(true); scene.PauseAllCustomStreams(false); scene.StopCustomStream(first);
            scene.PauseAllCustomStreams(true); scene.StopCustomStream(second); scene.StopCustomStream(null);
            var started = scene.StartMusicPlaying(new(1), c.GetProperty("loop").GetBoolean(), c.GetProperty("rel").GetSingle(), c.GetProperty("subsong").GetInt32());
            scene.CreateStream(); scene.PauseMusic(); scene.PauseMusic(); scene.ResumeMusic(); scene.ResumeMusic();
            bool? written = null; var bytes = "";
            if (c.GetProperty("handle").GetBoolean())
            {
                var buffer = Enumerable.Repeat((byte)170, c.GetProperty("length").GetInt32()).ToArray();
                written = scene.FillStream(first!, buffer, null); bytes = Convert.ToHexString(buffer).ToLowerInvariant();
            }
            capture.Info = capture.Info with { BufferSize = c.GetProperty("second").GetInt32() };
            scene.CreateStream(); scene.PauseMusic(); scene.ResetMusic(); scene.StopStream(); scene.StopStream();
            Assert.Equal(e.GetProperty("trace").EnumerateArray().Select(s => s.GetString()), capture.Trace);
            Assert.Equal(e.GetProperty("state").EnumerateArray().Select(s => s.GetInt64()),
                new long[] { scene.MusicPaused ? 1 : 0, scene.IsFloat ? 1 : 0, Bits(capture.Relative), Bits(scene.SavedRelativeVolume), scene.CustomStreams.Count, scene.MusicStream is null ? 0 : 1 });
            Assert.Equal(e.GetProperty("started").GetBoolean(), started);
            var nativeWritten = e.GetProperty("written"); Assert.Equal(nativeWritten.ValueKind == JsonValueKind.Null ? (bool?)null : nativeWritten.GetBoolean(), written);
            Assert.Equal(e.GetProperty("bytes").GetString(), bytes);
            Assert.All(capture.Streams, stream => Assert.Equal(1, stream.Closed));
        }
    }

    [Fact]
    public void CustomRequestRetainsCallbackAndUserDataAndRejectsUnsupportedChannels()
    {
        var c = new Capture(); var token = new object(); StreamCallback callback = CustomCallback;
        Assert.Null(c.Scene.CreateCustomStream(64, 44100, 3, true, callback, token)); Assert.Empty(c.Requests);
        var stream = c.Scene.CreateCustomStream(64, 44100, 1, true, callback, token);
        var request = Assert.Single(c.Requests); Assert.Same(callback, request.Callback); Assert.Same(token, request.UserData);
        Assert.True(request.Callback(stream!, Span<byte>.Empty, request.UserData)); c.Scene.StopCustomStream(stream);
    }

    [Fact]
    public void RegisteredMusicCallbackFillsPcmAndClearsOddLengthOnBackendFailure()
    {
        var c = new Capture(); c.Scene.CreateStream(); var request = Assert.Single(c.Requests);
        Assert.Equal(SampleType.Float32, request.SampleType); Assert.Null(request.UserData);
        c.FillResult = false; var bytes = Enumerable.Repeat((byte)0xaa, 7).ToArray();
        Assert.False(request.Callback(c.Scene.MusicStream!, bytes, request.UserData)); Assert.Equal(new byte[7], bytes);
        c.Scene.StopStream();
    }

    [Fact]
    public void ReplacementDeletesOldStreamWithoutStoppingAndZeroBufferRetainsCurrentStream()
    {
        var c = new Capture(); c.Scene.CreateStream(); var old = Assert.IsType<Stream>(c.Scene.MusicStream);
        c.Trace.Clear(); c.Scene.CreateStream();
        Assert.Equal(1, old.Closed); Assert.DoesNotContain("stop:" + old.Id, c.Trace);
        Assert.True(c.Trace.FindIndex(s => s.StartsWith("create:")) < c.Trace.IndexOf("dispose:" + old.Id));
        var current = c.Scene.MusicStream; c.Info = c.Info with { BufferSize = 0 }; c.Scene.CreateStream();
        Assert.Same(current, c.Scene.MusicStream); c.Scene.StopStream();
    }

    [Fact]
    public void PauseFailureDoesNotCommitPausedStateAndResetFailureRetainsIt()
    {
        var c = new Capture(); c.Scene.CreateStream(); c.FailPause = true;
        Assert.Throws<IOException>(() => c.Scene.PauseMusic()); Assert.False(c.Scene.MusicPaused);
        c.FailPause = false; c.Scene.PauseMusic(); Assert.True(c.Scene.MusicPaused);
        c.FailStopMusic = true; Assert.Throws<IOException>(() => c.Scene.ResetMusic()); Assert.True(c.Scene.MusicPaused);
        c.FailStopMusic = false; c.Scene.ResetMusic(); Assert.False(c.Scene.MusicPaused); c.Scene.StopStream();
    }

    [Fact]
    public void NewCustomStreamsAreNotRetroactivelyPausedByUnchangedPauseRequest()
    {
        var c = new Capture(); c.Scene.PauseAllCustomStreams(true);
        var stream = c.Scene.CreateCustomStream(16, 44100, 1, false, CustomCallback, new object()); c.Trace.Clear();
        c.Scene.PauseAllCustomStreams(true); Assert.Empty(c.Trace);
        c.Scene.PauseAllCustomStreams(false); Assert.Equal(new[] { "pause:1:0" }, c.Trace); c.Scene.StopCustomStream(stream);
    }
}
