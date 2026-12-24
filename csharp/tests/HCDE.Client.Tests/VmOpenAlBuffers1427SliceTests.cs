using static HCDE.Client.VmOpenAlBuffers1427Slice;
using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;

namespace HCDE.Client.Tests;

public class VmOpenAlBuffers1427SliceTests
{
    internal sealed class Capture(List<string> trace) : Backend
    {
        public List<ActiveChannel>? Active { get; set; } = [];
        public bool FailUpload { get; set; }
        public bool ThrowUpload { get; set; }
        public bool SupportsLoops { get; set; } = true;
        public int Frequency { get; set; } = 1000;
        public override IEnumerable<ActiveChannel>? ActiveChannels() => Active;
        public override void DeferUpdates() => trace.Add("defer");
        public override void SetGain(uint source, float maximum, float gain) =>
            trace.Add(FormattableString.Invariant($"gain:{source}:{maximum}:{gain}"));
        public override void ProcessUpdates() => trace.Add("process");
        public override IEnumerable<Action<float>> StreamUpdates() =>
            [volume => trace.Add(FormattableString.Invariant($"music:{volume}"))];
        public override bool IsBuffer(uint buffer) { trace.Add($"is:{buffer}"); return buffer == 42; }
        public override int GetBufferProperty(uint buffer, BufferProperty property)
        {
            trace.Add($"{buffer}:{property}");
            return property switch
            {
                BufferProperty.Bits => 16,
                BufferProperty.Channels => 2,
                BufferProperty.Frequency => Frequency,
                _ => 15
            };
        }
        public override void ReadOutputRate(ref int rate) => trace.Add($"default:{rate}");
        public override uint GenerateBuffer() { trace.Add("generate"); return 42; }
        public override void BufferData(uint buffer, Format format, ReadOnlySpan<byte> data, int frequency)
        {
            trace.Add($"upload:{buffer}:{format}:{Convert.ToHexString(data)}:{frequency}");
            if (ThrowUpload) throw new IOException("Upload failed");
        }
        public override void DeleteBuffer(uint buffer) => trace.Add($"delete:{buffer}");
        public override string? GetError()
        {
            trace.Add("error");
            if (!FailUpload) return null;
            FailUpload = false;
            return "bad format";
        }
        public override bool SupportsLoopPoints => SupportsLoops;
        public override void SetLoopPoints(uint buffer, int start, int end) => trace.Add($"loop:{buffer}:{start}:{end}");
        public override uint GetSourceBuffer(uint source) { trace.Add($"bound:{source}"); return source == 7 ? 42u : 18u; }
        public override void Report(string message) => trace.Add(message);
    }

    [Fact]
    public void RawUploadAlignsFramesAndNormalizesLoopPoints()
    {
        var trace = new List<string>();
        var backend = new Capture(trace);
        var buffers = new VmOpenAlBuffers1427Slice(backend, new(new VmOpenAlChannels1426SliceTests.Capture()));
        byte[] data = [0, 128, 255, 1, 2];
        Assert.Equal(42u, buffers.LoadSoundRaw(data, 22050, 2, -8, 1, -1));
        Assert.Equal(new byte[] { 128, 0, 127, 129, 130 }, data);
        Assert.Equal(new[] { "generate", "upload:42:Stereo8:80007F81:22050", "error",
            "Setting loop points 1 -> 2\n", "loop:42:1:2", "error" }, trace);
        backend.SupportsLoops = false;
        trace.Clear();
        buffers.LoadSoundRaw(data, 22050, 1, 8, 0, 1);
        buffers.LoadSoundRaw(data, 22050, 1, 8, 0, 1);
        Assert.Single(trace, item => item == "Loop points not supported!\n");
    }

    [Fact]
    public void FailedUploadDeletesGeneratedBufferAndPropagatesExceptions()
    {
        var trace = new List<string>();
        var backend = new Capture(trace) { FailUpload = true };
        var buffers = new VmOpenAlBuffers1427Slice(backend, new(new VmOpenAlChannels1426SliceTests.Capture()));
        Assert.Equal(0u, buffers.LoadSoundRaw([1, 2], 1000, 1, 8, 0, 0));
        Assert.Equal(new[] { "generate", "upload:42:Mono8:0102:1000", "error",
            "Failed to buffer data: bad format\n", "delete:42", "error" }, trace);
        trace.Clear();
        Assert.Equal(0u, buffers.LoadSoundRaw([1, 2], 0, 1, 8, 0, 0));
        Assert.Equal("Unhandled format: 8 bit, 1 channel, 0 hz\n", Assert.Single(trace));
        trace.Clear();
        backend.ThrowUpload = true;
        Assert.Throws<IOException>(() => buffers.LoadSoundRaw([1, 2], 1000, 1, 8, 0, 0));
        Assert.Equal(new[] { "generate", "upload:42:Mono8:0102:1000", "delete:42", "error" }, trace);
    }

    [Fact]
    public void QueriesAndVolumeUseNativeOrderAndSharedChannelState()
    {
        var trace = new List<string>();
        var backend = new Capture(trace);
        var channels = new VmOpenAlChannels1426Slice(new VmOpenAlChannels1426SliceTests.Capture());
        var buffers = new VmOpenAlBuffers1427Slice(backend, channels);
        Assert.Equal(3u, buffers.GetMilliseconds(42));
        Assert.Equal(3u, buffers.GetSampleLength(42));
        Assert.Equal(44100f, buffers.GetOutputRate());
        backend.Active = [new(new Channel(), 1), new(new Channel { Source = 7 }, 0.5f)];
        buffers.SetSfxVolume(0.5f);
        Assert.Equal(0.5f, channels.SfxVolume);
        buffers.SetMusicVolume(0.25f);
        Assert.Equal(new[] { "is:42", "42:Bits", "42:Channels", "42:Frequency", "42:Size", "error",
            "42:Bits", "42:Channels", "42:Size", "error", "default:44100", "defer", "gain:7:0.5:0.25",
            "process", "error", "music:0.25" }, trace);
        backend.Frequency = 0;
        Assert.Equal(0u, buffers.GetMilliseconds(42));
    }

    [Fact]
    public void UnloadStopsOnlyMatchingChannelsBeforeDeletingBuffer()
    {
        var channelBackend = new VmOpenAlChannels1426SliceTests.Capture();
        var trace = channelBackend.Calls;
        var backend = new Capture(trace);
        var channels = new VmOpenAlChannels1426Slice(channelBackend);
        var buffers = new VmOpenAlBuffers1427Slice(backend, channels);
        var first = new Channel { Source = 7 };
        var second = new Channel { Source = 9 };
        backend.Active = [new(first, 1), new(second, 1)];
        buffers.UnloadSound(42);
        Assert.Null(first.Source);
        Assert.Equal(9u, second.Source);
        Assert.Equal(new[] { "bound:7", "end", "rewind:7", "clear:7", "error", "done", "bound:9", "delete:42", "error" }, trace);
    }
}
