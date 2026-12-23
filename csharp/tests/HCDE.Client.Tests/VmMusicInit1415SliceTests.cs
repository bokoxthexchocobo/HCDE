using System.Text.Json;
using static HCDE.Client.VmMusicInit1415Slice;

namespace HCDE.Client.Tests;

public class VmMusicInit1415SliceTests
{
    private static long Bits(float value) => BitConverter.SingleToUInt32Bits(value);
    private static string Hex(ReadOnlyMemory<byte> data) => Convert.ToHexString(data.Span).ToLowerInvariant();
    private sealed class Capture
    {
        public List<string> Trace { get; } = [];
        public VmMusicInit1415Slice Scene { get; }
        public Callbacks? Callbacks { get; private set; }
        public bool FailCreate { get; set; }
        public List<byte[]> GenBanks { get; } = [];
        public int Short { get; set; }
        public int Seek { get; set; }
        public int Type { get; set; }
        private readonly JsonElement? options;
        public bool B(string key, bool fallback = true) => options is { } c ? c.GetProperty(key).GetBoolean() : fallback;
        public int I(string key, int fallback = 0) => options is { } c ? c.GetProperty(key).GetInt32() : fallback;
        public Capture(JsonElement? options = null, bool lite = false)
        {
            this.options = options;
            Short = I("short", 32); Seek = I("seek"); Type = I("type", 1);
            var font = new SoundFontReader(file => { Trace.Add("sf:file:" + file); return B("sffile") ? new(11) : null; },
                path => Trace.Add("sf:path:" + path), () => Trace.Add("sf:close"));
            Scene = new(new Host {
                InitSoundFonts = () => Trace.Add("soundfonts:init"),
                ApplyMusicVolume = Volume,
                ApplyMusicEnabled = Enabled,
                ApplyMidiDevice = MidiDevice,
                SetCallbacks = callbacks => { Trace.Add("callbacks"); Callbacks = callbacks; },
                FatalError = message => { Trace.Add("fatal:" + message); return new InvalidOperationException(message); },
                Print = (color, text) => Trace.Add("print:" + color.ToString().ToLowerInvariant() + ":" + text),
                Debug = text => Trace.Add("debug:" + text),
                NicePath = path => { Trace.Add("nice:" + path); return "/nice/" + path; },
                FindSoundFont = (name, type) => { Trace.Add($"sf:find:{name}:{type}"); return B("sfinfo") ? new("fonts/font.sf2") : null; },
                OpenSoundFont = (name, type) => { Trace.Add($"sf:open:{name}:{type}"); return B("sfopen") ? font : null; },
                CheckEntry = (name, ns) => {
                    Trace.Add("check:" + ns.ToString().ToLowerInvariant() + ":" + name);
                    if (ns == EntryNamespace.Music) return I("lookup") == 0 ? 4 : -1;
                    return name switch { "GENMIDI" => I("gen") != 0 ? 0 : -1,
                        "DMXGUSC" => B("dmxc", false) ? 1 : -1, _ => B("dmx", false) ? 2 : -1 };
                },
                CheckFullName = name => { Trace.Add("full:" + name); return name == "xg.wopn" ? (B("opn", false) ? 3 : -1) : (I("lookup") == 1 ? 4 : -1); },
                ReadFile = id => { Trace.Add("file:" + id); return id == 0 ? Gen() : id == 3 ? new byte[] { 3, 4, 5 } : new byte[] { 1, 2 }; },
                SetGenMidi = data => { GenBanks.Add(data.ToArray()); Trace.Add("bank:gen:" + Hex(data)); },
                SetDmxGus = data => Trace.Add("bank:dmx:" + Hex(data)),
                SetWgOpn = data => Trace.Add("bank:opn:" + Hex(data)),
                ChangeRelativeSetting = volume => Trace.Add("relative:" + Bits(volume)),
                CurrentSongName = () => "song",
                OpenReader = id => { Trace.Add("reader:open:" + id); return new Reader(this); },
                IdentifyMidi = data => { Trace.Add("identify:" + Hex(data)); return Type; },
                CreateMidiSource = (data, type) => {
                    Trace.Add($"create:{type}:" + Hex(data));
                    if (FailCreate) throw new InvalidOperationException("create failed");
                    return B("create") ? new(21) : null;
                },
                LastError = () => { Trace.Add("last-error"); return "backend failed"; }
            }, options is { } c ? c.GetProperty("lite").GetBoolean() : lite);
        }
        private void Volume() => Trace.Add($"volume:{Scene.NoMusic}:{Bits(Scene.RelativeVolume)}");
        private void Enabled() => Trace.Add("enabled:" + Scene.NoMusic);
        private void MidiDevice() => Trace.Add("midi:" + Scene.NoMusic);
        public byte[] Gen()
        {
            if (I("gen") == 2) return new byte[10];
            var data = Enumerable.Range(0, 6308 + I("extra")).Select(i => (byte)(i % 251)).ToArray();
            (I("gen") == 3 ? "BADxxxxx"u8 : "#OPL_II#"u8).CopyTo(data);
            return data;
        }
    }
    private sealed class Reader(Capture owner) : MusicReader
    {
        private readonly byte[] data = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();
        private int position;
        public override int Read(Span<byte> destination)
        {
            owner.Trace.Add("reader:read:" + destination.Length);
            var count = Math.Min(owner.Short, destination.Length);
            data.AsSpan(position, count).CopyTo(destination); position += count; return count;
        }
        public override int SeekRelative(int offset)
        {
            owner.Trace.Add("reader:seek:" + offset);
            if (owner.Seek == 0) position += offset;
            return owner.Seek;
        }
        public override ReadOnlyMemory<byte> ReadRemaining()
        {
            owner.Trace.Add("reader:remaining"); var result = data.AsMemory(position); position = data.Length; return result;
        }
        public override void Dispose() => owner.Trace.Add("reader:close");
    }

    [Fact]
    public void FullAndLiteDispatchMatchesTwentyOneExtractedNativeCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures/music-init1415-native.json")));
        var cases = document.RootElement.GetProperty("cases");
        var expected = document.RootElement.GetProperty("expected");
        Assert.Equal(21, cases.GetArrayLength());
        for (var i = 0; i < cases.GetArrayLength(); i++)
        {
            var c = cases[i]; var capture = new Capture(c); var scene = capture.Scene;
            string nice = "", error = ""; string? path = null; var custom = -1; var midi = -1;
            try
            {
                scene.InitMusic(c.GetProperty("state").GetInt32());
                var callbacks = Assert.IsType<Callbacks>(capture.Callbacks);
                callbacks.Message(c.GetProperty("severity").GetInt32(), "hello");
                nice = callbacks.NicePath("~bank"); path = callbacks.PathForSoundFont("font", 7);
                var reader = callbacks.OpenSoundFont("font", 7);
                if (reader is not null)
                {
                    callbacks.AddPath(reader, "patches"); custom = callbacks.OpenFile(reader, "patch.pat")?.Id ?? -1; callbacks.Close(reader);
                }
                scene.SetRelativeVolume(c.GetProperty("relative").GetSingle());
                scene.SetMusicVolume(c.GetProperty("factor").GetDouble());
                midi = scene.GetMidiSource(c.GetProperty("filename").GetString()!)?.Id ?? -1;
            }
            catch (InvalidOperationException exception) { error = exception.Message; }
            var e = expected[i];
            Assert.Equal(e.GetProperty("trace").EnumerateArray().Select(s => s.GetString()), capture.Trace);
            Assert.Equal(e.GetProperty("state").EnumerateArray().Select(s => s.GetInt64()),
                new[] { scene.NoMusic, Bits(scene.RelativeVolume), custom, midi, capture.Callbacks is null ? 0 : 1 });
            Assert.Equal(e.GetProperty("nice").GetString(), nice);
            Assert.Equal(e.GetProperty("path").GetString(), path);
            Assert.Equal(e.GetProperty("error").GetString(), error);
        }
    }

    [Fact]
    public void ReinitializationCallbacksObserveOldStateUntilMidiDeviceRuns()
    {
        var c = new Capture(lite: true); c.Scene.InitMusic(2); c.Trace.Clear(); c.Scene.InitMusic(3);
        Assert.Equal(new[] { "soundfonts:init", $"volume:2:{Bits(1)}", "enabled:2", "midi:3", "callbacks" }, c.Trace);
    }

    [Fact]
    public void ReaderIsClosedWhenBackendThrows()
    {
        var c = new Capture { FailCreate = true };
        Assert.Equal("create failed", Assert.Throws<InvalidOperationException>(() => c.Scene.GetMidiSource("song")).Message);
        Assert.Equal("reader:close", c.Trace[^1]); Assert.Single(c.Trace, s => s == "reader:close");
        Assert.DoesNotContain("last-error", c.Trace);
    }

    [Theory]
    [InlineData(31, 0, 1, false, false)]
    [InlineData(32, 1, 1, true, false)]
    [InlineData(32, 0, 0, true, true)]
    public void ReaderFailuresStopAtTheFailingStage(int count, int seek, int type, bool seeks, bool identifies)
    {
        var c = new Capture { Short = count, Seek = seek, Type = type };
        Assert.Null(c.Scene.GetMidiSource("song"));
        Assert.Equal(seeks, c.Trace.Any(s => s.StartsWith("reader:seek:")));
        Assert.Equal(identifies, c.Trace.Any(s => s.StartsWith("identify:")));
        Assert.DoesNotContain(c.Trace, s => s.StartsWith("create:")); Assert.Equal("reader:close", c.Trace[^1]);
    }

    [Fact]
    public void RelativeVolumeIsUnclampedButFactorClampsBeforeSettingAndCallback()
    {
        var c = new Capture(); c.Scene.SetRelativeVolume(-3);
        Assert.Equal(-3, c.Scene.RelativeVolume);
        Assert.Equal(new[] { "relative:" + Bits(-3), $"volume:0:{Bits(-3)}" }, c.Trace);
        c.Scene.SetMusicVolume(9); Assert.Equal(2, c.Scene.RelativeVolume);
        c.Scene.SetMusicVolume(-9); Assert.Equal(0, c.Scene.RelativeVolume);
    }

    [Fact]
    public void SharedStartupValidationRetainsTrailerAndIsolatesAppliedBuffers()
    {
        var gen = new byte[6312]; "#OPL_II#"u8.CopyTo(gen); gen[^1] = 73;
        var data = VmMusicStartupData.Load(name => name == "GENMIDI" ? gen : null, _ => null);
        gen[^1] = 0; byte[]? first = null;
        data.Apply(value => first = value.ToArray(), _ => { }, _ => { });
        Assert.NotNull(first); Assert.Equal(6304, first.Length); Assert.Equal(73, first[^1]);
        data.Apply(value => System.Runtime.InteropServices.MemoryMarshal.AsMemory(value).Span.Clear(), _ => { }, _ => { });
        data.Apply(value => Assert.Equal(first, value.ToArray()), _ => { }, _ => { });
    }
}
