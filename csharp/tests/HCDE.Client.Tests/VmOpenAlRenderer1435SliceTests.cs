using static HCDE.Client.VmOpenAlRenderer1435Slice;
using EffectType = HCDE.Client.VmOpenAlEffects1431Slice.EffectType;
using EnvironmentFilters = HCDE.Client.VmOpenAlStart1432Slice.EnvironmentFilters;
using ContextAttribute = HCDE.Client.VmOpenAlRenderer1435Slice.Attribute;

namespace HCDE.Client.Tests;

public class VmOpenAlRenderer1435SliceTests
{
    private sealed class Capture : Backend
    {
        public List<string> Calls { get; } = [];
        public HashSet<string> Enabled { get; } = [];
        public ContextAttribute[] Attributes { get; private set; } = [];
        public bool FailCurrent { get; set; }
        public bool FailLowPass { get; set; }
        public bool Present { get; set; } = true;
        public int Available { get; set; }
        public uint LastSource { get; private set; }
        private string? error;
        public override void SetDriverOverride(string driver) => Calls.Add($"driver:{driver}");
        public override bool IsPresent => Present;
        public override nint OpenDevice(string? name) { Calls.Add($"open:{name}"); return name is null ? 5 : 0; }
        public override void CloseDevice(nint device) => Calls.Add($"close:{device}");
        public override bool DeviceSupports(nint device, string extension) => Enabled.Contains(extension);
        public override string? DeviceName(nint device, bool allDevices) => allDevices ? null : "Default device";
        public override string DeviceExtensions(nint device) => "extensions";
        public override string? DeviceError(nint device) => null;
        public override int DeviceInteger(nint device, DeviceField field) => field == DeviceField.MonoSources ? Available : 0;
        public override nint CreateContext(nint device, IReadOnlyList<ContextAttribute> attributes)
        {
            Attributes = attributes.ToArray();
            return 6;
        }
        public override bool MakeContextCurrent(nint context) { Calls.Add($"current:{context}"); return !FailCurrent; }
        public override nint GetCurrentContext() => 6;
        public override void DestroyContext(nint context) => Calls.Add($"destroy:{context}");
        public override void SuspendContext(nint context) => Calls.Add($"suspend:{context}");
        public override void ProcessContext(nint context) => Calls.Add($"process:{context}");
        public override void InvokeUpdate(nint procedure) => Calls.Add($"invoke:{procedure}");
        public override string GetText(RenderText field) => "ALSOFT";
        public override bool Supports(string extension) => Enabled.Contains(extension);
        public override nint Resolve(string procedure) { Calls.Add(procedure); return 1; }
        public override nint ResolveDevice(nint device, string procedure) { Calls.Add(procedure); return 2; }
        public override void Report(string message, bool diagnostic = false) => Calls.Add(message);
        public override void SpeedOfSound(float speed) => Calls.Add(FormattableString.Invariant($"speed:{speed}"));
        public override void ListenerMetersPerUnit(float scale) => Calls.Add(FormattableString.Invariant($"meters:{scale}"));
        public override void SetInverseDistanceModel() => Calls.Add("inverse");
        public override void EnableSourceDistanceModels() => Calls.Add("per source");
        public override string? GetError()
        {
            var result = error;
            error = null;
            return result;
        }
        public override uint GenerateSource() => ++LastSource;
        public override void DeleteSources(IReadOnlyList<uint> sources) => Calls.Add("sources:" + string.Join(",", sources));
        public override uint GenerateProbeEffect() => 21;
        public override void SetEffectType(uint effect, EffectType type) => Calls.Add($"effect:{effect}:{type}");
        public override void DeleteEffect(uint effect) => Calls.Add($"delete effect:{effect}");
        public override uint GenerateSlot() => 7;
        public override void DeleteSlot(uint slot) => Calls.Add($"slot:{slot}");
        public override void GenerateFilters(Span<uint> filters) { filters[0] = 8; filters[1] = 9; }
        public override void DeleteFilters(ReadOnlySpan<uint> filters) => Calls.Add("filters:" + string.Join(",", filters.ToArray()));
        public override void SetLowPass(uint filter)
        {
            Calls.Add($"lowpass:{filter}");
            if (FailLowPass) error = "filter error";
        }
        public override int ResamplerCount() => 2;
        public override string? ResamplerName(int index) => index == 1 ? "Cubic" : "Linear";
        public override void SetResampler(uint source, int index) => Calls.Add($"resampler:{source}:{index}");
    }

    private sealed class Disposable(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }

    private readonly VmOpenAlChannels1426Slice channels = new(new VmOpenAlChannels1426SliceTests.Capture());
    private static Options Settings => new("wasapi", "External", 48000, 3, -1, true, "Cubic");

    [Fact]
    public void OpensFallbackDeviceAndConfiguresSourcesAndResampler()
    {
        var backend = new Capture { Enabled = { "ALC_SOFT_HRTF", "ALC_SOFT_output_limiter", "AL_SOFT_source_resampler" } };
        using var renderer = Open(backend, channels, Settings);
        Assert.True(renderer.IsValid);
        Assert.Contains("open:External", backend.Calls);
        Assert.Contains("open:", backend.Calls);
        Assert.Equal(new ContextAttribute[] { new(ContextField.Frequency, 48000), new(ContextField.MonoSources, 2),
            new(ContextField.StereoSources, 1), new(ContextField.Hrtf, 2), new(ContextField.OutputLimiter, 1),
            new(ContextField.End, 0) }, backend.Attributes);
        Assert.Equal(new uint[] { 1, 2, 3 }, channels.FreeSources);
        Assert.Contains("resampler:3:1", backend.Calls);
        renderer.DeferUpdates();
        renderer.ProcessUpdates();
        Assert.Equal(new[] { "suspend:6", "process:6" }, backend.Calls.TakeLast(2));
    }

    [Fact]
    public void DisposalStopsDependentsAndReleasesContextInOrder()
    {
        var backend = new Capture { Available = 2, Enabled = { "ALC_EXT_EFX", "AL_SOFT_deferred_updates", "ALC_SOFT_pause_device" } };
        using var renderer = Open(backend, channels, Settings,
            new Disposable(() => backend.Calls.Add("streams")), new Disposable(() => backend.Calls.Add("effects")));
        Assert.Equal(new EnvironmentFilters(7, 8, 9), renderer.Filters);
        Assert.Equal((nint)2, renderer.Procedure("alcDevicePauseSOFT"));
        Assert.Contains("effect:21:EaxReverb", backend.Calls);
        renderer.DeferUpdates();
        Assert.Equal("invoke:1", backend.Calls[^1]);
        channels.TrackSource(2, true, true);
        renderer.Dispose();
        Assert.False(renderer.IsValid);
        Assert.Empty(channels.ActiveSources);
        Assert.Empty(channels.FreeSources);
        Assert.Equal(new[] { "streams", "sources:1,2", "effects", "slot:7", "filters:8,9",
            "current:0", "destroy:6", "close:5" }, backend.Calls.TakeLast(8));
    }

    [Fact]
    public void ContextFailureAndUnavailableRuntimeLeaveNoLiveResources()
    {
        var backend = new Capture { FailCurrent = true };
        using var renderer = Open(backend, channels, Settings);
        Assert.False(renderer.IsValid);
        Assert.Equal(new[] { "destroy:6", "close:5" }, backend.Calls.TakeLast(2));
        Assert.Empty(channels.FreeSources);
        var missing = new Capture { Present = false };
        using var noRuntime = Open(missing, channels, Settings);
        Assert.False(noRuntime.IsValid);
        Assert.Contains("Failed to load OpenAL runtime", missing.Calls);
        Assert.DoesNotContain("open:", missing.Calls);
    }

    [Fact]
    public void LowPassSetupFailureDropsOptionalEffectsAndKeepsTheDevice()
    {
        var backend = new Capture { FailLowPass = true, Enabled = { "ALC_EXT_EFX" } };
        using var renderer = Open(backend, channels, Settings);
        Assert.True(renderer.IsValid);
        Assert.Equal(default, renderer.Filters);
        Assert.Contains("filter error", backend.Calls);
        Assert.Contains("slot:7", backend.Calls);
        Assert.Contains("filters:8,9", backend.Calls);
    }
}
