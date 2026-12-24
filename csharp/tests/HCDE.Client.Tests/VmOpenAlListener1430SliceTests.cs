using static HCDE.Client.VmOpenAlListener1430Slice;
using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;
using Environment = HCDE.Client.VmReverb1423Slice.Environment;

namespace HCDE.Client.Tests;

public class VmOpenAlListener1430SliceTests
{
    private sealed class Capture : Backend
    {
        public List<string> Calls { get; } = [];
        public HashSet<Environment> Modified { get; } = [];
        public override void DeferUpdates() => Calls.Add("defer");
        public override void Orientation(float fx, float fy, float fz, float ux, float uy, float uz)
        {
            Assert.Equal(1, fx); Assert.Equal(0, fy); Assert.Equal(0, fz);
            Assert.Equal(0, ux); Assert.Equal(1, uy); Assert.Equal(0, uz);
            Calls.Add("orientation");
        }
        public override void Position(float x, float y, float z) => Calls.Add(FormattableString.Invariant($"position:{x},{y},{z}"));
        public override void Velocity(float x, float y, float z) => Calls.Add(FormattableString.Invariant($"velocity:{x},{y},{z}"));
        public override void CheckError() => Calls.Add("error");
        public override bool IsModified(Environment environment) => Modified.Contains(environment);
        public override void ClearModified(Environment environment) { Modified.Remove(environment); Calls.Add($"clear:{environment.Name}"); }
        public override void Notify(string message) => Calls.Add(message);
        public override void LoadReverb(Environment environment) => Calls.Add($"load:{environment.Name}");
        public override void SetLowPassGain(uint filter, float gain) => Calls.Add(FormattableString.Invariant($"gain:{filter}:{gain}"));
        public override void SetLowPassHighFrequencyGain(uint filter, float gain) => Calls.Add(FormattableString.Invariant($"hf:{filter}:{gain}"));
        public override IEnumerable<ActiveChannel> ActiveChannels() =>
            [new(new Channel { Source = 7 }, 2), new(new Channel { Source = 8, Ui = true }, 3), new(new Channel { Source = 0 }, 1), new(new Channel(), 1)];
        public override void SetDirectFilter(uint source, uint filter) => Calls.Add($"direct:{source}:{filter}");
        public override void SetAuxiliarySend(uint source, uint slot, int send, uint filter) => Calls.Add($"send:{source}:{slot}:{send}:{filter}");
        public override void SetPitch(uint source, float pitch) => Calls.Add(FormattableString.Invariant($"pitch:{source}:{pitch}"));
    }

    private static readonly Listener TestListener = new(true, 0, new(1, 2, 3), new(4, 5, 6), false, null);
    private static readonly Settings TestSettings = new(true, 0, true, 4, 5, 6);
    private static readonly string[] Transform = ["defer", "orientation", "position:1,2,-3", "velocity:4,5,-6", "error"];

    [Fact]
    public void ForcedAndModifiedEnvironmentsFollowNativeSelectionRules()
    {
        var catalog = new VmReverb1423Slice(_ => { });
        var backend = new Capture();
        var controller = new VmOpenAlListener1430Slice(catalog, new(new VmOpenAlChannels1426SliceTests.Capture()), backend);
        var room = catalog.Find("Bathroom")!;
        var profile = catalog.Find(0x1a01)!;
        Assert.Same(profile, controller.SelectEnvironmentProfile(room, 2));
        Assert.Same(room, controller.SelectEnvironmentProfile(room, 99));
        Assert.Null(controller.SelectEnvironmentProfile(null, 2));
        controller.UpdateListener(TestListener with { Valid = false }, TestSettings);
        Assert.Empty(backend.Calls);
        var settings = TestSettings with { EnvironmentReverb = false, Profile = 2 };
        controller.UpdateListener(TestListener with { Environment = room }, settings);
        Assert.Equal(Transform.Concat(["Reverb Environment Off (snd_env_reverb=off)\n", "load:Off", "clear:Off"]), backend.Calls);
        backend.Calls.Clear();
        controller.UpdateListener(TestListener, settings, room);
        Assert.Contains("load:Bathroom", backend.Calls);
        backend.Calls.Clear();
        controller.UpdateListener(TestListener, settings, room);
        Assert.Equal(Transform, backend.Calls);
        backend.Modified.Add(room);
        controller.UpdateListener(TestListener, settings, room);
        Assert.Contains("load:Bathroom", backend.Calls);
        Assert.Empty(backend.Modified);
    }

    [Fact]
    public void WaterTransitionsApplyFiltersAndRestorePitchWithoutTouchingUi()
    {
        var catalog = new VmReverb1423Slice(_ => { });
        var channels = new VmOpenAlChannels1426Slice(new VmOpenAlChannels1426SliceTests.Capture());
        var backend = new Capture();
        var controller = new VmOpenAlListener1430Slice(catalog, channels, backend);
        controller.UpdateListener(TestListener, TestSettings);
        backend.Calls.Clear();
        controller.UpdateListener(TestListener with { Underwater = true }, TestSettings);
        Assert.True(channels.WasInWater);
        Assert.Equal(Transform.Concat(["load:Underwater", "gain:5:1", "hf:5:0.125", "gain:6:1", "hf:6:1",
            "direct:7:5", "send:7:4:0:6", "pitch:7:1.587401", "error"]), backend.Calls);
        backend.Calls.Clear();
        controller.UpdateListener(TestListener, TestSettings with { WaterReverb = false });
        Assert.False(channels.WasInWater);
        Assert.Equal(Transform.Concat(["load:Off", "gain:5:1", "hf:5:1", "gain:6:1", "hf:6:1",
            "direct:7:5", "send:7:4:0:6", "pitch:7:2", "error"]), backend.Calls);
    }

    [Fact]
    public void SoftwareWaterBypassesProfileAndStillChangesPitchWithoutEffects()
    {
        var catalog = new VmReverb1423Slice(_ => { });
        var channels = new VmOpenAlChannels1426Slice(new VmOpenAlChannels1426SliceTests.Capture());
        var backend = new Capture();
        var controller = new VmOpenAlListener1430Slice(catalog, channels, backend);
        controller.UpdateListener(TestListener with { Environment = catalog.Find("DSP Water") }, TestSettings with { Slot = 0, Profile = 3 });
        Assert.True(channels.WasInWater);
        Assert.Equal(Transform.Concat(["Reverb Environment DSP Water (snd_env_reverb=on)\n",
            "clear:DSP Water", "pitch:7:1.587401", "error"]), backend.Calls);
    }
}
