using Format = HCDE.Client.VmOpenAlDecoded1429Slice.Format;

namespace HCDE.Client;

/// <summary>Playback and queue updates for an initialized OpenAL callback stream.</summary>
public sealed class VmOpenAlStream1433Slice
{
    public enum SourceState { Unknown, Initial, Stopped, Playing, Paused }
    public readonly record struct Position(ulong Frames, long LatencyNanoseconds);
    public readonly record struct LatencyOffset(long FixedPointFrames, long Nanoseconds);
    public delegate bool FillBuffer(VmOpenAlStream1433Slice stream, Span<byte> data);

    public abstract class Backend
    {
        public abstract float MusicVolume { get; }
        public abstract bool SupportsUhj { get; }
        public abstract float StereoWidth { get; }
        public abstract bool SupportsSourceLatency { get; }
        public abstract void SetGain(uint source, float gain);
        public abstract void SetStereoWidth(uint source, float width);
        public abstract void ClearQueue(uint source);
        public abstract void Upload(uint buffer, Format format, ReadOnlySpan<byte> data, int rate);
        public abstract void Queue(uint source, uint buffer);
        public abstract uint Unqueue(uint source);
        public abstract void Play(uint source);
        public abstract void Stop(uint source);
        public abstract void Pause(uint source);
        public abstract SourceState GetState(uint source);
        public abstract int GetProcessedCount(uint source);
        public abstract int GetQueuedCount(uint source);
        public abstract int GetSampleOffset(uint source);
        public abstract LatencyOffset GetLatencyOffset(uint source);
        public abstract void ReadGain(uint source);
        public abstract string? GetError();
    }

    private readonly Backend backend;
    private readonly object streamLock;
    private readonly FillBuffer fill;
    private readonly uint source;
    private readonly uint[] buffers;
    private readonly byte[] data;
    private readonly uint framesPerBuffer;
    private readonly int rate;
    private readonly Format format;
    private float volume = 1;
    private ulong offset;
    private bool playing;

    public VmOpenAlStream1433Slice(Backend backend, object streamLock, uint source, ReadOnlySpan<uint> buffers,
        Format format, int rate, int bufferBytes, int frameSize, FillBuffer fill)
    {
        ArgumentOutOfRangeException.ThrowIfZero(source);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bufferBytes);
        if (bufferBytes % frameSize != 0)
            throw new ArgumentException("Expected a whole number of sample frames.", nameof(bufferBytes));
        var bufferIds = buffers.ToArray();
        if (bufferIds.Length != 4 || buffers.Contains(0u) || bufferIds.Distinct().Count() != 4)
            throw new ArgumentException("Expected four distinct OpenAL buffers.", nameof(buffers));
        this.backend = backend;
        this.streamLock = streamLock;
        this.source = source;
        this.buffers = bufferIds;
        this.format = format;
        this.rate = rate;
        this.fill = fill;
        data = new byte[bufferBytes];
        framesPerBuffer = (uint)(bufferBytes / frameSize);
    }

    public bool Play(bool loop, float newVolume)
    {
        lock (streamLock)
        {
            SetVolume(newVolume);
            if (playing) return true;
            offset = 0;
            backend.ClearQueue(source);
            for (var i = 0; i < buffers.Length; i++)
            {
                if (!fill(this, data))
                {
                    if (i == 0) return false;
                    break;
                }
                UploadAndQueue(buffers[i]);
            }
            if (backend.GetError() is not null) return false;
            backend.Play(source);
            playing = backend.GetError() is null;
            return playing;
        }
    }

    public void Stop()
    {
        lock (streamLock)
        {
            if (!playing) return;
            backend.Stop(source);
            backend.ClearQueue(source);
            backend.GetError();
            offset = 0;
            playing = false;
        }
    }

    public void SetVolume(float value)
    {
        lock (streamLock)
        {
            volume = value;
            UpdateParams();
        }
    }

    public void UpdateParams()
    {
        lock (streamLock)
        {
            backend.SetGain(source, backend.MusicVolume * volume);
            if (backend.SupportsUhj) backend.SetStereoWidth(source, backend.StereoWidth);
            backend.GetError();
        }
    }

    public bool SetPaused(bool paused)
    {
        lock (streamLock)
        {
            if (paused) backend.Pause(source);
            else backend.Play(source);
            return backend.GetError() is null;
        }
    }

    public bool IsEnded()
    {
        lock (streamLock) return !playing;
    }

    public Position GetPlayPosition()
    {
        lock (streamLock)
        {
            var queued = backend.GetQueuedCount(source);
            var sample = backend.SupportsSourceLatency
                ? backend.GetLatencyOffset(source)
                : new LatencyOffset((long)backend.GetSampleOffset(source) << 32, 0);
            var state = backend.GetState(source);
            return state switch
            {
                SourceState.Initial => default,
                SourceState.Stopped => new(offset + (ulong)queued * framesPerBuffer, sample.Nanoseconds),
                _ => new(offset + unchecked((ulong)(sample.FixedPointFrames >> 32)), sample.Nanoseconds)
            };
        }
    }

    public string GetStats()
    {
        lock (streamLock)
        {
            backend.ReadGain(source);
            backend.GetSampleOffset(source);
            backend.GetProcessedCount(source);
            backend.GetQueuedCount(source);
            var state = backend.GetState(source);
            if (backend.GetError() is { } error) return $"Error getting stats: {error}";
            var status = state switch
            {
                SourceState.Initial => "Buffering",
                SourceState.Stopped => "Underrun",
                SourceState.Playing or SourceState.Paused => "Ready",
                _ => "Unknown state"
            };
            var paused = state == SourceState.Paused ? ", paused" : "";
            var ended = playing ? "" : " XX";
            return FormattableString.Invariant($"{status}{paused}, {rate}Hz{ended}");
        }
    }

    public bool Process()
    {
        lock (streamLock)
        {
            if (!playing) return false;
            var state = backend.GetState(source);
            var processed = backend.GetProcessedCount(source);
            if (backend.GetError() is not null)
            {
                playing = false;
                return false;
            }

            for (var i = 0; i < processed; i++)
            {
                var buffer = backend.Unqueue(source);
                offset += framesPerBuffer;
                if (fill(this, data)) UploadAndQueue(buffer);
            }

            var ok = backend.GetError() is null;
            if (ok && state is not (SourceState.Playing or SourceState.Paused))
            {
                var queued = backend.GetQueuedCount(source);
                ok = backend.GetError() is null && queued > 0;
                if (ok)
                {
                    backend.Play(source);
                    ok = backend.GetError() is null;
                }
            }
            playing = ok;
            return ok;
        }
    }

    private void UploadAndQueue(uint buffer)
    {
        backend.Upload(buffer, format, data, rate);
        backend.Queue(source, buffer);
    }
}
