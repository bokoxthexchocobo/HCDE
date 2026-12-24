using static HCDE.Client.VmOpenAlStreamHost1434Slice;
using static HCDE.Client.VmOpenAlStream1433Slice;
using Format = HCDE.Client.VmOpenAlDecoded1429Slice.Format;
using Request = HCDE.Client.VmMusicStreams1418Slice.Request;
using SampleType = HCDE.Client.VmMusicStreams1418Slice.SampleType;
using Channels = HCDE.Client.VmMusicStreams1418Slice.Channels;
using Scalar = HCDE.Client.VmOpenAlStart1432Slice.Scalar;
using Vector = HCDE.Client.VmOpenAlStart1432Slice.Vector;
using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;
using CallbackStream = HCDE.Client.VmOpenAlStreamHost1434Slice.Stream;

namespace HCDE.Client.Tests;

public class VmOpenAlStreamHost1434SliceTests
{
    private sealed class Capture : VmOpenAlStreamHost1434Slice.Backend
    {
        public List<string> Calls { get; } = [];
        private readonly Queue<uint> queue = new();
        public Channel? Lowest { get; set; }
        public bool FailAllocation { get; set; }
        public bool FailClear { get; set; }
        private bool error;
        public override float MusicVolume => 1;
        public override bool SupportsUhj => true;
        public override float StereoWidth => 1;
        public override bool SupportsSourceLatency => false;
        public override bool HasEnvironmentSlot => true;
        public override bool SupportsSourceRadius => true;
        public override bool SupportsSpatialize => true;
        public override bool SupportsDirectChannelsRemix => true;
        public override MusicMode Mode => MusicMode.SuperStereo;
        public override Channel? FindLowestChannel() => Lowest;
        public override void ZeroVector(uint source, Vector vector) => Calls.Add($"zero:{vector}");
        public override void SetScalar(uint source, Scalar scalar, float value) =>
            Calls.Add(FormattableString.Invariant($"{scalar}:{value}"));
        public override void SetRelative(uint source, bool relative) => Calls.Add($"relative:{relative}");
        public override void SetLooping(uint source, bool looping) => Calls.Add($"loop:{looping}");
        public override void ClearAirAbsorption(uint source) => Calls.Add("air");
        public override void ClearDirectFilter(uint source) => Calls.Add("direct filter");
        public override void ClearAuxiliarySend(uint source) => Calls.Add("send");
        public override void SetAutomaticSpatialization(uint source) => Calls.Add("spatial");
        public override void SetSuperStereo(uint source, bool enabled) => Calls.Add($"stereo:{enabled}");
        public override void SetDirectChannelsRemix(uint source, bool enabled) => Calls.Add($"remix:{enabled}");
        public override void GenerateBuffers(Span<uint> buffers)
        {
            buffers[0] = 101;
            if (FailAllocation)
            {
                error = true;
                return;
            }
            buffers[1] = 102;
            buffers[2] = 103;
            buffers[3] = 104;
        }
        public override void DeleteBuffers(ReadOnlySpan<uint> buffers) => Calls.Add("delete:" + string.Join(",", buffers.ToArray()));
        public override void Rewind(uint source) => Calls.Add($"rewind:{source}");
        public override void Report(string message) => Calls.Add(message);
        public override void SetGain(uint source, float gain) => Calls.Add(FormattableString.Invariant($"gain:{gain}"));
        public override void SetStereoWidth(uint source, float width) => Calls.Add(FormattableString.Invariant($"width:{width}"));
        public override void ClearQueue(uint source)
        {
            Calls.Add("clear");
            if (FailClear) error = true;
            else queue.Clear();
        }
        public override void Upload(uint buffer, Format format, ReadOnlySpan<byte> data, int rate) =>
            Calls.Add($"upload:{buffer}:{format}:{data.Length}:{rate}");
        public override void Queue(uint source, uint buffer) => queue.Enqueue(buffer);
        public override uint Unqueue(uint source) => queue.Dequeue();
        public override void Play(uint source) => Calls.Add("play");
        public override void Stop(uint source) => Calls.Add("stop");
        public override void Pause(uint source) => Calls.Add("pause");
        public override SourceState GetState(uint source) => SourceState.Playing;
        public override int GetProcessedCount(uint source) => queue.Count == 0 ? 0 : 1;
        public override int GetQueuedCount(uint source) => queue.Count;
        public override int GetSampleOffset(uint source) => 0;
        public override LatencyOffset GetLatencyOffset(uint source) => default;
        public override void ReadGain(uint source) { }
        public override string? GetError()
        {
            if (!error) return null;
            error = false;
            return "OpenAL error";
        }
    }

    [Fact]
    public void SetupEvictsAnEffectAndDisposalReturnsTheSourceAndBuffers()
    {
        var low = new Channel { Source = 9 };
        var channels = new VmOpenAlChannels1426Slice(new VmOpenAlChannels1426SliceTests.Capture());
        channels.TrackSource(9, true, true);
        var backend = new Capture { Lowest = low };
        using var host = new VmOpenAlStreamHost1434Slice(backend, channels);
        var stream = Assert.IsType<CallbackStream>(host.CreateStream(EmptyRequest));
        Assert.Null(low.Source);
        Assert.Empty(channels.ActiveSources);
        Assert.Empty(channels.FreeSources);
        Assert.Equal(new[] { "zero:Direction", "zero:Velocity", "zero:Position", "MaxGain:1", "gain:1", "Pitch:1",
            "DopplerFactor:0", "RolloffFactor:0", "SecondsOffset:0", "relative:True", "loop:False",
            "RoomRolloffFactor:0", "air", "direct filter", "send", "Radius:0", "spatial", "stereo:True",
            "width:1", "remix:False" }, backend.Calls);
        stream.Dispose();
        stream.Dispose();
        Assert.Equal(9u, Assert.Single(channels.FreeSources));
        Assert.Equal(new[] { "rewind:9", "clear", "delete:101,102,103,104" }, backend.Calls.TakeLast(3));
    }

    [Fact]
    public void AllocationAndFormatFailuresReleaseAllAcquiredResources()
    {
        var channels = new VmOpenAlChannels1426Slice(new VmOpenAlChannels1426SliceTests.Capture());
        channels.RegisterFreeSource(9);
        var backend = new Capture { FailAllocation = true };
        using var host = new VmOpenAlStreamHost1434Slice(backend, channels);
        Assert.Null(host.CreateStream(EmptyRequest));
        Assert.Equal(9u, Assert.Single(channels.FreeSources));
        Assert.Equal("delete:101", backend.Calls[^1]);
        backend.FailAllocation = false;
        Assert.Null(host.CreateStream(EmptyRequest with { Channels = (Channels)42 }));
        Assert.Equal(9u, Assert.Single(channels.FreeSources));
        Assert.Contains("Unhandled audio format: 42, Int16", backend.Calls);
        Assert.Equal("delete:101,102,103,104", backend.Calls[^1]);
    }

    [Fact]
    public void FailedResetKeepsTheSourceOutOfTheFreePool()
    {
        var channels = new VmOpenAlChannels1426Slice(new VmOpenAlChannels1426SliceTests.Capture());
        channels.RegisterFreeSource(9);
        var backend = new Capture { FailClear = true };
        using var host = new VmOpenAlStreamHost1434Slice(backend, channels);
        var stream = Assert.IsType<CallbackStream>(host.CreateStream(EmptyRequest));
        stream.Dispose();
        Assert.Empty(channels.FreeSources);
        Assert.Contains("Could not reset stream source 9: OpenAL error", backend.Calls);
        Assert.Equal("delete:101,102,103,104", backend.Calls[^1]);
    }

    [Fact]
    public void WorkerRefillsAFrameAlignedStreamAndStopsBeforeRelease()
    {
        var channels = new VmOpenAlChannels1426Slice(new VmOpenAlChannels1426SliceTests.Capture());
        channels.RegisterFreeSource(9);
        var backend = new Capture();
        using var refill = new ManualResetEventSlim();
        using var host = new VmOpenAlStreamHost1434Slice(backend, channels);
        var fills = 0;
        var request = EmptyRequest with { Callback = (stream, data, userData) =>
        {
            Assert.IsType<CallbackStream>(stream);
            Assert.Equal(4, data.Length);
            Assert.Same(refill, userData);
            if (++fills == 5) refill.Set();
            return true;
        }, UserData = refill };
        var stream = Assert.IsType<CallbackStream>(host.CreateStream(request));
        stream.Play(false, 1);
        Assert.True(refill.Wait(TimeSpan.FromSeconds(5)));
        host.Dispose();
        Assert.True(fills >= 5);
        Assert.Equal(9u, Assert.Single(channels.FreeSources));
        Assert.Equal("delete:101,102,103,104", backend.Calls[^1]);
        Assert.Throws<ObjectDisposedException>(() => stream.Play(false, 1));
    }

    private static Request EmptyRequest => new((_, _, _) => false, 3, SampleType.Int16, Channels.Mono, 48000, null);
}
