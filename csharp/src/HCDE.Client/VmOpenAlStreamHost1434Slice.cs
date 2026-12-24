using AudioStream = HCDE.Client.VmMusicStreams1418Slice.AudioStream;
using Request = HCDE.Client.VmMusicStreams1418Slice.Request;
using Scalar = HCDE.Client.VmOpenAlStart1432Slice.Scalar;
using Vector = HCDE.Client.VmOpenAlStart1432Slice.Vector;
using Format = HCDE.Client.VmOpenAlDecoded1429Slice.Format;
using Position = HCDE.Client.VmOpenAlStream1433Slice.Position;

namespace HCDE.Client;

/// <summary>Owns OpenAL callback sources, buffers, and the renderer refill worker.</summary>
public sealed class VmOpenAlStreamHost1434Slice : IDisposable
{
    public enum MusicMode { Normal, SuperStereo, DirectMix }

    public abstract class Backend : VmOpenAlStream1433Slice.Backend
    {
        public abstract VmOpenAlChannels1426Slice.Channel? FindLowestChannel();
        public abstract bool HasEnvironmentSlot { get; }
        public abstract bool SupportsSourceRadius { get; }
        public abstract bool SupportsSpatialize { get; }
        public abstract bool SupportsDirectChannelsRemix { get; }
        public abstract MusicMode Mode { get; }
        public abstract void ZeroVector(uint source, Vector vector);
        public abstract void SetScalar(uint source, Scalar scalar, float value);
        public abstract void SetRelative(uint source, bool relative);
        public abstract void SetLooping(uint source, bool looping);
        public abstract void ClearAirAbsorption(uint source);
        public abstract void ClearDirectFilter(uint source);
        public abstract void ClearAuxiliarySend(uint source);
        public abstract void SetAutomaticSpatialization(uint source);
        public abstract void SetSuperStereo(uint source, bool enabled);
        public abstract void SetDirectChannelsRemix(uint source, bool enabled);
        public abstract void GenerateBuffers(Span<uint> buffers);
        public abstract void DeleteBuffers(ReadOnlySpan<uint> buffers);
        public abstract void Rewind(uint source);
        public abstract void Report(string message);
    }

    public sealed class Stream : AudioStream
    {
        private readonly VmOpenAlStreamHost1434Slice owner;
        private readonly VmOpenAlStream1433Slice playback;
        private readonly uint source;
        private readonly uint[] buffers;
        private bool filling;
        private bool disposed;

        internal Stream(VmOpenAlStreamHost1434Slice owner, uint source, uint[] buffers,
            Format format, int bufferBytes, int frameSize, Request request)
        {
            this.owner = owner;
            this.source = source;
            this.buffers = buffers;
            playback = new(owner.backend, owner.streamLock, source, buffers, format, request.SampleRate,
                bufferBytes, frameSize, (_, data) =>
                {
                    filling = true;
                    try { return request.Callback(this, data, request.UserData); }
                    finally { filling = false; }
                });
        }

        private void CheckPlaybackMutation()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (filling) throw new InvalidOperationException("Cannot change stream playback from its fill callback.");
        }

        public override void Play(bool looping, float volume)
        {
            lock (owner.streamLock)
            {
                CheckPlaybackMutation();
                playback.Play(looping, volume);
            }
        }

        public override void Stop()
        {
            lock (owner.streamLock)
            {
                CheckPlaybackMutation();
                playback.Stop();
            }
        }

        public override void SetPaused(bool paused)
        {
            lock (owner.streamLock)
            {
                CheckPlaybackMutation();
                playback.SetPaused(paused);
            }
        }

        public Position GetPlayPosition()
        {
            lock (owner.streamLock)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                return playback.GetPlayPosition();
            }
        }

        internal void Process()
        {
            if (!disposed) playback.Process();
        }

        public override void Dispose()
        {
            lock (owner.streamLock)
            {
                if (disposed) return;
                CheckPlaybackMutation();
                disposed = true;
                owner.RemoveStream(this);
                owner.Release(source, buffers);
            }
        }
    }

    private readonly object streamLock = new();
    private readonly List<Stream> streams = [];
    private readonly Backend backend;
    private readonly VmOpenAlChannels1426Slice channels;
    private Task? worker;
    private bool disposed;

    public VmOpenAlStreamHost1434Slice(Backend backend, VmOpenAlChannels1426Slice channels)
    {
        this.backend = backend;
        this.channels = channels;
    }

    public Stream? CreateStream(Request request)
    {
        lock (streamLock)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (worker is { IsFaulted: true }) worker.GetAwaiter().GetResult();
            ArgumentNullException.ThrowIfNull(request.Callback);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.SampleRate);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.BufferSize);
            var source = channels.TakeFreeSource();
            if (source == 0 && backend.FindLowestChannel() is { } lowest)
            {
                channels.StopChannel(lowest);
                source = channels.TakeFreeSource();
            }
            if (source == 0) return null;

            var buffers = new uint[4];
            var transferred = false;
            try
            {
                if (!SetupSource(source, buffers)) return null;
                var format = VmOpenAlDecoded1429Slice.GetFormat(request.SampleType, request.Channels);
                if (format is null)
                {
                    backend.Report($"Unhandled audio format: {request.Channels}, {request.SampleType}");
                    return null;
                }

                var frameSize = VmOpenAlDecoded1429Slice.SampleTypeSize(request.SampleType)
                    * VmOpenAlDecoded1429Slice.ChannelCount(request.Channels);
                var length = checked((int)(((long)request.BufferSize + frameSize - 1) / frameSize * frameSize));
                var stream = new Stream(this, source, buffers, format.Value, length, frameSize, request);
                worker ??= Task.Factory.StartNew(BackgroundProc, CancellationToken.None,
                    TaskCreationOptions.LongRunning, TaskScheduler.Default);
                AddStream(stream);
                transferred = true;
                return stream;
            }
            finally
            {
                if (!transferred) Release(source, buffers);
            }
        }
    }

    private bool SetupSource(uint source, Span<uint> buffers)
    {
        backend.ZeroVector(source, Vector.Direction);
        backend.ZeroVector(source, Vector.Velocity);
        backend.ZeroVector(source, Vector.Position);
        backend.SetScalar(source, Scalar.MaxGain, 1);
        backend.SetGain(source, 1);
        backend.SetScalar(source, Scalar.Pitch, 1);
        backend.SetScalar(source, Scalar.DopplerFactor, 0);
        backend.SetScalar(source, Scalar.RolloffFactor, 0);
        backend.SetScalar(source, Scalar.SecondsOffset, 0);
        backend.SetRelative(source, true);
        backend.SetLooping(source, false);
        if (backend.HasEnvironmentSlot)
        {
            backend.SetScalar(source, Scalar.RoomRolloffFactor, 0);
            backend.ClearAirAbsorption(source);
            backend.ClearDirectFilter(source);
            backend.ClearAuxiliarySend(source);
        }
        if (backend.SupportsSourceRadius) backend.SetScalar(source, Scalar.Radius, 0);
        if (backend.SupportsSpatialize) backend.SetAutomaticSpatialization(source);
        if (backend.SupportsUhj)
        {
            backend.SetSuperStereo(source, backend.Mode == MusicMode.SuperStereo);
            backend.SetStereoWidth(source, backend.StereoWidth);
        }
        if (backend.SupportsDirectChannelsRemix)
            backend.SetDirectChannelsRemix(source, backend.Mode == MusicMode.DirectMix);
        backend.GenerateBuffers(buffers);
        if (backend.GetError() is not null) return false;
        if (!buffers.Contains(0u)) return true;
        backend.Report("OpenAL did not allocate all stream buffers.");
        return false;
    }

    private void BackgroundProc()
    {
        lock (streamLock)
        {
            while (!disposed)
            {
                if (streams.Count == 0)
                {
                    Monitor.Wait(streamLock);
                    continue;
                }
                foreach (var stream in streams.ToArray()) stream.Process();
                Monitor.Wait(streamLock, 100);
            }
        }
    }

    private void AddStream(Stream stream)
    {
        streams.Add(stream);
        Monitor.PulseAll(streamLock);
    }

    private void RemoveStream(Stream stream) => streams.Remove(stream);

    private void Release(uint source, uint[] buffers)
    {
        try
        {
            backend.Rewind(source);
            backend.ClearQueue(source);
            if (backend.GetError() is { } error) backend.Report($"Could not reset stream source {source}: {error}");
            else channels.RegisterFreeSource(source);
        }
        finally
        {
            var allocated = buffers.Where(id => id != 0).Distinct().ToArray();
            if (allocated.Length != 0) backend.DeleteBuffers(allocated);
            if (backend.GetError() is { } error) backend.Report($"Could not release stream buffers: {error}");
        }
    }

    public void Dispose()
    {
        if (Monitor.IsEntered(streamLock))
            throw new InvalidOperationException("Cannot dispose the stream host from a stream callback.");
        lock (streamLock)
        {
            if (disposed) return;
            disposed = true;
            Monitor.PulseAll(streamLock);
        }
        try { worker?.GetAwaiter().GetResult(); }
        finally
        {
            lock (streamLock)
            {
                foreach (var stream in streams.ToArray()) stream.Dispose();
            }
        }
    }
}
