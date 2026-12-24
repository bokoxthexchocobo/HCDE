using static HCDE.Client.VmOpenAlDiagnostics1428Slice;
using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;

namespace HCDE.Client.Tests;

public class VmOpenAlDiagnostics1428SliceTests
{
    private sealed class Capture : Backend
    {
        public List<string> Calls { get; } = [];
        public List<RankedChannel> Channels { get; } = [];
        public Queue<string?> Errors { get; } = [];
        public string? Names { get; set; } = "First\0Second\0\0Ignored";
        public string? Current { get; set; } = "Second";
        public bool Efx { get; set; }
        public bool Present { get; set; } = true;
        public bool Context { get; set; } = true;
        public bool Resolve { get; set; } = true;
        public int Refresh { get; set; } = 60;
        public override string? GetDeviceText(DeviceText field, bool current)
        {
            Calls.Add($"text:{field}:{current}");
            return current ? field == DeviceText.Extensions ? "ALC_TEST" : Current : Names;
        }
        public override int GetDeviceInteger(DeviceField field, int fallback = 0)
        {
            Calls.Add($"int:{field}");
            return field switch
            {
                DeviceField.Frequency => 48000,
                DeviceField.Major or DeviceField.EfxMajor => 1,
                DeviceField.Minor or DeviceField.EfxMinor => 2,
                DeviceField.MonoSources => 8,
                DeviceField.StereoSources => 4,
                DeviceField.AuxiliarySends => 2,
                _ => Refresh
            };
        }
        public override bool DeviceExtension(string name, bool current)
        {
            Calls.Add($"extension:{name}:{current}");
            return name != "ALC_EXT_EFX" || Efx;
        }
        public override string? GetDeviceError(bool current)
        {
            Calls.Add($"error:{current}");
            return Errors.TryDequeue(out var error) ? error : null;
        }
        public override string GetAlText(AlText field) => field.ToString();
        public override void CheckAlError() => Calls.Add("al-error");
        public override SourceCounts GetSourceCounts() => new(16, 3, 2, 11);
        public override bool IsOpenAlPresent() => Present;
        public override bool HasCurrentContext() => Context;
        public override bool HasResamplerExtension() => true;
        public override Func<int, string?>? ResolveResamplerName() => Resolve ? index => $"Resampler {index}" : null;
        public override int GetResamplerCount() => 2;
        public override IEnumerable<RankedChannel> ActiveChannels() => Channels;
    }

    [Fact]
    public void StatusChecksCoreAndEfxErrorsIndependentlyAndReportsStats()
    {
        var backend = new Capture { Efx = true };
        backend.Errors.Enqueue(null);
        backend.Errors.Enqueue("core query failed");
        var lines = new List<string>();
        var diagnostics = new VmOpenAlDiagnostics1428Slice(backend, lines.Add);
        diagnostics.PrintStatus();
        Assert.DoesNotContain(lines, line => line.StartsWith("Device sample rate:", StringComparison.Ordinal));
        Assert.Contains("EFX Version: \u001cH1.2\n", lines);
        Assert.Contains("Auxiliary sends: \u001cH2\n", lines);
        Assert.Equal("al-error", backend.Calls[^1]);
        Assert.Equal("16 sources (\u001cK5\u001c- active, \u001cK11\u001c- free), Update interval: \u001cK16.7\u001c-ms", diagnostics.GatherStats());
        backend.Refresh = 0;
        Assert.Contains("\u001cKinf\u001c-ms", diagnostics.GatherStats());
    }

    [Fact]
    public void DriverListFallsBackAndStopsAtDoubleNull()
    {
        var backend = new Capture();
        backend.Errors.Enqueue("unsupported current name");
        var lines = new List<string>();
        var diagnostics = new VmOpenAlDiagnostics1428Slice(backend, lines.Add);
        diagnostics.PrintDriversList("First");
        Assert.Equal(new[] { "  0. Default\n", " \u001c+ 1. First\n", "* 2. Second\n" }, lines);
        Assert.Contains("text:Name:True", backend.Calls);
        var options = new List<Option>();
        diagnostics.BuildDeviceList(options);
        Assert.Equal(new[] { new Option("Default", "Default"), new Option("First", "First"), new Option("Second", "Second") }, options);
        backend.Names = null;
        backend.Errors.Enqueue("unavailable");
        diagnostics.BuildDeviceList(options);
        Assert.Equal(new Option("Default", "Default"), Assert.Single(options));
        Assert.Equal("Failed to get device list: unavailable\n", lines[^1]);
    }

    [Fact]
    public void ResamplerOptionsResetAndRespectAvailability()
    {
        var backend = new Capture();
        var diagnostics = new VmOpenAlDiagnostics1428Slice(backend, _ => { });
        var options = new List<Option> { new("old", "Old") };
        diagnostics.BuildResamplerList(options);
        Assert.Equal(new[] { "Default", "Resampler 0", "Resampler 1" }, options.Select(option => option.Value));
        backend.Resolve = false;
        diagnostics.BuildResamplerList(options);
        Assert.Equal("Default", Assert.Single(options).Value);
        diagnostics.BuildDeviceList(options, noOpenAl: true);
        Assert.Empty(backend.Calls);
    }

    [Fact]
    public void LowestChannelSkipsUnboundEntriesAndPrefersFarthestTie()
    {
        var backend = new Capture();
        var diagnostics = new VmOpenAlDiagnostics1428Slice(backend, _ => { });
        var controller = new VmOpenAlChannels1426Slice(new VmOpenAlChannels1426SliceTests.Capture());
        var near = new Channel { Source = 1 };
        var far = new Channel { Source = 2 };
        controller.UpdateSoundParams3D(default, far, false, new(0, 0, 4), default);
        var farther = new Channel { Source = 3 };
        controller.UpdateSoundParams3D(default, farther, false, new(0, 0, 8), default);
        backend.Channels.AddRange([new(new Channel(), 0), new(near, 1), new(far, 1), new(farther, 2)]);
        Assert.Same(far, diagnostics.FindLowestChannel());
    }
}
