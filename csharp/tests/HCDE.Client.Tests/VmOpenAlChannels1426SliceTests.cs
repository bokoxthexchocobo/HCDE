using static HCDE.Client.VmOpenAlChannels1426Slice;

namespace HCDE.Client.Tests;

public class VmOpenAlChannels1426SliceTests
{
    internal sealed class Capture : Backend
    {
        public List<string> Calls { get; } = [];
        public bool Error { get; set; }
        public bool EvictOnEnd { get; set; }
        public override void DeferUpdates() => Calls.Add("defer");
        public override void SetScalar(uint source, Scalar property, float value) =>
            Calls.Add(FormattableString.Invariant($"{source}:{property}:{value}"));
        public override void SetVector(uint source, Vector property, float x, float y, float z) =>
            Calls.Add(FormattableString.Invariant($"{source}:{property}:{x},{y},{z}"));
        public override void SetRelative(uint source, bool relative) => Calls.Add($"{source}:relative:{relative}");
        public override void ChannelEnded(Channel channel) { Calls.Add("end"); channel.Evicted = EvictOnEnd; channel.Source = null; }
        public override void Rewind(uint source) => Calls.Add($"rewind:{source}");
        public override void ClearBuffer(uint source) => Calls.Add($"clear:{source}");
        public override bool CheckSourceError() { Calls.Add("error"); return Error; }
        public override void SoundDone(Channel channel) => Calls.Add("done");
        public override int SampleOffset(uint source) { Calls.Add($"offset:{source}"); return 12; }
        public override void PauseSources(IReadOnlyList<uint> sources) => Calls.Add("pause:" + string.Join(",", sources));
        public override void PlaySources(IReadOnlyList<uint> sources) => Calls.Add("play:" + string.Join(",", sources));
        public override void PurgeStoppedSources() => Calls.Add("purge");
        public override void ListenerGain(float gain) => Calls.Add(FormattableString.Invariant($"listener:{gain}"));
        public override bool CanPauseDevice => true;
        public override void PauseDevice() => Calls.Add("device:pause");
        public override void ResumeDevice() => Calls.Add("device:resume");
        public override void CheckDeviceError() => Calls.Add("device:error");
        public override float RolloffGain(Channel channel, float scaledDistance)
        {
            Calls.Add(FormattableString.Invariant($"rolloff:{scaledDistance}"));
            return 0.25f;
        }
    }

    [Fact]
    public void PauseSlotsSyncAndStopMaintainSourceMembership()
    {
        var backend = new Capture { EvictOnEnd = true };
        var control = new VmOpenAlChannels1426Slice(backend);
        var channel = new Channel { Source = 7 };
        control.TrackSource(7, true, true);
        control.TrackSource(9, false, false);
        control.SetSfxPaused(true, 0);
        control.SetSfxPaused(true, 31);
        control.Sync(true);
        control.Sync(false);
        control.SetSfxPaused(false, 0);
        control.SetSfxPaused(false, 31);
        control.StopChannel(channel);
        control.Sync(false);
        Assert.Equal(new[] { "pause:7", "error", "purge", "pause:7,9", "error", "purge",
            "play:9", "error", "play:7", "error", "end", "rewind:7", "clear:7", "error", "play:9", "error" }, backend.Calls);
        Assert.Empty(control.ReverbSources);
        Assert.Equal(7u, Assert.Single(control.FreeSources));
        Assert.Throws<ArgumentOutOfRangeException>(() => control.SetSfxPaused(true, 32));
    }

    [Fact]
    public void SpatialUpdatesPreserveRolloffAndCoordinateConventions()
    {
        var backend = new Capture();
        var control = new VmOpenAlChannels1426Slice(backend) { SfxVolume = 0.5f, WasInWater = true };
        var channel = new Channel { Source = 2, ManualRolloff = true, DistanceScale = 2 };
        control.ChannelVolume(channel, 0.5f);
        control.ChannelPitch(channel, 1);
        channel.Ui = true;
        control.ChannelPitch(channel, -1);
        control.UpdateSoundParams3D(default, channel, false, new(0, 0, 4), new(1, 2, 3));
        Assert.Equal(16f, channel.DistanceSquared);
        control.UpdateSoundParams3D(default, channel, true, default, new(1, 2, 3));
        Assert.Equal(0f, channel.DistanceSquared);
        Assert.Equal(new[] { "defer", "2:Gain:0.25", "defer", "2:Pitch:0.7937005", "defer", "2:Pitch:0.0001",
            "defer", "rolloff:8", "2:ReferenceDistance:1", "2:relative:False", "2:Position:0,0,-4", "2:Velocity:1,2,-3", "error",
            "defer", "2:relative:True", "2:Position:0,0,0", "2:Velocity:1,2,-3", "error" }, backend.Calls);
    }

    [Fact]
    public void DeviceTransitionsAndOffsetErrorsFollowNativeOrdering()
    {
        var backend = new Capture();
        var control = new VmOpenAlChannels1426Slice(backend);
        var channel = new Channel { Source = 4 };
        control.SetInactive(InactiveState.Complete);
        control.SetInactive(InactiveState.Mute);
        control.SetInactive(InactiveState.Active);
        Assert.Equal(12u, control.GetPosition(channel));
        backend.Error = true;
        Assert.Equal(0u, control.GetPosition(channel));
        Assert.Equal(0u, control.GetPosition(null));
        control.StopChannel(channel);
        Assert.Equal(new[] { "device:pause", "device:error", "listener:0", "listener:0",
            "listener:1", "device:resume", "device:error", "offset:4", "error", "offset:4", "error",
            "end", "rewind:4", "clear:4", "error", "done" }, backend.Calls);
    }
}
