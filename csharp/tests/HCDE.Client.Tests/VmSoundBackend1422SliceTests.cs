using System.Text.Json;
using static HCDE.Client.VmSoundBackend1422Slice;

namespace HCDE.Client.Tests;

public class VmSoundBackend1422SliceTests
{
    private sealed class Device(Capture owner, Kind kind, bool valid) : Renderer
    {
        public Kind Kind { get; } = kind;
        public int Closed { get; private set; }
        public override bool IsValid() { owner.Trace.Add("valid:" + Kind.ToString().ToLowerInvariant()); return valid; }
        public override void Dispose() { owner.DisposeHook?.Invoke(this); Closed++; owner.Trace.Add("dispose:" + Kind.ToString().ToLowerInvariant()); }
    }
    private sealed class Capture
    {
        private readonly JsonElement? options;
        public List<string> Trace { get; } = [];
        public List<Device> Devices { get; } = [];
        public VmSoundBackend1422Slice Scene { get; }
        public RawSound? Raw { get; private set; }
        public bool NoSoundArgument { get; set; }
        public bool NullFactoryFails { get; set; }
        public string Failure { get; set; } = "";
        public Action<Device>? DisposeHook { get; set; }
        private bool B(string key, bool fallback = true) => options is { } c ? c.GetProperty(key).GetBoolean() : fallback;
        public Capture(JsonElement? options = null)
        {
            this.options = options;
            NoSoundArgument = B("nosound", false);
            Scene = new(new Host {
                BackendName = () => options is { } c ? c.GetProperty("backend").GetString()! : "openal",
                ProgramDirectory = () => "P:/app", SetModuleDirectory = path => Trace.Add("module:" + path),
                CheckArgument = name => { Trace.Add("arg:" + name); return name == "-nosound" ? NoSoundArgument : B("nosfx", false); },
                CreateRenderer = kind => {
                    Trace.Add("create:" + kind.ToString().ToLowerInvariant());
                    if (kind == Kind.Null && NullFactoryFails || kind == Kind.Eternity && B("eternitynull", false)) return null;
                    var device = new Device(this, kind, kind == Kind.Null || B("valid")); Devices.Add(device); return device;
                },
                OpenALPresent = () => { Trace.Add("openal:present"); return B("present"); }, HasSoundEngine = () => B("engine"),
                UnloadAllSounds = () => { Trace.Add("unload"); Fail("unload"); }, ApplySfxVolume = () => Trace.Add("sfx:callback"),
                Debug = text => Trace.Add("debug:" + text), Print = (color, text) => Trace.Add("print:" + color.ToString().ToLowerInvariant() + ":" + text),
                DebugError = text => Trace.Add("error:" + text),
                LoadRaw = raw => {
                    Raw = raw; Trace.Add($"raw:{raw.Length}:{raw.Frequency}:{raw.Channels}:{raw.Bits}:{raw.LoopStart}:{raw.LoopEnd}");
                    Fail("raw"); return new(B("load") ? 21 : 0);
                }
            }, B("noal", false));
        }
        private void Fail(string stage) { if (Failure == stage) throw new InvalidOperationException(stage + " failed"); }
    }
    private static byte[] Voc(params byte[][] blocks) => "Creative Voice File"u8.ToArray().Concat(new byte[7]).Concat(blocks.SelectMany(b => b)).Append((byte)0).ToArray();
    private static byte[] Block(int type, params byte[] data) => new[] { (byte)type, (byte)data.Length, (byte)(data.Length >> 8), (byte)(data.Length >> 16) }.Concat(data).ToArray();

    [Fact]
    public void BackendFormatsAndVocMatchThirtyFourExtractedNativeCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures/sound-backend1422-native.json")));
        var cases = fixture.RootElement.GetProperty("cases"); var expected = fixture.RootElement.GetProperty("expected");
        Assert.Equal(34, cases.GetArrayLength());
        for (var i = 0; i < cases.GetArrayLength(); i++)
        {
            var c = cases[i]; var e = expected[i]; var capture = new Capture(c); var scene = capture.Scene;
            scene.InitSound(); var selected = Assert.IsType<Device>(scene.CurrentRenderer).Kind.ToString().ToLowerInvariant();
            var sound = scene.LoadSoundVoc(Convert.FromHexString(c.GetProperty("voc").GetString()!)); scene.CloseSound();
            Assert.Equal(e.GetProperty("trace").EnumerateArray().Select(s => s.GetString()), capture.Trace);
            Assert.Equal(e.GetProperty("selected").GetString(), selected);
            Assert.Equal(e.GetProperty("state").EnumerateArray().Select(s => s.GetInt32()),
                new[] { scene.NoSound ? 1 : 0, scene.NoSfx ? 1 : 0, scene.CurrentRenderer is null ? 0 : 1, sound.Id });
            var raw = Assert.IsType<RawSound>(capture.Raw); var native = e.GetProperty("raw");
            Assert.Equal(native[0].GetString(), raw.Data is { } data ? Convert.ToHexString(data.Span).ToLowerInvariant() : null);
            Assert.Equal(native.EnumerateArray().Skip(1).Select(s => s.GetInt32()), new[] { raw.Length, raw.Frequency, raw.Channels, raw.Bits, raw.LoopStart, raw.LoopEnd });
            Assert.Equal(e.GetProperty("samples").EnumerateArray().Select(s => s.GetString()), Enumerable.Range(-1, 5).Select(GetSampleTypeName));
            Assert.Equal(e.GetProperty("channels").EnumerateArray().Select(s => s.GetString()), Enumerable.Range(-1, 4).Select(GetChannelConfigName));
            Assert.All(capture.Devices, device => Assert.Equal(1, device.Closed));
        }
    }

    [Theory]
    [InlineData("01")]
    [InlineData("010500008300")]
    [InlineData("0101000083")]
    [InlineData("030200000100")]
    [InlineData("08030000000000")]
    [InlineData("090b00000000000000000000000000")]
    public void TruncatedVocHeadersAndPayloadsFailBeforeCallingRawBackend(string tail)
    {
        var c = new Capture(); var bytes = "Creative Voice File"u8.ToArray().Concat(new byte[7]).Concat(Convert.FromHexString(tail)).ToArray();
        Assert.Throws<InvalidDataException>(() => c.Scene.LoadSoundVoc(bytes)); Assert.Null(c.Raw);
    }

    [Fact]
    public void SixteenBitSilenceWritesZeroSamplesAndAdvancesPastThem()
    {
        var c = new Capture(); var bytes = Voc(Block(1, 131, 4, 1, 2), Block(6), Block(3, 1, 0, 131), Block(7), Block(2, 3, 4));
        Assert.Equal(21, c.Scene.LoadSoundVoc(bytes).Id); var raw = Assert.IsType<RawSound>(c.Raw);
        Assert.Equal(16, raw.Bits); Assert.Equal(8, raw.Length); Assert.Equal(2, raw.LoopStart); Assert.Equal(6, raw.LoopEnd);
        Assert.Equal(new byte[] { 1, 2, 0, 0, 0, 0, 3, 4 }, raw.Data!.Value.ToArray());
    }

    [Fact]
    public void NoSoundStillReadsBothFlagsAndSkipsValidationAndVolumeCallback()
    {
        var c = new Capture { NoSoundArgument = true }; c.Scene.InitSound();
        Assert.True(c.Scene.NoSound); Assert.False(c.Scene.NoSfx);
        Assert.Contains("arg:-nosfx", c.Trace); Assert.DoesNotContain("sfx:callback", c.Trace);
        Assert.DoesNotContain(c.Trace, s => s.StartsWith("valid:") || s == "openal:present"); c.Scene.CloseSound();
    }

    [Fact]
    public void CloseUnloadsBeforeDeletingAndPreservesRendererIfUnloadThrows()
    {
        var c = new Capture(); c.Scene.InitSound(); var renderer = c.Scene.CurrentRenderer; c.Failure = "unload";
        Assert.Throws<InvalidOperationException>(() => c.Scene.CloseSound()); Assert.Same(renderer, c.Scene.CurrentRenderer);
        Assert.Equal(0, Assert.Single(c.Devices).Closed); c.Failure = "";
        c.DisposeHook = device => Assert.Same(device, c.Scene.CurrentRenderer); c.Scene.CloseSound();
        Assert.Null(c.Scene.CurrentRenderer); Assert.Equal(1, c.Devices[0].Closed);
    }

    [Fact]
    public void InvalidNullFactoryResultIsAnExplicitError()
    {
        var c = new Capture { NoSoundArgument = true, NullFactoryFails = true };
        Assert.Equal("Null renderer factory returned no renderer.", Assert.Throws<InvalidOperationException>(() => c.Scene.InitSound()).Message);
        Assert.Null(c.Scene.CurrentRenderer);
    }

    [Fact]
    public void RawBackendExceptionsPropagateWithDecodedBytesIntact()
    {
        var c = new Capture { Failure = "raw" };
        Assert.Equal("raw failed", Assert.Throws<InvalidOperationException>(() => c.Scene.LoadSoundVoc(Voc(Block(1, 131, 0, 1, 2, 3)))).Message);
        Assert.Equal(new byte[] { 1, 2, 3 }, c.Raw!.Data!.Value.ToArray());
    }
}
