using static HCDE.Client.VmOpenAlStream1433Slice;
using Format = HCDE.Client.VmOpenAlDecoded1429Slice.Format;

namespace HCDE.Client.Tests;

public class VmOpenAlStream1433SliceTests
{
    private sealed class Capture : Backend
    {
        public List<string> Calls { get; } = [];
        public Queue<uint> Queued { get; } = new();
        public Queue<string?> Errors { get; } = new();
        public SourceState State { get; set; } = SourceState.Initial;
        public int Processed { get; set; }
        public bool Latency { get; set; }
        public override float MusicVolume => 0.5f;
        public override bool SupportsUhj => true;
        public override float StereoWidth => 0.75f;
        public override bool SupportsSourceLatency => Latency;
        public override void SetGain(uint source, float gain) => Calls.Add(FormattableString.Invariant($"gain:{gain}"));
        public override void SetStereoWidth(uint source, float width) => Calls.Add(FormattableString.Invariant($"width:{width}"));
        public override void ClearQueue(uint source) { Calls.Add("clear"); Queued.Clear(); }
        public override void Upload(uint buffer, Format format, ReadOnlySpan<byte> data, int rate) =>
            Calls.Add($"upload:{buffer}:{format}:{rate}:{Convert.ToHexString(data)}");
        public override void Queue(uint source, uint buffer) { Calls.Add($"queue:{buffer}"); Queued.Enqueue(buffer); }
        public override uint Unqueue(uint source) { Calls.Add("unqueue"); return Queued.Dequeue(); }
        public override void Play(uint source) { Calls.Add("play"); State = SourceState.Playing; }
        public override void Stop(uint source) { Calls.Add("stop"); State = SourceState.Stopped; }
        public override void Pause(uint source) { Calls.Add("pause"); State = SourceState.Paused; }
        public override SourceState GetState(uint source) { Calls.Add("state"); return State; }
        public override int GetProcessedCount(uint source) { Calls.Add("processed"); return Processed; }
        public override int GetQueuedCount(uint source) { Calls.Add("queued"); return Queued.Count; }
        public override int GetSampleOffset(uint source) { Calls.Add("sample"); return 3; }
        public override LatencyOffset GetLatencyOffset(uint source)
        {
            Calls.Add("latency");
            return new((5L << 32) + (1L << 31), 320);
        }
        public override void ReadGain(uint source) => Calls.Add("read gain");
        public override string? GetError()
        {
            Calls.Add("error");
            return Errors.TryDequeue(out var error) ? error : null;
        }
    }

    [Fact]
    public void PlayQueuesPartialDataAndLiveVolumeChangesDoNotResetPlayback()
    {
        var backend = new Capture();
        var remaining = 2;
        var stream = Open(backend, (_, data) =>
        {
            if (remaining-- <= 0) return false;
            data.Fill(7);
            return true;
        });
        Assert.True(stream.IsEnded());
        Assert.True(stream.Play(true, 0.5f));
        Assert.Equal(new[] { "gain:0.25", "width:0.75", "error", "clear", "upload:1:Mono16:48000:07070707",
            "queue:1", "upload:2:Mono16:48000:07070707", "queue:2", "error", "play", "error" }, backend.Calls);
        backend.Calls.Clear();
        Assert.True(stream.Play(false, 1));
        stream.SetVolume(0.25f);
        stream.UpdateParams();
        Assert.Equal(new[] { "gain:0.5", "width:0.75", "error", "gain:0.125", "width:0.75", "error",
            "gain:0.125", "width:0.75", "error" }, backend.Calls);
        Assert.True(stream.SetPaused(true));
        Assert.Equal("Ready, paused, 48000Hz", stream.GetStats());
        Assert.True(stream.SetPaused(false));
        stream.Stop();
        Assert.True(stream.IsEnded());
        Assert.Empty(backend.Queued);
        Assert.Equal(new[] { "stop", "clear", "error" }, backend.Calls.TakeLast(3));
    }

    [Fact]
    public void PositionsTrackQueueHeadUnderrunsAndLatency()
    {
        var backend = new Capture { Latency = true };
        var stream = Open(backend, (_, _) => true);
        Assert.Equal(default, stream.GetPlayPosition());
        Assert.True(stream.Play(false, 1));
        Assert.Equal(new Position(5, 320), stream.GetPlayPosition());
        backend.State = SourceState.Stopped;
        Assert.Equal(new Position(8, 320), stream.GetPlayPosition());
        backend.Processed = 2;
        Assert.True(stream.Process());
        Assert.Equal(new uint[] { 3, 4, 1, 2 }, backend.Queued);
        Assert.Equal(new Position(9, 320), stream.GetPlayPosition());
        backend.Latency = false;
        Assert.Equal(new Position(7, 0), stream.GetPlayPosition());
        Assert.Equal(new[] { "queued", "sample", "state" }, backend.Calls.TakeLast(3));
    }

    [Fact]
    public void ExhaustedUnderrunEndsAndSourceErrorsAreReported()
    {
        var backend = new Capture();
        var remaining = 1;
        var stream = Open(backend, (_, _) => remaining-- > 0);
        Assert.True(stream.Play(false, 1));
        backend.State = SourceState.Stopped;
        backend.Processed = 1;
        Assert.False(stream.Process());
        Assert.True(stream.IsEnded());
        Assert.Equal(new Position(2, 0), stream.GetPlayPosition());
        Assert.False(stream.Play(false, 1));
        backend.Errors.Enqueue("invalid source");
        Assert.Equal("Error getting stats: invalid source", stream.GetStats());
        remaining = 1;
        Assert.True(stream.Play(false, 1));
        backend.Errors.Enqueue("read failure");
        Assert.False(stream.Process());
        Assert.True(stream.IsEnded());
    }

    private static VmOpenAlStream1433Slice Open(Capture backend, FillBuffer fill) =>
        new(backend, new object(), 9, [1, 2, 3, 4], Format.Mono16, 48000, 4, 2, fill);
}
