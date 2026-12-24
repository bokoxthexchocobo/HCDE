using static HCDE.Client.VmOpenAlDecoded1429Slice;
using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;
using Channels = HCDE.Client.VmMusicStreams1418Slice.Channels;
using SampleType = HCDE.Client.VmMusicStreams1418Slice.SampleType;

namespace HCDE.Client.Tests;

public class VmOpenAlDecoded1429SliceTests
{
    private sealed class Input(Capture owner) : Decoder
    {
        private int reads;
        public override DecoderInfo GetInfo() => owner.Info;
        public override int Read(Span<byte> destination)
        {
            owner.Trace.Add($"read:{destination.Length}");
            if (owner.InvalidRead) return destination.Length + 1;
            if (reads++ >= 2) return 0;
            destination[..4].Fill((byte)reads);
            return 4;
        }
        public override void Dispose() => owner.Trace.Add("decoder:close");
    }

    private sealed class Capture : Backend
    {
        public List<string> Trace { get; } = [];
        public DecoderInfo Info { get; set; } = new(1000, Channels.Mono, SampleType.Int16);
        public bool InvalidRead { get; set; }
        public bool Connected { get; set; } = true;
        public string? UploadError { get; set; }
        public ulong StartTime { get; private set; }
        public override LoopTags? FindLoopTags(ReadOnlyMemory<byte> encoded)
        {
            Trace.Add("tags"); return new(1, false, 2, false);
        }
        public override Decoder CreateDecoder(ReadOnlyMemory<byte> encoded, bool decodeSound)
        {
            Trace.Add($"decoder:{decodeSound}"); return new Input(this);
        }
        public override uint GenerateBuffer() { Trace.Add("allocate"); return 42; }
        public override void BufferData(uint buffer, Format format, ReadOnlySpan<byte> data, int rate) =>
            Trace.Add($"{buffer}:{format}:{Convert.ToHexString(data)}:{rate}");
        public override string? GetError() { Trace.Add("error"); return UploadError; }
        public override void DeleteBuffer(uint buffer) => Trace.Add($"delete:{buffer}");
        public override bool SupportsLoopPoints => true;
        public override void SetLoopPoints(uint buffer, int start, int end) => Trace.Add($"loop:{buffer}:{start}:{end}");
        public override void Print(string message) => Trace.Add(message);
        public override void Notify(string message) => Trace.Add(message);
        public override void ProcessUpdates() => Trace.Add("process");
        public override bool SupportsDisconnect => true;
        public override void ReadConnected(ref bool connected) { Trace.Add($"connected:{connected}"); connected = Connected; }
        public override void ResetSound() => Trace.Add("reset");
        public override void PurgeStoppedSources() => Trace.Add("purge");
        public override bool HasDevice => true;
        public override long SteadyClockNanoseconds() => 1_000_000_000;
        public override void SetStartTime(Channel channel, ulong nanoseconds) => StartTime = nanoseconds;
        public override void ReadGain(uint source, ref float gain) { Trace.Add($"gain:{source}"); gain = 0.5f; }
        public override float RolloffGain(Channel channel, float scaledDistance)
        {
            Trace.Add(FormattableString.Invariant($"rolloff:{scaledDistance}"));
            return 0.25f;
        }
    }

    [Fact]
    public void DecodingClosesReaderBeforeUploadAndScalesLoopTags()
    {
        var backend = new Capture();
        var renderer = new VmOpenAlDecoded1429Slice(backend);
        Assert.Equal(42u, renderer.LoadSound(new byte[] { 9 }, -1, -1));
        Assert.Equal(new[] { "tags", "decoder:True", "read:32768", "read:4", "read:8", "decoder:close",
            "allocate", "42:Mono16:0101010102020202:1000", "error", "Setting loop points 1 -> 2\n", "loop:42:1:2" }, backend.Trace);
        backend.Trace.Clear();
        backend.Info = new(1000, Channels.Stereo, SampleType.Float32);
        Assert.Equal(42u, renderer.LoadSound(new byte[] { 9 }, 2, -1));
        Assert.DoesNotContain("tags", backend.Trace);
        Assert.Contains("loop:42:0:1", backend.Trace);
        Assert.Equal(4, SampleTypeSize(SampleType.Float32));
        Assert.Equal(2, ChannelCount(Channels.Stereo));
        Assert.Equal(Format.StereoFloat32, GetFormat(SampleType.Float32, Channels.Stereo));
    }

    [Fact]
    public void FailedReadsAndUploadsReleaseOwnedResources()
    {
        var backend = new Capture { InvalidRead = true };
        var renderer = new VmOpenAlDecoded1429Slice(backend);
        Assert.Throws<InvalidDataException>(() => renderer.LoadSound(new byte[] { 9 }, 0, 1));
        Assert.Equal("decoder:close", backend.Trace[^1]);
        Assert.DoesNotContain("allocate", backend.Trace);
        backend.InvalidRead = false;
        backend.UploadError = "rejected";
        Assert.Equal(0u, renderer.LoadSound(new byte[] { 9 }, 0, 1));
        Assert.Equal(new[] { "Failed to buffer data: rejected\n", "delete:42", "error" }, backend.Trace.TakeLast(3));
        backend.Trace.Clear();
        backend.Info = new(1000, (Channels)9, SampleType.UInt8);
        Assert.Equal(0u, renderer.LoadSound(new byte[] { 9 }, 0, 1));
        Assert.Equal(new[] { "decoder:True", "decoder:close", "Unsupported audio format: (invalid channel config), Unsigned 8-bit\n" }, backend.Trace);
    }

    [Fact]
    public void DisconnectResetsBeforePurgingAndAudibilityAppliesRolloff()
    {
        var backend = new Capture { Connected = false };
        var renderer = new VmOpenAlDecoded1429Slice(backend);
        Assert.True(renderer.IsValid());
        renderer.UpdateSounds();
        Assert.Equal(new[] { "process", "connected:True", "Sound device disconnected; restarting...\n", "reset" }, backend.Trace);
        backend.Connected = true;
        backend.Trace.Clear();
        renderer.UpdateSounds();
        Assert.Equal(new[] { "process", "connected:True", "purge" }, backend.Trace);
        var channel = new Channel { Source = 7, DistanceScale = 2 };
        var channels = new VmOpenAlChannels1426Slice(new VmOpenAlChannels1426SliceTests.Capture());
        channels.UpdateSoundParams3D(default, channel, false, new(3, 0, 0), default);
        renderer.MarkStartTime(channel, 0.25f);
        Assert.Equal(750_000_000ul, backend.StartTime);
        Assert.Equal(0.125f, renderer.GetAudibility(channel));
        Assert.Equal(new[] { "gain:7", "error", "rolloff:6" }, backend.Trace.TakeLast(3));
        Assert.Equal(0, renderer.GetAudibility(null));
    }
}
