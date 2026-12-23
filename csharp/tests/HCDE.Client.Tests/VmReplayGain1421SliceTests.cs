using System.Runtime.InteropServices;
using System.Text.Json;
using static HCDE.Client.VmReplayGain1421Slice;
using Streams = HCDE.Client.VmMusicStreams1418Slice;
using FileHandle = HCDE.Client.VmSoundFontReaders1416Slice.FileHandle;

namespace HCDE.Client.Tests;

public class VmReplayGain1421SliceTests
{
    private static long Bits(float value) => BitConverter.SingleToUInt32Bits(value);
    private sealed class File : FileHandle
    {
        public int Closed { get; private set; }
        public override void Dispose() => Closed++;
    }
    private sealed class OwnedReader(File file) : Reader
    {
        public int Closed { get; private set; }
        public override void Dispose() { Closed++; file.Dispose(); }
    }
    private sealed class Ini(Capture owner) : Config
    {
        private int position;
        public int Closed { get; private set; }
        public override bool SetSection(string name, bool create)
        {
            owner.Trace.Add($"config:section:{name}:{(create ? 1 : 0)}"); return owner.B(create ? "writesection" : "readsection");
        }
        public override (string Key, string Value)? Next()
        {
            owner.Trace.Add("config:next"); owner.Fail("configread");
            return position < owner.Settings.Count ? owner.Settings[position++] : null;
        }
        public override void SetValue(string key, string value) => owner.Trace.Add($"config:set:{key}={value}");
        public override void Write() { owner.Trace.Add("config:write"); owner.Fail("configwrite"); }
        public override void Dispose() { Closed++; owner.Trace.Add("config:close"); }
    }
    private sealed class Decode(Capture owner) : Decoder
    {
        private int fills;
        public int Closed { get; private set; }
        public override bool Start(int subsong, bool looping)
        {
            owner.Trace.Add($"song:start:2:{subsong}:{(looping ? 1 : 0)}"); return owner.B("start");
        }
        public override Streams.StreamInfo GetFormat()
        {
            owner.Trace.Add("info:2"); return new(owner.I("buffer", 16), owner.I("rate", 44100),
                (Streams.SampleType)owner.I("sample", 2), (Streams.Channels)owner.I("channels", 1));
        }
        public override bool Fill(Span<byte> buffer)
        {
            owner.Trace.Add("decode:fill:2:" + buffer.Length); owner.Fail("fill");
            if (fills++ >= owner.I("blocks", 2)) return false;
            float[] floats = [-1, 0.5f, 0.25f, -0.125f]; short[] integers = [-32768, 16384, 8192, -4096];
            var bytes = owner.I("sample", 2) == 2 ? MemoryMarshal.AsBytes(floats.AsSpan()) : MemoryMarshal.AsBytes(integers.AsSpan());
            for (var i = 0; i < buffer.Length; i++) buffer[i] = bytes[i % bytes.Length];
            return true;
        }
        public override void Dispose() { Closed++; owner.Trace.Add("decode:close:2"); }
    }
    private sealed class Measure(Capture owner) : Analyzer
    {
        public int Closed { get; private set; }
        public override int Initialize(int sampleRate) { owner.Trace.Add("analyzer:init:" + sampleRate); return owner.I("init", 1); }
        public override int Analyze(ReadOnlySpan<float> left, ReadOnlySpan<float> right, int channels)
        {
            owner.Trace.Add($"analyzer:samples:{channels}:" + string.Concat(left.ToArray().Select(v => Bits(v) + ",")) + ":" + string.Concat(right.ToArray().Select(v => Bits(v) + ",")));
            owner.Fail("analyze"); return owner.I("analyze", 1);
        }
        public override float TitleGain() { owner.Trace.Add("analyzer:gain"); return owner.Gain; }
        public override void Dispose() { Closed++; owner.Trace.Add("analyzer:close"); }
    }
    private sealed class Capture
    {
        private readonly JsonElement? options;
        public List<string> Trace { get; } = [];
        public List<(string Key, string Value)> Settings { get; } = [];
        public List<File> Files { get; } = [];
        public List<OwnedReader> Readers { get; } = [];
        public List<Ini> Configs { get; } = [];
        public List<Decode> Decoders { get; } = [];
        public List<Measure> Analyzers { get; } = [];
        public Streams StreamEngine { get; }
        public VmReplayGain1421Slice Scene { get; }
        public string Failure { get; set; } = "";
        public float Gain { get; set; }
        public bool B(string key, bool fallback = true) => options is { } c ? c.GetProperty(key).GetBoolean() : fallback;
        public int I(string key, int fallback = 0) => options is { } c ? c.GetProperty(key).GetInt32() : fallback;
        public string S(string key, string fallback = "") => options is { } c ? c.GetProperty(key).GetString()! : fallback;
        public Capture(JsonElement? options = null)
        {
            this.options = options; Gain = options is { } c ? c.GetProperty("gain").GetSingle() : 6;
            if (options is { } data)
                Settings.AddRange(data.GetProperty("settings").EnumerateArray().Select(e => (e[0].GetString()!, e[1].GetString()!)));
            StreamEngine = new(new Streams.Host {
                CreateStream = request => throw new InvalidOperationException("Replay analysis must not create a playback stream"),
                GetStreamInfo = song => throw new InvalidOperationException("Use the analysis decoder format"),
                Fill = (song, buffer) => throw new InvalidOperationException("Use the analysis decoder fill"),
                StopSong = song => Trace.Add("song:stop:" + song.Id), StartSong = (song, sub, loop) => B("start"),
                PauseSong = song => Trace.Add("song:pause:" + song.Id), ResumeSong = song => Trace.Add("song:resume:" + song.Id),
                FluidGainCallback = () => Trace.Add("cvar:fluid"), ModGainCallback = () => Trace.Add("cvar:mod"),
                MusicVolumeCallback = () => Trace.Add("cvar:volume"), RelativeVolume = () => 1,
                SetRelativeVolume = value => Trace.Add("relative:" + Bits(value)), LastError = () => Failure,
                StopMusic = force => Trace.Add("music:stop:" + (force ? 1 : 0)), Debug = text => Trace.Add("debug:" + text)
            }) { UseReplayGain = B("replay"), PlayingSong = B("handle") ? new(1) : null, MusicVolume = 0.75f };
            Scene = new(new Host {
                Streams = StreamEngine, FluidGainCallback = () => Trace.Add("cvar:fluid"), ModGainCallback = () => Trace.Add("cvar:mod"),
                CalculateMissing = () => B("calculate"),
                OpenMusic = name => {
                    Trace.Add("exists:" + name); Trace.Add("file:open:" + name);
                    if (!B("read")) return null;
                    var file = new File(); Files.Add(file); return file;
                },
                FileLength = file => { Trace.Add("reader:length:external:music"); Fail("length"); return 64; },
                WrapReader = file => { Trace.Add("wrap:external:music"); Fail("wrap"); var reader = new OwnedReader(Assert.IsType<File>(file)); Readers.Add(reader); return reader; },
                CacheKey = (reader, length, device, args) => { Trace.Add($"key:41:{length}:{device}:{args}"); Fail("key"); return S("hash", "KEY"); },
                OpenDecoder = (reader, device, args) => {
                    Trace.Add($"decode:open:41:{device}:{args}"); reader.Dispose();
                    if (!B("open")) return null;
                    var decoder = new Decode(this); Decoders.Add(decoder); return decoder;
                },
                CreateAnalyzer = () => { Trace.Add("analyzer:create"); var analyzer = new Measure(this); Analyzers.Add(analyzer); return analyzer; },
                AppDataPath = create => { Trace.Add("appdata:" + (create ? 1 : 0)); return S("path", "/data"); },
                OpenConfig = path => { Trace.Add("config:open:" + path); var config = new Ini(this); Configs.Add(config); return config; },
                Print = text => Trace.Add("print:" + text)
            }) { CurrentHash = S("currenthash", "old-hash") };
            if (options is { } seed)
                foreach (var entry in seed.GetProperty("seed").EnumerateArray()) Scene.Cache.Store(entry[0].GetString()!, entry[1].GetSingle());
        }
        public void Fail(string stage) { if (Failure == stage) throw new IOException(stage + " failed"); }
        public void AssertClosed()
        {
            Assert.All(Files, file => Assert.Equal(1, file.Closed)); Assert.All(Readers, reader => Assert.Equal(1, reader.Closed));
            Assert.All(Configs, config => Assert.Equal(1, config.Closed)); Assert.All(Decoders, decoder => Assert.Equal(1, decoder.Closed));
            Assert.All(Analyzers, analyzer => Assert.Equal(1, analyzer.Closed));
        }
    }

    [Fact]
    public void MeasurementPcmPersistenceAndCommandMatchThirtyTwoExtractedNativeCases()
    {
        using var fixture = JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures/replay-gain1421-native.json")));
        var cases = fixture.RootElement.GetProperty("cases"); var expected = fixture.RootElement.GetProperty("expected");
        Assert.Equal(32, cases.GetArrayLength());
        for (var i = 0; i < cases.GetArrayLength(); i++)
        {
            var c = cases[i]; var e = expected[i]; var capture = new Capture(c); var scene = capture.Scene;
            switch (c.GetProperty("op").GetString())
            {
                case "check": scene.CheckReplayGain("music", -1, "font"); if (c.GetProperty("repeat").GetBoolean()) scene.CheckReplayGain("music", -1, "font"); break;
                case "read": scene.ReadGains(); scene.ReadGains(); scene.SaveGains(); break;
                case "save": scene.SaveGains(); break;
                case "command": scene.SetGainCommand(c.GetProperty("args").EnumerateArray().Select(s => s.GetString()!).ToArray()); break;
                default: throw new InvalidOperationException("Unknown fixture operation");
            }
            Assert.Equal(e.GetProperty("trace").EnumerateArray().Select(s => s.GetString()), capture.Trace);
            Assert.Equal(e.GetProperty("volume").GetInt64(), Bits(capture.StreamEngine.MusicVolume));
            Assert.Equal(e.GetProperty("hash").GetString(), scene.CurrentHash);
            IReadOnlyList<KeyValuePair<string, string>> saved = [];
            scene.Cache.Save(entries => saved = entries); var cache = e.GetProperty("cache"); Assert.Equal(cache.GetArrayLength(), saved.Count);
            for (var n = 0; n < saved.Count; n++) { Assert.Equal(cache[n][0].GetString(), saved[n].Key); Assert.Equal(cache[n][1].GetString(), saved[n].Value); }
            capture.AssertClosed();
        }
    }

    [Theory]
    [InlineData("length")]
    [InlineData("wrap")]
    [InlineData("key")]
    [InlineData("fill")]
    [InlineData("analyze")]
    [InlineData("configwrite")]
    public void ServiceExceptionsPropagateAndCloseEveryOwnedResource(string stage)
    {
        var c = new Capture { Failure = stage };
        Assert.Equal(stage + " failed", Assert.Throws<IOException>(() => c.Scene.CheckReplayGain("music", -1, "font")).Message);
        c.AssertClosed();
    }

    [Fact]
    public void CachedExitReleasesWrapperWithoutOpeningDecoder()
    {
        var c = new Capture(); c.Scene.Cache.Store("KEY", -6); c.Scene.CheckReplayGain("music", -1, "font");
        Assert.Empty(c.Decoders); Assert.Empty(c.Analyzers); Assert.Equal("KEY", c.Scene.CurrentHash); c.AssertClosed();
    }

    [Fact]
    public void FailedInitialReadDoesNotRetryAndPreservesExplicitReadOnceContract()
    {
        var c = new Capture { Failure = "configread" }; Assert.Throws<IOException>(() => c.Scene.ReadGains());
        var count = c.Trace.Count; c.Failure = ""; c.Scene.ReadGains(); Assert.Equal(count, c.Trace.Count); c.AssertClosed();
    }

    [Fact]
    public void CalculatedGainIsNotClampedButManualGainCapsBeforeSaving()
    {
        var c = new Capture { Gain = 12 }; c.Scene.CheckReplayGain("music", -1, "font");
        Assert.True(c.Scene.Cache.TryGet("KEY", out var calculated)); Assert.Equal(12, calculated);
        c.Scene.SetGainCommand(["setreplaygain", "20"]); Assert.True(c.Scene.Cache.TryGet("KEY", out var manual)); Assert.Equal(10, manual);
        c.AssertClosed();
    }
}
