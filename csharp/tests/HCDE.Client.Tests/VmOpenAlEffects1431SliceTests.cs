using static HCDE.Client.VmOpenAlEffects1431Slice;
using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;

namespace HCDE.Client.Tests;

public class VmOpenAlEffects1431SliceTests
{
    private sealed class Capture : Backend
    {
        public List<string> Calls { get; } = [];
        public List<Channel> Channels { get; } = [];
        public Queue<uint> Errors { get; } = [];
        public EffectType Type { get; private set; }
        public uint DeviceError { get; set; }
        public override uint AlError() => Errors.TryDequeue(out var error) ? error : 0;
        public override uint AlcError(nint device) => DeviceError;
        public override string AlErrorText(uint error) => "AL failure";
        public override string AlcErrorText(nint device, uint error) => "ALC failure";
        public override void Print(string message) => Calls.Add(message);
        public override uint GenerateEffect() { Calls.Add("generate"); return 42; }
        public override void DeleteEffect(uint effect) => Calls.Add($"delete:{effect}");
        public override void SetEffectType(uint effect, EffectType type) { Calls.Add($"type:{type}"); Type = type; }
        public override EffectType GetEffectType(uint effect) => Type;
        public override void SetParameter(uint effect, EffectType type, Parameter parameter, float value) =>
            Calls.Add(FormattableString.Invariant($"{parameter}:{value}"));
        public override void SetPan(uint effect, Parameter parameter, float x, float y, float z) => Calls.Add($"pan:{parameter}");
        public override void SetDecayHfLimit(uint effect, EffectType type, bool limit) => Calls.Add($"limit:{limit}");
        public override void AttachEffect(uint slot, uint effect) => Calls.Add($"attach:{slot}:{effect}");
        public override SourceState GetSourceState(uint source)
        {
            Calls.Add($"source:{source}"); return source == 9 ? SourceState.Playing : SourceState.Stopped;
        }
        public override IEnumerable<Channel> ActiveChannels() => Channels;
    }

    [Fact]
    public void EaxFallbackClampsStandardParametersAndCachesUntilModified()
    {
        var backend = new Capture();
        backend.Errors.Enqueue(0);
        backend.Errors.Enqueue(0xa003);
        var environment = new VmReverb1423Slice(_ => { }).Find("Bathroom")!;
        environment.Values.SetFloat(1, 15);
        environment.Values.SetFloat(6, -2);
        using var effects = new VmOpenAlEffects1431Slice(backend, new(new VmOpenAlChannels1426SliceTests.Capture()));
        effects.LoadReverb(environment, false, 7);
        Assert.Equal(new[] { "generate", "type:EaxReverb", "type:Reverb" }, backend.Calls.Take(3));
        Assert.Contains("Density:1", backend.Calls);
        Assert.Contains("DecayTime:0.1", backend.Calls);
        Assert.DoesNotContain(backend.Calls, call => call.StartsWith("pan:", StringComparison.Ordinal));
        Assert.Equal("attach:7:42", backend.Calls[^1]);
        backend.Calls.Clear();
        effects.LoadReverb(environment, false, 7);
        Assert.Equal("attach:7:42", Assert.Single(backend.Calls));
        backend.Calls.Clear();
        effects.LoadReverb(environment, true, 7);
        Assert.Contains("Density:1", backend.Calls);
        Assert.DoesNotContain("generate", backend.Calls);
        effects.Dispose();
        Assert.Single(backend.Calls, call => call == "delete:42");
    }

    [Fact]
    public void EaxWritesPanAndFailedEffectTypesAttachNull()
    {
        var environment = new VmReverb1423Slice(_ => { }).Find("Bathroom")!;
        var backend = new Capture();
        using (var effects = new VmOpenAlEffects1431Slice(backend, new(new VmOpenAlChannels1426SliceTests.Capture())))
        {
            effects.LoadReverb(environment, false, 5);
            Assert.Contains("pan:ReflectionsPan", backend.Calls);
            Assert.Contains("pan:LatePan", backend.Calls);
            Assert.Contains("limit:True", backend.Calls);
        }
        backend = new Capture();
        foreach (var error in new uint[] { 0, 1, 1, 1 }) backend.Errors.Enqueue(error);
        using var failed = new VmOpenAlEffects1431Slice(backend, new(new VmOpenAlChannels1426SliceTests.Capture()));
        failed.LoadReverb(environment, false, 5);
        Assert.Equal(new[] { "generate", "type:EaxReverb", "type:Reverb", "type:Null", "delete:42", "attach:5:0" }, backend.Calls);
    }

    [Fact]
    public void PurgeStopsAdjacentSourcesAndReportsErrorsWithNativeBasename()
    {
        var backend = new Capture { DeviceError = 0xa002 };
        var channelBackend = new VmOpenAlChannels1426SliceTests.Capture();
        var channels = new VmOpenAlChannels1426Slice(channelBackend);
        foreach (var source in new uint[] { 7, 8, 9 })
        {
            channels.TrackSource(source, true, false);
            backend.Channels.Add(new Channel { Source = source });
        }
        using var effects = new VmOpenAlEffects1431Slice(backend, channels);
        effects.PurgeStoppedSources();
        Assert.Equal(new[] { "source:7", "source:8", "source:9" }, backend.Calls);
        Assert.Equal(new uint[] { 7, 8 }, channels.FreeSources);
        Assert.Equal(9u, Assert.Single(channels.ActiveSources));
        Assert.Equal(0xa002u, effects.CheckAlcError(1, "src\\oalsound.cpp", 17));
        Assert.Contains(">>>>>>>>>>>> Received ALC error ALC failure (0xa002), oalsound.cpp:17\n", backend.Calls);
        backend.Errors.Enqueue(0xa003);
        Assert.Equal(0xa003u, effects.CheckAlError("src/common/oalsound.cpp", 12));
        Assert.Contains(">>>>>>>>>>>> Received AL error AL failure (0xa003), oalsound.cpp:12\n", backend.Calls);
    }
}
