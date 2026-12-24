using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;

namespace HCDE.Client;

/// <summary>OpenAL buffer lifecycle, length queries and volume propagation from oalsound.cpp.</summary>
public sealed class VmOpenAlBuffers1427Slice(
    VmOpenAlBuffers1427Slice.Backend backend,
    VmOpenAlChannels1426Slice channels)
{
    public enum Format { Mono8, Stereo8, Mono16, Stereo16 }
    public enum BufferProperty { Bits, Channels, Frequency, Size }
    public sealed record ActiveChannel(Channel Channel, float Volume);
    public abstract class Backend
    {
        public abstract IEnumerable<ActiveChannel>? ActiveChannels();
        public abstract void DeferUpdates();
        public abstract void SetGain(uint source, float maximum, float gain);
        public abstract void ProcessUpdates();
        public abstract IEnumerable<Action<float>> StreamUpdates();
        public abstract bool IsBuffer(uint buffer);
        public abstract int GetBufferProperty(uint buffer, BufferProperty property);
        public abstract void ReadOutputRate(ref int rate);
        public abstract uint GenerateBuffer();
        public abstract void BufferData(uint buffer, Format format, ReadOnlySpan<byte> data, int frequency);
        public abstract void DeleteBuffer(uint buffer);
        public abstract string? GetError();
        public abstract bool SupportsLoopPoints { get; }
        public abstract void SetLoopPoints(uint buffer, int start, int end);
        public abstract uint GetSourceBuffer(uint source);
        public abstract void Report(string message);
    }

    private bool warnedAboutLoops;
    public float MusicVolume { get; private set; } = 1;

    public void SetSfxVolume(float volume)
    {
        channels.SfxVolume = volume;
        var active = backend.ActiveChannels();
        if (active is null) return;
        foreach (var item in active)
        {
            if (item.Channel.Source is not uint source) continue;
            backend.DeferUpdates();
            backend.SetGain(source, channels.SfxVolume, channels.SfxVolume * item.Volume);
        }
        backend.ProcessUpdates();
        backend.GetError();
    }

    public void SetMusicVolume(float volume)
    {
        MusicVolume = volume;
        UpdateMusicParams();
    }

    public void UpdateMusicParams()
    {
        foreach (var update in backend.StreamUpdates()) update(MusicVolume);
    }

    public uint GetMilliseconds(uint buffer)
    {
        if (buffer == 0 || !backend.IsBuffer(buffer)) return 0;
        var bits = backend.GetBufferProperty(buffer, BufferProperty.Bits);
        var channelCount = backend.GetBufferProperty(buffer, BufferProperty.Channels);
        var frequency = backend.GetBufferProperty(buffer, BufferProperty.Frequency);
        var length = backend.GetBufferProperty(buffer, BufferProperty.Size);
        if (backend.GetError() is not null || frequency <= 0) return 0;
        var frames = FrameCount(length, channelCount, bits);
        var milliseconds = frames * 1000.0 / frequency;
        return milliseconds <= uint.MaxValue ? (uint)milliseconds : 0;
    }

    public uint GetSampleLength(uint buffer)
    {
        if (buffer == 0) return 0;
        var bits = backend.GetBufferProperty(buffer, BufferProperty.Bits);
        var channelCount = backend.GetBufferProperty(buffer, BufferProperty.Channels);
        var length = backend.GetBufferProperty(buffer, BufferProperty.Size);
        return backend.GetError() is null ? FrameCount(length, channelCount, bits) : 0;
    }

    private static uint FrameCount(int bytes, int channelCount, int bits)
    {
        var frameBytes = (long)channelCount * bits / 8;
        return bytes >= 0 && channelCount > 0 && bits > 0 && frameBytes > 0 ? (uint)(bytes / frameBytes) : 0;
    }

    public float GetOutputRate()
    {
        var rate = 44100;
        backend.ReadOutputRate(ref rate);
        return rate;
    }

    public uint LoadSoundRaw(Span<byte> data, int frequency, int channelCount, int bits, int loopStart, int loopEnd)
    {
        if (data.IsEmpty) return 0;
        if (bits == -8)
        {
            for (var index = 0; index < data.Length; index++) data[index] ^= 0x80;
            bits = 8;
        }
        Format? format = (bits, channelCount) switch
        {
            (8, 1) => Format.Mono8,
            (8, 2) => Format.Stereo8,
            (16, 1) => Format.Mono16,
            (16, 2) => Format.Stereo16,
            _ => null
        };
        if (format is null || frequency <= 0)
        {
            backend.Report(FormattableString.Invariant($"Unhandled format: {bits} bit, {channelCount} channel, {frequency} hz\n"));
            return 0;
        }
        var frameBytes = channelCount * bits / 8;
        var length = data.Length - data.Length % frameBytes;
        var buffer = backend.GenerateBuffer();
        var loaded = false;
        try
        {
            backend.BufferData(buffer, format.Value, data[..length], frequency);
            if (backend.GetError() is { } error)
            {
                backend.Report($"Failed to buffer data: {error}\n");
                return 0;
            }
            if (loopStart > 0 || loopEnd > 0)
                ApplyLoopPoints(buffer, length / frameBytes, loopStart, loopEnd);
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

    private void ApplyLoopPoints(uint buffer, int frames, int start, int end)
    {
        if (backend.SupportsLoopPoints)
        {
            start = Math.Max(start, 0);
            if (end < start) end = frames;
            backend.Report(FormattableString.Invariant($"Setting loop points {start} -> {end}\n"));
            backend.SetLoopPoints(buffer, start, end);
            backend.GetError();
        }
        else if (!warnedAboutLoops)
        {
            warnedAboutLoops = true;
            backend.Report("Loop points not supported!\n");
        }
    }

    public void UnloadSound(uint buffer)
    {
        if (buffer == 0) return;
        var active = backend.ActiveChannels()?.ToArray() ?? [];
        foreach (var item in active)
        {
            if (item.Channel.Source is uint source && backend.GetSourceBuffer(source) == buffer)
                channels.StopChannel(item.Channel);
        }
        backend.DeleteBuffer(buffer);
        backend.GetError();
    }
}
