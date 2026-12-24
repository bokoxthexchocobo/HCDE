using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;
using Point = HCDE.Client.VmOpenAlChannels1426Slice.Point;

namespace HCDE.Client;

/// <summary>OpenAL 2D and 3D sound startup from oalsound.cpp.</summary>
public sealed class VmOpenAlStart1432Slice(
    VmOpenAlStart1432Slice.Backend backend,
    VmOpenAlChannels1426Slice channels,
    VmOpenAlBuffers1427Slice buffers)
{
    [Flags]
    public enum Flags { Loop = 1, NoReverb = 2, NoPause = 4, AbsoluteTime = 8, Area = 16 }
    [Flags]
    public enum Extensions { DistanceModel = 1, SourceRadius = 2, Spatialize = 4, Uhj = 8, DirectChannelsRemix = 16 }
    public enum RolloffType { Logarithmic, Linear, Custom, Doom }
    public enum DistanceModel { Inverse, Linear }
    public enum Spatialization { Automatic, Enabled }
    public enum Vector { Position, Velocity, Direction }
    public enum Scalar
    {
        ReferenceDistance, MaxDistance, RolloffFactor, DopplerFactor, MaxGain, Gain,
        Radius, RoomRolloffFactor, Pitch, SecondsOffset
    }

    public readonly record struct Rolloff(RolloffType Type, float MinDistance, float MaxDistance, float Factor);
    public readonly record struct EnvironmentFilters(uint Slot, uint Direct, uint Send);
    public sealed record ChannelCandidate(Channel Channel, int Priority);

    public abstract class Backend
    {
        public abstract Extensions SupportedExtensions { get; }
        public abstract EnvironmentFilters Filters { get; }
        public abstract ChannelCandidate? FindLowestChannel();
        public abstract Channel GetChannel(uint source);
        public abstract float ElapsedSeconds(long startTime);
        public abstract float GetRolloff(Rolloff rolloff, float scaledDistance);
        public abstract void SetVector(uint source, Vector property, float x, float y, float z);
        public abstract void SetScalar(uint source, Scalar property, float value);
        public abstract void SetRelative(uint source, bool relative);
        public abstract void SetLooping(uint source, bool looping);
        public abstract void SetDistanceModel(uint source, DistanceModel model);
        public abstract void SetSpatialization(uint source, Spatialization value);
        public abstract void SetDirectFilter(uint source, uint filter);
        public abstract void SetAuxiliarySend(uint source, uint slot, int sendIndex, uint filter);
        public abstract void SetNormalStereo(uint source);
        public abstract void DisableDirectChannels(uint source);
        public abstract void SetSampleOffset(uint source, int offset);
        public abstract void BindBuffer(uint source, uint buffer);
        public abstract void Play(uint source);
        public abstract bool CheckSourceError();
    }

    private const float MinManualDistance = 0.0004f;
    private const float WaterPitch = 0.7937005f;

    public Channel? StartSound(uint buffer, float volume, float pitch, Flags flags, Channel? reuse, float startTime)
    {
        var source = AcquireSource();
        if (source == 0) return null;
        SetVector(source, Vector.Position, default);
        SetVector(source, Vector.Velocity, default);
        SetVector(source, Vector.Direction, default);
        backend.SetRelative(source, true);
        backend.SetLooping(source, flags.HasFlag(Flags.Loop));
        backend.SetScalar(source, Scalar.ReferenceDistance, 1);
        backend.SetScalar(source, Scalar.MaxDistance, 1000);
        backend.SetScalar(source, Scalar.DopplerFactor, 0);
        backend.SetScalar(source, Scalar.RolloffFactor, 0);
        SetGain(source, volume);
        if (Supports(Extensions.SourceRadius)) backend.SetScalar(source, Scalar.Radius, 0);
        if (Supports(Extensions.Spatialize)) backend.SetSpatialization(source, Spatialization.Automatic);
        return FinishStart(source, buffer, pitch, flags, reuse, startTime, false,
            new(RolloffType.Logarithmic, 1, 0, 0), 0, false);
    }

    public Channel? StartSound3D(uint buffer, Point listener, float volume, Rolloff rolloff, float distanceScale,
        float pitch, int priority, Point position, Point velocity, Flags flags, Channel? reuse, float startTime)
    {
        var x = position.X - listener.X;
        var y = position.Y - listener.Y;
        var z = position.Z - listener.Z;
        var squared = (float)(x * x + y * y + z * z);
        var source = AcquireSource(priority, squared);
        if (source == 0) return null;
        var manual = SetRolloff(source, rolloff, distanceScale, squared);
        var relative = squared < MinManualDistance * MinManualDistance;
        backend.SetRelative(source, relative);
        SetVector(source, Vector.Position, relative ? default : position);
        SetVector(source, Vector.Velocity, velocity);
        SetVector(source, Vector.Direction, default);
        backend.SetScalar(source, Scalar.DopplerFactor, 0);
        if (Supports(Extensions.SourceRadius))
            backend.SetScalar(source, Scalar.Radius, flags.HasFlag(Flags.Area) ? 32 : 0);
        backend.SetLooping(source, flags.HasFlag(Flags.Loop));
        SetGain(source, volume);
        if (Supports(Extensions.Spatialize)) backend.SetSpatialization(source, Spatialization.Enabled);
        return FinishStart(source, buffer, pitch, flags, reuse, startTime, true,
            rolloff, squared, manual, distanceScale);
    }

    private uint AcquireSource(int? priority = null, float squared = 0)
    {
        var free = channels.FreeSources;
        if (free.Count == 0 && backend.FindLowestChannel() is { } lowest &&
            (priority is null || lowest.Priority < priority ||
                (lowest.Priority == priority && lowest.Channel.DistanceSquared > squared)))
            channels.StopChannel(lowest.Channel);
        return free.Count == 0 ? 0 : free[^1];
    }

    private bool SetRolloff(uint source, Rolloff rolloff, float scale, float squared)
    {
        var distanceModel = Supports(Extensions.DistanceModel);
        var linear = rolloff.Type == RolloffType.Linear && distanceModel;
        if (distanceModel)
            backend.SetDistanceModel(source, linear ? DistanceModel.Linear : DistanceModel.Inverse);
        var manual = rolloff.Type != RolloffType.Logarithmic && !linear;
        var reference = rolloff.MinDistance / scale;
        if (manual)
        {
            // For inverse distance with factor 1, reference distance equals gain times distance.
            var distance = MathF.Sqrt(squared);
            reference = Math.Max(backend.GetRolloff(rolloff, distance * scale) * distance, MinManualDistance);
        }
        backend.SetScalar(source, Scalar.ReferenceDistance, reference);
        backend.SetScalar(source, Scalar.MaxDistance, linear ? rolloff.MaxDistance / scale : float.MaxValue);
        backend.SetScalar(source, Scalar.RolloffFactor, rolloff.Type == RolloffType.Logarithmic ? rolloff.Factor : 1);
        return manual;
    }

    private Channel? FinishStart(uint source, uint buffer, float pitch, Flags flags, Channel? reuse, float startTime,
        bool spatial, Rolloff rolloff, float squared, bool manual, float distanceScale = 1)
    {
        var reverb = !flags.HasFlag(Flags.NoReverb);
        var pausable = !flags.HasFlag(Flags.NoPause);
        var filters = backend.Filters;
        if (filters.Slot != 0)
        {
            backend.SetDirectFilter(source, reverb ? filters.Direct : 0);
            backend.SetAuxiliarySend(source, reverb ? filters.Slot : 0, 0, reverb ? filters.Send : 0);
            backend.SetScalar(source, Scalar.RoomRolloffFactor, 0);
        }
        backend.SetScalar(source, Scalar.Pitch, channels.WasInWater && reverb ? pitch * WaterPitch : pitch);
        if (Supports(Extensions.Uhj)) backend.SetNormalStereo(source);
        if (Supports(Extensions.DirectChannelsRemix)) backend.DisableDirectChannels(source);
        SetOffset(source, buffer, flags, reuse?.StartTime ?? 0, startTime, spatial);
        if (backend.CheckSourceError()) return null;

        backend.BindBuffer(source, buffer);
        if (!pausable || !channels.SfxPaused) backend.Play(source);
        if (backend.CheckSourceError())
        {
            backend.BindBuffer(source, 0);
            backend.CheckSourceError();
            return null;
        }

        channels.TrackSource(source, pausable, reverb);
        var channel = reuse ?? backend.GetChannel(source);
        channel.Source = source;
        channel.Rolloff = rolloff;
        channel.DistanceSquared = squared;
        channel.ManualRolloff = manual;
        channel.DistanceScale = distanceScale;
        return channel;
    }

    private void SetOffset(uint source, uint buffer, Flags flags, long previousStart, float startTime, bool spatial)
    {
        if (previousStart == 0)
        {
            var length = buffers.GetMilliseconds(buffer) / 1000f;
            // The native 3D path guards zero-length loops. The 2D path submits the resulting NaN.
            var offset = flags.HasFlag(Flags.Loop)
                ? (spatial && length == 0 ? 0 : startTime % length)
                : Math.Clamp(startTime, 0, length);
            backend.SetScalar(source, Scalar.SecondsOffset, offset);
        }
        else if (flags.HasFlag(Flags.AbsoluteTime))
            backend.SetSampleOffset(source, unchecked((int)previousStart));
        else
        {
            var elapsed = backend.ElapsedSeconds(previousStart);
            if (elapsed > 0) backend.SetScalar(source, Scalar.SecondsOffset, elapsed);
        }
    }

    private void SetGain(uint source, float volume)
    {
        backend.SetScalar(source, Scalar.MaxGain, channels.SfxVolume);
        backend.SetScalar(source, Scalar.Gain, channels.SfxVolume * volume);
    }

    private bool Supports(Extensions extension) => backend.SupportedExtensions.HasFlag(extension);

    private void SetVector(uint source, Vector property, Point value) =>
        backend.SetVector(source, property, (float)value.X, (float)value.Y, value.Z == 0 ? 0 : -(float)value.Z);
}
