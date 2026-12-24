using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;
using Point = HCDE.Client.VmOpenAlChannels1426Slice.Point;
using Environment = HCDE.Client.VmReverb1423Slice.Environment;

namespace HCDE.Client;

/// <summary>Listener orientation and environmental transitions from oalsound.cpp.</summary>
public sealed class VmOpenAlListener1430Slice(
    VmReverb1423Slice catalog,
    VmOpenAlChannels1426Slice channels,
    VmOpenAlListener1430Slice.Backend backend)
{
    public sealed record Listener(bool Valid, float Angle, Point Position, Point Velocity, bool Underwater, Environment? Environment);
    public sealed record Settings(bool EnvironmentReverb, int Profile, bool WaterReverb, uint Slot, uint DirectFilter, uint SendFilter);
    public sealed record ActiveChannel(Channel Channel, float Pitch);
    public abstract class Backend
    {
        public abstract void DeferUpdates();
        public abstract void Orientation(float forwardX, float forwardY, float forwardZ, float upX, float upY, float upZ);
        public abstract void Position(float x, float y, float z);
        public abstract void Velocity(float x, float y, float z);
        public abstract void CheckError();
        public abstract bool IsModified(Environment environment);
        public abstract void ClearModified(Environment environment);
        public abstract void Notify(string message);
        public abstract void LoadReverb(Environment environment);
        public abstract void SetLowPassGain(uint filter, float gain);
        public abstract void SetLowPassHighFrequencyGain(uint filter, float gain);
        public abstract IEnumerable<ActiveChannel> ActiveChannels();
        public abstract void SetDirectFilter(uint source, uint filter);
        public abstract void SetAuxiliarySend(uint source, uint slot, int send, uint filter);
        public abstract void SetPitch(uint source, float pitch);
    }

    private Environment? previous;

    public Environment? SelectEnvironmentProfile(Environment? environment, int profile)
    {
        if (environment is null) return null;
        var id = profile switch
        {
            1 => 0x1a00,
            2 => 0x1a01,
            3 => 0x1a02,
            _ => 0
        };
        return id == 0 ? environment : catalog.Find(id) ?? environment;
    }

    public void UpdateListener(Listener listener, Settings settings, Environment? forcedEnvironment = null)
    {
        if (!listener.Valid) return;
        backend.DeferUpdates();
        backend.Orientation(MathF.Cos(listener.Angle), 0, -MathF.Sin(listener.Angle), 0, 1, 0);
        backend.Position((float)listener.Position.X, (float)listener.Position.Y, -(float)listener.Position.Z);
        backend.Velocity((float)listener.Velocity.X, (float)listener.Velocity.Y, -(float)listener.Velocity.Z);
        backend.CheckError();

        var dry = catalog.Defaults[0];
        var environment = forcedEnvironment;
        if (environment is null)
        {
            environment = listener.Environment ?? dry;
            if (!settings.EnvironmentReverb && !listener.Underwater)
                environment = dry;
            else if (!listener.Underwater && !environment.SoftwareWater)
                environment = SelectEnvironmentProfile(environment, settings.Profile)!;
        }
        if (!ReferenceEquals(environment, previous) || backend.IsModified(environment))
        {
            previous = environment;
            backend.Notify($"Reverb Environment {environment.Name} (snd_env_reverb={(settings.EnvironmentReverb ? "on" : "off")})\n");
            if (settings.Slot != 0) backend.LoadReverb(environment);
            backend.ClearModified(environment);
        }

        var inWater = listener.Underwater || environment.SoftwareWater;
        if (channels.WasInWater == inWater) return;
        channels.WasInWater = inWater;
        if (inWater)
        {
            if (settings.Slot != 0 && settings.WaterReverb)
            {
                backend.LoadReverb(catalog.Find(0x1600) ?? dry);
                ApplyWaterFilters(settings, 0.125f);
            }
            ApplyPitch(0.7937005f);
        }
        else
        {
            if (settings.Slot != 0)
            {
                backend.LoadReverb(environment);
                ApplyWaterFilters(settings, 1);
            }
            ApplyPitch(1);
        }
        backend.CheckError();
    }

    private void ApplyWaterFilters(Settings settings, float highFrequencyGain)
    {
        backend.SetLowPassGain(settings.DirectFilter, 1);
        backend.SetLowPassHighFrequencyGain(settings.DirectFilter, highFrequencyGain);
        backend.SetLowPassGain(settings.SendFilter, 1);
        backend.SetLowPassHighFrequencyGain(settings.SendFilter, 1);
        foreach (var item in backend.ActiveChannels())
        {
            if (item.Channel.Ui || item.Channel.Source is not uint source || source == 0) continue;
            backend.SetDirectFilter(source, settings.DirectFilter);
            backend.SetAuxiliarySend(source, settings.Slot, 0, settings.SendFilter);
        }
    }

    private void ApplyPitch(float multiplier)
    {
        foreach (var item in backend.ActiveChannels())
        {
            if (!item.Channel.Ui && item.Channel.Source is uint source && source != 0)
                backend.SetPitch(source, item.Pitch * multiplier);
        }
    }
}
