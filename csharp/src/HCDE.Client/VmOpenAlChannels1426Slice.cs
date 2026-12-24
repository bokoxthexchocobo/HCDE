namespace HCDE.Client;

/// <summary>OpenAL source control and spatial updates from oalsound.cpp.</summary>
public sealed class VmOpenAlChannels1426Slice(VmOpenAlChannels1426Slice.Backend backend)
{
    public enum InactiveState { Active, Complete, Mute }
    public enum Scalar { Gain, Pitch, ReferenceDistance }
    public enum Vector { Position, Velocity }
    public readonly record struct Point(double X, double Y, double Z);

    public sealed class Channel
    {
        public uint? Source { get; set; }
        public bool Ui { get; set; }
        public bool Evicted { get; set; }
        public bool ManualRolloff { get; set; }
        public float DistanceScale { get; set; } = 1;
        public float DistanceSquared { get; internal set; }
        public VmOpenAlStart1432Slice.Rolloff Rolloff { get; internal set; }
        public long StartTime { get; set; }
    }

    public abstract class Backend
    {
        public abstract void DeferUpdates();
        public abstract void SetScalar(uint source, Scalar property, float value);
        public abstract void SetVector(uint source, Vector property, float x, float y, float z);
        public abstract void SetRelative(uint source, bool relative);
        public abstract void ChannelEnded(Channel channel);
        public abstract void Rewind(uint source);
        public abstract void ClearBuffer(uint source);
        public abstract bool CheckSourceError();
        public abstract void SoundDone(Channel channel);
        public abstract int SampleOffset(uint source);
        public abstract void PauseSources(IReadOnlyList<uint> sources);
        public abstract void PlaySources(IReadOnlyList<uint> sources);
        public abstract void PurgeStoppedSources();
        public abstract void ListenerGain(float gain);
        public abstract bool CanPauseDevice { get; }
        public abstract void PauseDevice();
        public abstract void ResumeDevice();
        public abstract void CheckDeviceError();
        public abstract float RolloffGain(Channel channel, float scaledDistance);
    }

    private readonly List<uint> pausable = [];
    private readonly List<uint> reverb = [];
    private readonly List<uint> group = [];
    private readonly List<uint> free = [];
    private uint pausedSlots;
    public float SfxVolume { get; set; } = 1;
    public bool WasInWater { get; set; }
    internal bool SfxPaused => pausedSlots != 0;
    public void RegisterFreeSource(uint source)
    {
        if (source == 0 || group.Contains(source) || free.Contains(source))
            throw new ArgumentException("Expected a new OpenAL source.", nameof(source));
        free.Add(source);
    }
    internal uint TakeFreeSource()
    {
        if (free.Count == 0) return 0;
        var source = free[^1];
        free.RemoveAt(free.Count - 1);
        return source;
    }
    internal void ForgetSources(IReadOnlySet<uint> sources)
    {
        free.RemoveAll(sources.Contains);
        group.RemoveAll(sources.Contains);
        pausable.RemoveAll(sources.Contains);
        reverb.RemoveAll(sources.Contains);
    }
    public IReadOnlyList<uint> FreeSources => free.AsReadOnly();
    public IReadOnlyList<uint> ActiveSources => group.AsReadOnly();
    public IReadOnlyList<uint> ReverbSources => reverb.AsReadOnly();

    public void TrackSource(uint source, bool canPause, bool usesReverb)
    {
        free.Remove(source);
        group.Add(source);
        if (canPause) pausable.Add(source);
        if (usesReverb) reverb.Add(source);
    }

    public void ChannelVolume(Channel? channel, float volume)
    {
        if (channel?.Source is not uint source) return;
        backend.DeferUpdates();
        backend.SetScalar(source, Scalar.Gain, SfxVolume * volume);
    }

    public void ChannelPitch(Channel? channel, float pitch)
    {
        if (channel?.Source is not uint source) return;
        backend.DeferUpdates();
        var clamped = Math.Max(pitch, 0.0001f);
        backend.SetScalar(source, Scalar.Pitch, WasInWater && !channel.Ui ? clamped * 0.7937005f : clamped);
    }

    public void StopChannel(Channel? channel)
    {
        if (channel?.Source is not uint source) return;
        backend.ChannelEnded(channel);
        backend.Rewind(source);
        backend.ClearBuffer(source);
        backend.CheckSourceError();
        pausable.Remove(source);
        reverb.Remove(source);
        group.Remove(source);
        if (!channel.Evicted) backend.SoundDone(channel);
        free.Add(source);
    }

    public uint GetPosition(Channel? channel)
    {
        if (channel?.Source is not uint source) return 0;
        var position = backend.SampleOffset(source);
        return backend.CheckSourceError() ? 0 : unchecked((uint)position);
    }

    public void SetSfxPaused(bool paused, int slot)
    {
        if ((uint)slot >= 32) throw new ArgumentOutOfRangeException(nameof(slot));
        var oldSlots = pausedSlots;
        var mask = 1u << slot;
        pausedSlots = paused ? oldSlots | mask : oldSlots & ~mask;
        if (pausable.Count == 0) return;
        if (paused && oldSlots == 0)
        {
            backend.PauseSources(pausable.ToArray());
            backend.CheckSourceError();
            backend.PurgeStoppedSources();
        }
        else if (!paused && pausedSlots == 0 && oldSlots != 0)
        {
            backend.PlaySources(pausable.ToArray());
            backend.CheckSourceError();
        }
    }

    public void SetInactive(InactiveState state)
    {
        switch (state)
        {
            case InactiveState.Active:
                backend.ListenerGain(1);
                if (backend.CanPauseDevice)
                {
                    backend.ResumeDevice();
                    backend.CheckDeviceError();
                }
                break;
            case InactiveState.Complete:
                if (backend.CanPauseDevice)
                {
                    backend.PauseDevice();
                    backend.CheckDeviceError();
                }
                goto case InactiveState.Mute;
            case InactiveState.Mute:
                backend.ListenerGain(0);
                break;
        }
    }

    public void Sync(bool sync)
    {
        if (group.Count == 0) return;
        if (sync)
        {
            backend.PauseSources(group.ToArray());
            backend.CheckSourceError();
            backend.PurgeStoppedSources();
            return;
        }
        var toPlay = pausedSlots == 0 ? group.ToArray() : group.Where(source => !pausable.Contains(source)).ToArray();
        if (toPlay.Length == 0) return;
        backend.PlaySources(toPlay);
        backend.CheckSourceError();
    }

    public void UpdateSoundParams3D(Point listener, Channel? channel, bool areaSound, Point position, Point velocity)
    {
        if (channel?.Source is not uint source) return;
        var x = position.X - listener.X;
        var y = position.Y - listener.Y;
        var z = position.Z - listener.Z;
        var squared = (float)(x * x + y * y + z * z);
        channel.DistanceSquared = squared;
        backend.DeferUpdates();
        if (squared < 0.0004f * 0.0004f)
        {
            backend.SetRelative(source, true);
            backend.SetVector(source, Vector.Position, 0, 0, 0);
        }
        else
        {
            if (channel.ManualRolloff)
            {
                var distance = MathF.Sqrt(squared);
                var gain = backend.RolloffGain(channel, distance * channel.DistanceScale);
                backend.SetScalar(source, Scalar.ReferenceDistance, Math.Max(gain * distance, 0.0004f));
            }
            backend.SetRelative(source, false);
            backend.SetVector(source, Vector.Position, (float)position.X, (float)position.Y, -(float)position.Z);
        }
        backend.SetVector(source, Vector.Velocity, (float)velocity.X, (float)velocity.Y, -(float)velocity.Z);
        backend.CheckSourceError();
    }
}
