using static HCDE.Client.VmOpenAlStart1432Slice;
using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;

namespace HCDE.Client.Tests;

public class VmOpenAlStart1432SliceTests
{
    private sealed class Capture : Backend
    {
        public List<string> Calls { get; } = [];
        public Queue<bool> Errors { get; } = new();
        public ChannelCandidate? Lowest { get; set; }
        public Extensions Features { get; set; } = Extensions.DistanceModel | Extensions.SourceRadius |
            Extensions.Spatialize | Extensions.Uhj | Extensions.DirectChannelsRemix;
        public override Extensions SupportedExtensions => Features;
        public override EnvironmentFilters Filters => new(1, 2, 3);
        public override ChannelCandidate? FindLowestChannel() => Lowest;
        public override Channel GetChannel(uint source) => new();
        public override float ElapsedSeconds(long startTime) => startTime == 1 ? 2 : -1;
        public override float GetRolloff(Rolloff rolloff, float scaledDistance)
        {
            Calls.Add(FormattableString.Invariant($"rolloff:{scaledDistance}"));
            return 0.25f;
        }
        public override void SetVector(uint source, Vector property, float x, float y, float z) =>
            Calls.Add(FormattableString.Invariant($"{property}:{x},{y},{z}"));
        public override void SetScalar(uint source, Scalar property, float value) =>
            Calls.Add(FormattableString.Invariant($"{property}:{value}"));
        public override void SetRelative(uint source, bool relative) => Calls.Add($"relative:{relative}");
        public override void SetLooping(uint source, bool looping) => Calls.Add($"loop:{looping}");
        public override void SetDistanceModel(uint source, DistanceModel model) => Calls.Add($"distance:{model}");
        public override void SetSpatialization(uint source, Spatialization value) => Calls.Add($"spatial:{value}");
        public override void SetDirectFilter(uint source, uint filter) => Calls.Add($"filter:{filter}");
        public override void SetAuxiliarySend(uint source, uint slot, int sendIndex, uint filter) =>
            Calls.Add($"send:{slot}:{sendIndex}:{filter}");
        public override void SetNormalStereo(uint source) => Calls.Add("stereo");
        public override void DisableDirectChannels(uint source) => Calls.Add("direct:false");
        public override void SetSampleOffset(uint source, int offset) => Calls.Add($"sample:{offset}");
        public override void BindBuffer(uint source, uint buffer) => Calls.Add($"buffer:{buffer}");
        public override void Play(uint source) => Calls.Add($"play:{source}");
        public override bool CheckSourceError()
        {
            Calls.Add("error");
            return Errors.TryDequeue(out var error) && error;
        }
    }

    private readonly Capture backend = new();
    private readonly VmOpenAlChannels1426SliceTests.Capture channelBackend = new();
    private readonly VmOpenAlChannels1426Slice channels;
    private readonly VmOpenAlStart1432Slice start;

    public VmOpenAlStart1432SliceTests()
    {
        channels = new(channelBackend) { SfxVolume = 0.5f, WasInWater = true };
        start = new(backend, channels, new(new VmOpenAlBuffers1427SliceTests.Capture([]) { Frequency = 3 }, channels));
    }

    [Fact]
    public void TwoDimensionalStartDefersPausedPlaybackAndTracksReverb()
    {
        channels.RegisterFreeSource(3);
        channels.SetSfxPaused(true, 2);
        var channel = Assert.IsType<Channel>(start.StartSound(42, 0.5f, 1, Flags.Loop, null, 2.25f));
        Assert.Equal(3u, channel.Source);
        Assert.Equal(new[] { "Position:0,0,0", "Velocity:0,0,0", "Direction:0,0,0", "relative:True",
            "loop:True", "ReferenceDistance:1", "MaxDistance:1000", "DopplerFactor:0", "RolloffFactor:0",
            "MaxGain:0.5", "Gain:0.25", "Radius:0", "spatial:Automatic", "filter:2", "send:1:0:3",
            "RoomRolloffFactor:0", "Pitch:0.7937005", "stereo", "direct:false", "SecondsOffset:0.25",
            "error", "buffer:42", "error" }, backend.Calls);
        Assert.Empty(channels.FreeSources);
        Assert.Equal(3u, Assert.Single(channels.ReverbSources));
        channels.SetSfxPaused(false, 2);
        Assert.Contains("play:3", channelBackend.Calls);
    }

    [Fact]
    public void StartupErrorsKeepTheSourceFreeAndClearAFailedBinding()
    {
        channels.RegisterFreeSource(3);
        backend.Errors.Enqueue(true);
        Assert.Null(start.StartSound(42, 1, 1, 0, null, 0));
        Assert.DoesNotContain("buffer:42", backend.Calls);
        backend.Calls.Clear();
        backend.Errors.Enqueue(false);
        backend.Errors.Enqueue(true);
        Assert.Null(start.StartSound(42, 1, 1, 0, null, 0));
        Assert.Equal(new[] { "buffer:42", "play:3", "error", "buffer:0", "error" }, backend.Calls.TakeLast(5));
        Assert.Equal(3u, Assert.Single(channels.FreeSources));
        Assert.Empty(channels.ActiveSources);
    }

    [Fact]
    public void SpatialStartUsesPriorityDistanceManualRolloffAndDryResume()
    {
        var old = new Channel { Source = 7 };
        channels.TrackSource(7, true, true);
        channels.UpdateSoundParams3D(default, old, false, new(0, 0, 8), default);
        channels.SetSfxPaused(true, 0);
        backend.Lowest = new(old, 2);
        var rolloff = new Rolloff(RolloffType.Custom, 1, 100, 0);
        Assert.Null(start.StartSound3D(42, default, 1, rolloff, 2, 1, 1,
            new(0, 0, 4), default, 0, null, 0));
        var reuse = new Channel { StartTime = 123 };
        Assert.Same(reuse, start.StartSound3D(42, default, 1, rolloff, 2, 1, 2, new(0, 0, 4), new(1, 2, 3),
            Flags.Area | Flags.AbsoluteTime | Flags.NoReverb | Flags.NoPause, reuse, 0));
        Assert.Null(old.Source);
        Assert.Equal(7u, reuse.Source);
        Assert.Equal(16f, reuse.DistanceSquared);
        Assert.Equal(2f, reuse.DistanceScale);
        Assert.Equal(rolloff, reuse.Rolloff);
        Assert.True(reuse.ManualRolloff);
        Assert.Contains("rolloff:8", backend.Calls);
        Assert.Contains("ReferenceDistance:1", backend.Calls);
        Assert.Contains("Position:0,0,-4", backend.Calls);
        Assert.Contains("Velocity:1,2,-3", backend.Calls);
        Assert.Contains("Radius:32", backend.Calls);
        Assert.Contains("filter:0", backend.Calls);
        Assert.Contains("send:0:0:0", backend.Calls);
        Assert.Contains("Pitch:1", backend.Calls);
        Assert.Contains("sample:123", backend.Calls);
        Assert.Contains("play:7", backend.Calls);
        Assert.Empty(channels.ReverbSources);
    }

    [Fact]
    public void SpatialLinearModelAndHeadRelativeLoopUseNativeOffsets()
    {
        channels.RegisterFreeSource(3);
        channels.RegisterFreeSource(4);
        var rolloff = new Rolloff(RolloffType.Linear, 6, 24, 2);
        var channel = Assert.IsType<Channel>(start.StartSound3D(0, default, 1, rolloff, 2, 1, 0,
            default, default, Flags.Loop, null, 10));
        Assert.Equal(4u, channel.Source);
        Assert.False(channel.ManualRolloff);
        Assert.Contains("distance:Linear", backend.Calls);
        Assert.Contains("ReferenceDistance:3", backend.Calls);
        Assert.Contains("MaxDistance:12", backend.Calls);
        Assert.Contains("relative:True", backend.Calls);
        Assert.Contains("SecondsOffset:0", backend.Calls);
        backend.Calls.Clear();
        Assert.NotNull(start.StartSound(42, 1, 1, 0, new Channel { StartTime = 1 }, 10));
        Assert.Contains("SecondsOffset:2", backend.Calls);
    }
}
