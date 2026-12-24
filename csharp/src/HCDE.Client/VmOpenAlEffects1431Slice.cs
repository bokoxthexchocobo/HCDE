using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;
using Environment = HCDE.Client.VmReverb1423Slice.Environment;

namespace HCDE.Client;

/// <summary>OpenAL effect configuration, error reporting and source cleanup from oalsound.cpp.</summary>
public sealed class VmOpenAlEffects1431Slice(
    VmOpenAlEffects1431Slice.Backend backend,
    VmOpenAlChannels1426Slice channels) : IDisposable
{
    public enum EffectType { Null, EaxReverb, Reverb }
    public enum SourceState { Initial, Playing, Paused, Stopped }
    public enum Parameter
    {
        Diffusion, Density, Gain, GainHf, GainLf, DecayTime, DecayHfRatio, DecayLfRatio,
        ReflectionsGain, ReflectionsDelay, ReflectionsPan, LateGain, LateDelay, LatePan,
        EchoTime, EchoDepth, ModulationTime, ModulationDepth, AirAbsorption, HfReference, LfReference, RoomRolloff
    }

    public abstract class Backend
    {
        public abstract uint AlError();
        public abstract uint AlcError(nint device);
        public abstract string AlErrorText(uint error);
        public abstract string AlcErrorText(nint device, uint error);
        public abstract void Print(string message);
        public abstract uint GenerateEffect();
        public abstract void DeleteEffect(uint effect);
        public abstract void SetEffectType(uint effect, EffectType type);
        public abstract EffectType GetEffectType(uint effect);
        public abstract void SetParameter(uint effect, EffectType type, Parameter parameter, float value);
        public abstract void SetPan(uint effect, Parameter parameter, float x, float y, float z);
        public abstract void SetDecayHfLimit(uint effect, EffectType type, bool limit);
        public abstract void AttachEffect(uint slot, uint effect);
        public abstract SourceState GetSourceState(uint source);
        public abstract IEnumerable<Channel> ActiveChannels();
    }

    private readonly Dictionary<int, uint> effects = [];
    private bool disposed;

    public uint CheckAlError(string file, uint line)
    {
        var error = backend.AlError();
        if (error != 0) ReportError("AL", backend.AlErrorText(error), error, file, line);
        return error;
    }

    public uint CheckAlcError(nint device, string file, uint line)
    {
        var error = backend.AlcError(device);
        if (error != 0) ReportError("ALC", backend.AlcErrorText(device, error), error, file, line);
        return error;
    }

    private void ReportError(string domain, string message, uint code, string file, uint line)
    {
        // The native diagnostic tries forward slashes before backslashes.
        var separator = file.LastIndexOf('/');
        if (separator < 0) separator = file.LastIndexOf('\\');
        backend.Print(FormattableString.Invariant($">>>>>>>>>>>> Received {domain} error {message} (0x{code:x}), {file[(separator + 1)..]}:{line}\n"));
    }

    public void PurgeStoppedSources()
    {
        // StopChannel mutates the active group. A snapshot keeps adjacent stops visible.
        foreach (var source in channels.ActiveSources.ToArray())
        {
            var state = backend.GetSourceState(source);
            if (state is SourceState.Initial or SourceState.Playing or SourceState.Paused) continue;
            var channel = backend.ActiveChannels().FirstOrDefault(item => item.Source == source);
            if (channel is not null) channels.StopChannel(channel);
        }
        CheckAlError("oalsound.cpp", 2095);
    }

    public void LoadReverb(Environment environment, bool modified, uint slot)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var found = effects.TryGetValue(environment.Id, out var effect);
        if (!found)
        {
            effect = CreateEffect();
            effects.Add(environment.Id, effect);
        }
        if (effect != 0 && (modified || !found))
            ApplyProperties(effect, backend.GetEffectType(effect), environment.Values);
        backend.AttachEffect(slot, effect);
        CheckAlError("oalsound.cpp", 2201);
    }

    private uint CreateEffect()
    {
        var effect = backend.GenerateEffect();
        var accepted = false;
        try
        {
            if (CheckAlError("oalsound.cpp", 2109) != 0 || effect == 0) return 0;
            foreach (var type in new[] { EffectType.EaxReverb, EffectType.Reverb, EffectType.Null })
            {
                backend.SetEffectType(effect, type);
                if (backend.AlError() != 0) continue;
                accepted = true;
                return effect;
            }
            return 0;
        }
        finally
        {
            if (!accepted && effect != 0)
            {
                backend.DeleteEffect(effect);
                CheckAlError("oalsound.cpp", 2126);
            }
        }
    }

    private void ApplyProperties(uint effect, EffectType type, VmReverb1423Slice.Properties props)
    {
        if (type is not (EffectType.EaxReverb or EffectType.Reverb)) return;
        var eax = type == EffectType.EaxReverb;
        void Set(Parameter parameter, float value, float min = 0, float max = 1) =>
            backend.SetParameter(effect, type, parameter, Math.Clamp(value, min, max));
        static float Gain(float millibels) => (float)Math.Pow(10, millibels / 2000.0);

        Set(Parameter.Diffusion, props.GetFloat(2));
        Set(Parameter.Density, MathF.Pow(props.GetFloat(1), 3) * 0.0625f);
        Set(Parameter.Gain, Gain(props.GetInteger(3)));
        Set(Parameter.GainHf, Gain(props.GetInteger(4)));
        if (eax) Set(Parameter.GainLf, Gain(props.GetInteger(5)));
        Set(Parameter.DecayTime, props.GetFloat(6), 0.1f, 20);
        Set(Parameter.DecayHfRatio, props.GetFloat(7), 0.1f, 2);
        if (eax) Set(Parameter.DecayLfRatio, props.GetFloat(8), 0.1f, 2);
        Set(Parameter.ReflectionsGain, Gain(props.GetInteger(9)), max: 3.16f);
        Set(Parameter.ReflectionsDelay, props.GetFloat(10), max: 0.3f);
        if (eax) backend.SetPan(effect, Parameter.ReflectionsPan, props.GetFloat(11), props.GetFloat(12), props.GetFloat(13));
        Set(Parameter.LateGain, Gain(props.GetInteger(14)), max: 10);
        Set(Parameter.LateDelay, props.GetFloat(15), max: 0.1f);
        if (eax)
        {
            backend.SetPan(effect, Parameter.LatePan, props.GetFloat(16), props.GetFloat(17), props.GetFloat(18));
            Set(Parameter.EchoTime, props.GetFloat(19), 0.075f, 0.25f);
            Set(Parameter.EchoDepth, props.GetFloat(20));
            Set(Parameter.ModulationTime, props.GetFloat(21), 0.04f, 4);
            Set(Parameter.ModulationDepth, props.GetFloat(22));
        }
        Set(Parameter.AirAbsorption, Gain(props.GetFloat(23)), 0.892f);
        if (eax)
        {
            Set(Parameter.HfReference, props.GetFloat(24), 1000, 20000);
            Set(Parameter.LfReference, props.GetFloat(25), 20, 1000);
        }
        Set(Parameter.RoomRolloff, props.GetFloat(26), max: 10);
        backend.SetDecayHfLimit(effect, type, (props.Flags & 0x20) != 0);
    }

    public void Dispose()
    {
        if (disposed) return;
        foreach (var effect in effects.Values)
            if (effect != 0) backend.DeleteEffect(effect);
        effects.Clear();
        disposed = true;
    }
}
