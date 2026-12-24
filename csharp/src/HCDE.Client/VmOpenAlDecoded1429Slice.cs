using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;
using Channels = HCDE.Client.VmMusicStreams1418Slice.Channels;
using SampleType = HCDE.Client.VmMusicStreams1418Slice.SampleType;

namespace HCDE.Client;

/// <summary>Decoded buffers and renderer updates from oalsound.cpp.</summary>
public sealed class VmOpenAlDecoded1429Slice(VmOpenAlDecoded1429Slice.Backend backend)
{
    public enum Format { Mono8, Stereo8, Mono16, Stereo16, MonoFloat32, StereoFloat32 }
    public readonly record struct DecoderInfo(int Rate, Channels Channels, SampleType Type);
    public readonly record struct LoopTags(uint Start, bool StartIsSamples, uint End, bool EndIsSamples);
    public abstract class Decoder : IDisposable
    {
        public abstract DecoderInfo GetInfo();
        public abstract int Read(Span<byte> destination);
        public abstract void Dispose();
    }

    public abstract class Backend
    {
        public abstract LoopTags? FindLoopTags(ReadOnlyMemory<byte> encoded);
        public abstract Decoder? CreateDecoder(ReadOnlyMemory<byte> encoded, bool decodeSound);
        public abstract uint GenerateBuffer();
        public abstract void BufferData(uint buffer, Format format, ReadOnlySpan<byte> data, int rate);
        public abstract string? GetError();
        public abstract void DeleteBuffer(uint buffer);
        public abstract bool SupportsLoopPoints { get; }
        public abstract void SetLoopPoints(uint buffer, int start, int end);
        public abstract void Print(string message);
        public abstract void Notify(string message);
        public abstract void ProcessUpdates();
        public abstract bool SupportsDisconnect { get; }
        public abstract void ReadConnected(ref bool connected);
        public abstract void ResetSound();
        public abstract void PurgeStoppedSources();
        public abstract bool HasDevice { get; }
        public abstract long SteadyClockNanoseconds();
        public abstract void SetStartTime(Channel channel, ulong nanoseconds);
        public abstract void ReadGain(uint source, ref float gain);
        public abstract float RolloffGain(Channel channel, float scaledDistance);
    }

    public static int SampleTypeSize(SampleType type) => type switch
    {
        SampleType.UInt8 => 1,
        SampleType.Int16 => 2,
        SampleType.Float32 => 4,
        _ => 0
    };

    public static int ChannelCount(Channels channels) => channels switch
    {
        Channels.Mono => 1,
        Channels.Stereo => 2,
        _ => 0
    };

    public static Format? GetFormat(SampleType type, Channels channels) => (type, channels) switch
    {
        (SampleType.UInt8, Channels.Mono) => Format.Mono8,
        (SampleType.UInt8, Channels.Stereo) => Format.Stereo8,
        (SampleType.Int16, Channels.Mono) => Format.Mono16,
        (SampleType.Int16, Channels.Stereo) => Format.Stereo16,
        (SampleType.Float32, Channels.Mono) => Format.MonoFloat32,
        (SampleType.Float32, Channels.Stereo) => Format.StereoFloat32,
        _ => null
    };

    public uint LoadSound(ReadOnlyMemory<byte> encoded, int defaultLoopStart, int defaultLoopEnd)
    {
        var tags = defaultLoopStart >= 0
            ? new LoopTags((uint)defaultLoopStart, true, unchecked((uint)defaultLoopEnd), true)
            : backend.FindLoopTags(encoded) ?? new LoopTags(0, false, uint.MaxValue, false);
        var decoder = backend.CreateDecoder(encoded, true);
        if (decoder is null) return 0;

        DecoderInfo info;
        Format? format;
        byte[] data = [];
        var total = 0;
        using (decoder)
        {
            info = decoder.GetInfo();
            format = GetFormat(info.Type, info.Channels);
            if (format is not null)
            {
                data = new byte[32768];
                while (true)
                {
                    var count = decoder.Read(data.AsSpan(total));
                    if (count == 0) break;
                    if (count < 0 || count > data.Length - total)
                        throw new InvalidDataException("The sound decoder returned an invalid byte count.");
                    total += count;
                    Array.Resize(ref data, checked(total * 2));
                }
            }
        }
        if (format is null)
        {
            backend.Print($"Unsupported audio format: {VmSoundBackend1422Slice.GetChannelConfigName((int)info.Channels)}, {VmSoundBackend1422Slice.GetSampleTypeName((int)info.Type)}\n");
            return 0;
        }
        if (total == 0) return 0;

        var buffer = backend.GenerateBuffer();
        var loaded = false;
        try
        {
            backend.BufferData(buffer, format.Value, data.AsSpan(0, total), info.Rate);
            if (backend.GetError() is { } error)
            {
                backend.Print($"Failed to buffer data: {error}\n");
                return 0;
            }

            var start = tags.StartIsSamples ? tags.Start : ScaleMilliseconds(tags.Start, info.Rate);
            var end = tags.EndIsSamples || tags.End == uint.MaxValue ? tags.End : ScaleMilliseconds(tags.End, info.Rate);
            var samples = (uint)(total / (SampleTypeSize(info.Type) * ChannelCount(info.Channels)));
            if (start > samples) start = 0;
            if (end > samples) end = samples;
            if (end > start && backend.SupportsLoopPoints)
            {
                backend.Notify(FormattableString.Invariant($"Setting loop points {start} -> {end}\n"));
                backend.SetLoopPoints(buffer, (int)start, (int)end);
            }
            loaded = true;
            return buffer;
        }
        finally
        {
            if (!loaded && buffer != 0)
            {
                backend.DeleteBuffer(buffer);
                backend.GetError();
            }
        }
    }

    private static uint ScaleMilliseconds(uint value, int rate) =>
        unchecked((uint)(((long)(int)value * rate) / 1000));

    public void UpdateSounds()
    {
        backend.ProcessUpdates();
        if (backend.SupportsDisconnect)
        {
            var connected = true;
            backend.ReadConnected(ref connected);
            if (!connected)
            {
                backend.Print("Sound device disconnected; restarting...\n");
                backend.ResetSound();
                return;
            }
        }
        backend.PurgeStoppedSources();
    }

    public bool IsValid() => backend.HasDevice;

    public void MarkStartTime(Channel channel, float startTime)
    {
        var seconds = backend.SteadyClockNanoseconds() / 1_000_000_000.0 - startTime;
        backend.SetStartTime(channel, unchecked((ulong)(long)(seconds * 1_000_000_000.0)));
    }

    public float GetAudibility(Channel? channel)
    {
        if (channel?.Source is not uint source) return 0;
        var gain = 0f;
        backend.ReadGain(source, ref gain);
        backend.GetError();
        return gain * backend.RolloffGain(channel, MathF.Sqrt(channel.DistanceSquared) * channel.DistanceScale);
    }
}
