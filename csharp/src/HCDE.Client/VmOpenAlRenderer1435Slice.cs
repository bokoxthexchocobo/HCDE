using EffectType = HCDE.Client.VmOpenAlEffects1431Slice.EffectType;
using EnvironmentFilters = HCDE.Client.VmOpenAlStart1432Slice.EnvironmentFilters;

namespace HCDE.Client;

/// <summary>OpenAL device, context, source pool and EFX lifetime from oalsound.cpp.</summary>
public sealed class VmOpenAlRenderer1435Slice : IDisposable
{
    public enum DeviceField { MajorVersion, MinorVersion, MonoSources, StereoSources }
    public enum ContextField { End, Frequency, MonoSources, StereoSources, Hrtf, OutputLimiter }
    public enum RenderText { Version, Vendor, Renderer, Extensions }
    public readonly record struct Attribute(ContextField Field, int Value);
    public sealed record Options(string Driver, string Device, int SampleRate, int Channels, int Hrtf,
        bool Efx, string Resampler);

    public abstract class Backend
    {
        public abstract void SetDriverOverride(string driver);
        public abstract bool IsPresent { get; }
        public abstract nint OpenDevice(string? name);
        public abstract void CloseDevice(nint device);
        public abstract bool DeviceSupports(nint device, string extension);
        public abstract string? DeviceName(nint device, bool allDevices);
        public abstract string DeviceExtensions(nint device);
        public abstract string? DeviceError(nint device);
        public abstract int DeviceInteger(nint device, DeviceField field);
        public abstract nint CreateContext(nint device, IReadOnlyList<Attribute> attributes);
        public abstract bool MakeContextCurrent(nint context);
        public abstract nint GetCurrentContext();
        public abstract void DestroyContext(nint context);
        public abstract void SuspendContext(nint context);
        public abstract void ProcessContext(nint context);
        public abstract void InvokeUpdate(nint procedure);
        public abstract string? GetText(RenderText field);
        public abstract bool Supports(string extension);
        public abstract nint Resolve(string procedure);
        public abstract nint ResolveDevice(nint device, string procedure);
        public abstract void Report(string message, bool diagnostic = false);
        public abstract void SpeedOfSound(float speed);
        public abstract void ListenerMetersPerUnit(float scale);
        public abstract void SetInverseDistanceModel();
        public abstract void EnableSourceDistanceModels();
        public abstract string? GetError();
        public abstract uint GenerateSource();
        public abstract void DeleteSources(IReadOnlyList<uint> sources);
        public abstract uint GenerateProbeEffect();
        public abstract void SetEffectType(uint effect, EffectType type);
        public abstract void DeleteEffect(uint effect);
        public abstract uint GenerateSlot();
        public abstract void DeleteSlot(uint slot);
        public abstract void GenerateFilters(Span<uint> filters);
        public abstract void DeleteFilters(ReadOnlySpan<uint> filters);
        public abstract void SetLowPass(uint filter);
        public abstract int ResamplerCount();
        public abstract string? ResamplerName(int index);
        public abstract void SetResampler(uint source, int index);
    }

    private static readonly string[] DeviceExtensions =
        ["ALC_EXT_EFX", "ALC_EXT_disconnect", "ALC_SOFT_HRTF", "ALC_SOFT_pause_device", "ALC_SOFT_output_limiter"];
    private static readonly string[] SourceExtensions =
    [
        "AL_EXT_source_distance_model", "AL_EXT_SOURCE_RADIUS", "AL_SOFT_deferred_updates",
        "AL_SOFT_direct_channels_remix", "AL_SOFT_loop_points", "AL_SOFT_source_latency",
        "AL_SOFT_source_resampler", "AL_SOFT_source_spatialize", "AL_SOFT_UHJ"
    ];
    private static readonly string[] EfxProcedures =
    [
        "alGenEffects", "alDeleteEffects", "alIsEffect", "alEffecti", "alEffectiv", "alEffectf", "alEffectfv",
        "alGetEffecti", "alGetEffectiv", "alGetEffectf", "alGetEffectfv",
        "alGenFilters", "alDeleteFilters", "alIsFilter", "alFilteri", "alFilteriv", "alFilterf", "alFilterfv",
        "alGetFilteri", "alGetFilteriv", "alGetFilterf", "alGetFilterfv",
        "alGenAuxiliaryEffectSlots", "alDeleteAuxiliaryEffectSlots", "alIsAuxiliaryEffectSlot",
        "alAuxiliaryEffectSloti", "alAuxiliaryEffectSlotiv", "alAuxiliaryEffectSlotf", "alAuxiliaryEffectSlotfv",
        "alGetAuxiliaryEffectSloti", "alGetAuxiliaryEffectSlotiv", "alGetAuxiliaryEffectSlotf", "alGetAuxiliaryEffectSlotfv"
    ];

    private readonly Backend backend;
    private readonly VmOpenAlChannels1426Slice channels;
    private readonly IDisposable? streams;
    private readonly IDisposable? cachedEffects;
    private readonly List<uint> sources = [];
    private readonly HashSet<string> extensions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, nint> procedures = new(StringComparer.Ordinal);
    private readonly uint[] filters = new uint[2];
    private uint slot;
    private bool contextCurrent;

    private VmOpenAlRenderer1435Slice(Backend backend, VmOpenAlChannels1426Slice channels,
        IDisposable? streams, IDisposable? cachedEffects)
    {
        this.backend = backend;
        this.channels = channels;
        this.streams = streams;
        this.cachedEffects = cachedEffects;
    }

    public nint Device { get; private set; }
    public nint Context { get; private set; }
    public bool IsValid => Device != 0;
    public EnvironmentFilters Filters => new(slot, filters[0], filters[1]);
    public bool HasExtension(string extension) => extensions.Contains(extension);
    public nint Procedure(string name) => procedures.GetValueOrDefault(name);

    public static VmOpenAlRenderer1435Slice Open(Backend backend, VmOpenAlChannels1426Slice channels,
        Options options, IDisposable? streams = null, IDisposable? cachedEffects = null)
    {
        var renderer = new VmOpenAlRenderer1435Slice(backend, channels, streams, cachedEffects);
        var initialized = false;
        try
        {
            initialized = renderer.Initialize(options);
            return renderer;
        }
        finally
        {
            if (!initialized) renderer.Dispose();
        }
    }

    private nint InitDevice(Options options)
    {
        backend.SetDriverOverride(options.Driver);
        if (!backend.IsPresent)
        {
            backend.Report("Failed to load OpenAL runtime");
            return 0;
        }
        if (options.Device != "Default")
        {
            var selected = backend.OpenDevice(options.Device);
            if (selected != 0) return selected;
            backend.Report($"Failed to open device {options.Device}. Trying default.");
        }
        var fallback = backend.OpenDevice(null);
        if (fallback == 0) backend.Report("Could not open audio device");
        return fallback;
    }

    private bool Initialize(Options options)
    {
        backend.Report("OpenALSoundRenderer constructor called", true);
        backend.Report("I_InitSound: Initializing OpenAL");
        Device = InitDevice(options);
        if (Device == 0) return false;
        foreach (var extension in DeviceExtensions)
            if (backend.DeviceSupports(Device, extension)) extensions.Add(extension);
        var name = backend.DeviceSupports(Device, "ALC_ENUMERATE_ALL_EXT") ? backend.DeviceName(Device, true) : null;
        if (backend.DeviceError(Device) is not null || name is null) name = backend.DeviceName(Device, false);
        backend.Report($"Opened device {name}");
        var major = backend.DeviceInteger(Device, DeviceField.MajorVersion);
        var minor = backend.DeviceInteger(Device, DeviceField.MinorVersion);
        backend.Report(FormattableString.Invariant($"ALC Version: {major}.{minor}"), true);
        backend.Report($"ALC Extensions: {backend.DeviceExtensions(Device)}", true);

        var requested = Math.Max(options.Channels, 2);
        var attributes = new List<Attribute>();
        if (options.SampleRate > 0) attributes.Add(new(ContextField.Frequency, options.SampleRate));
        attributes.Add(new(ContextField.MonoSources, requested - 1));
        attributes.Add(new(ContextField.StereoSources, 1));
        if (HasExtension("ALC_SOFT_HRTF"))
            attributes.Add(new(ContextField.Hrtf, options.Hrtf < 0 ? 2 : Math.Sign(options.Hrtf)));
        if (HasExtension("ALC_SOFT_output_limiter")) attributes.Add(new(ContextField.OutputLimiter, 1));
        attributes.Add(new(ContextField.End, 0));
        Context = backend.CreateContext(Device, attributes);
        if (Context == 0 || !backend.MakeContextCurrent(Context))
        {
            backend.Report($"Failed to setup context: {backend.DeviceError(Device)}");
            return false;
        }
        contextCurrent = true;

        var version = backend.GetText(RenderText.Version);
        if (version?.Contains("ALSOFT", StringComparison.Ordinal) != true)
            backend.Report("Unsupported OpenAL implementation. Install OpenAL Soft for a better experience.");
        foreach (var field in Enum.GetValues<RenderText>())
            backend.Report($"{field}: {(field == RenderText.Version ? version : backend.GetText(field))}", true);
        foreach (var extension in SourceExtensions)
            if (backend.Supports(extension)) extensions.Add(extension);

        backend.SpeedOfSound(343.3f);
        if (HasExtension("ALC_EXT_EFX")) backend.ListenerMetersPerUnit(1);
        backend.SetInverseDistanceModel();
        if (HasExtension("AL_EXT_source_distance_model")) backend.EnableSourceDistanceModels();
        LoadExtension("AL_SOFT_deferred_updates", false, "alDeferUpdatesSOFT", "alProcessUpdatesSOFT");
        LoadExtension("AL_SOFT_source_latency", false, "alGetSourcei64vSOFT");
        LoadExtension("AL_SOFT_source_resampler", false, "alGetStringiSOFT");
        LoadExtension("ALC_SOFT_pause_device", true, "alcDevicePauseSOFT", "alcDeviceResumeSOFT");
        if (CheckError() || !AllocateSources(requested)) return false;
        channels.WasInWater = false;
        if (options.Efx && LoadExtension("ALC_EXT_EFX", false, EfxProcedures)) InitializeEffects();
        if (slot != 0) backend.Report("EFX enabled");
        if (HasExtension("AL_SOFT_source_resampler") && options.Resampler != "Default")
            SelectResampler(options.Resampler);
        return true;
    }

    private bool LoadExtension(string extension, bool deviceProcedure, params string[] names)
    {
        if (!HasExtension(extension)) return false;
        var found = true;
        foreach (var name in names)
        {
            var procedure = deviceProcedure ? backend.ResolveDevice(Device, name) : backend.Resolve(name);
            procedures.Add(name, procedure);
            found &= procedure != 0;
        }
        if (found) return true;
        extensions.Remove(extension);
        foreach (var name in names) procedures.Remove(name);
        backend.Report($"OpenAL extension {extension} has missing procedures");
        return false;
    }

    public void DeferUpdates()
    {
        var address = Procedure("alDeferUpdatesSOFT");
        if (address != 0) backend.InvokeUpdate(address);
        else backend.SuspendContext(backend.GetCurrentContext());
    }

    public void ProcessUpdates()
    {
        var address = Procedure("alProcessUpdatesSOFT");
        if (address != 0) backend.InvokeUpdate(address);
        else backend.ProcessContext(backend.GetCurrentContext());
    }

    private bool AllocateSources(int requested)
    {
        var available = (long)backend.DeviceInteger(Device, DeviceField.MonoSources)
            + backend.DeviceInteger(Device, DeviceField.StereoSources);
        var limit = available == 0 ? requested : Math.Min(requested, available);
        for (var i = 0; i < limit; i++)
        {
            var source = backend.GenerateSource();
            if (CheckError() || source == 0) break;
            sources.Add(source);
            channels.RegisterFreeSource(source);
        }
        if (sources.Count == 0)
        {
            backend.Report("Could not generate any sound sources");
            return false;
        }
        backend.Report(FormattableString.Invariant($"Allocated {sources.Count} sources"), true);
        return true;
    }

    private void InitializeEffects()
    {
        if (CheckError()) return;
        var probe = backend.GenerateProbeEffect();
        if (!CheckError() && probe != 0)
        {
            try
            {
                backend.SetEffectType(probe, EffectType.EaxReverb);
                if (backend.GetError() is null) backend.Report("EAX Reverb found", true);
                backend.SetEffectType(probe, EffectType.Reverb);
                if (backend.GetError() is null) backend.Report("Standard Reverb found", true);
            }
            finally
            {
                backend.DeleteEffect(probe);
                CheckError();
            }
        }

        slot = backend.GenerateSlot();
        backend.GenerateFilters(filters);
        if (!CheckError() && slot != 0 && filters[0] != 0 && filters[1] != 0)
        {
            backend.SetLowPass(filters[0]);
            backend.SetLowPass(filters[1]);
            if (!CheckError())
            {
                backend.Report("Lowpass found", true);
                return;
            }
        }
        ReleaseEnvironment();
        CheckError();
    }

    private void SelectResampler(string name)
    {
        var count = backend.ResamplerCount();
        for (var index = 0; index < count; index++)
        {
            if (!string.Equals(backend.ResamplerName(index), name, StringComparison.Ordinal)) continue;
            foreach (var source in sources) backend.SetResampler(source, index);
            return;
        }
        backend.Report($"Failed to find resampler {name}");
    }

    private bool CheckError()
    {
        if (backend.GetError() is not { } error) return false;
        backend.Report(error);
        return true;
    }

    private void ReleaseEnvironment()
    {
        var oldSlot = slot;
        slot = 0;
        var ownedFilters = filters.Where(filter => filter != 0).ToArray();
        Array.Clear(filters);
        try
        {
            if (oldSlot != 0) backend.DeleteSlot(oldSlot);
        }
        finally
        {
            if (ownedFilters.Length != 0) backend.DeleteFilters(ownedFilters);
        }
    }

    public void Dispose()
    {
        if (Device == 0) return;
        try
        {
            if (contextCurrent)
            {
                try { streams?.Dispose(); }
                finally
                {
                    try
                    {
                        if (sources.Count != 0)
                        {
                            channels.ForgetSources(sources.ToHashSet());
                            backend.DeleteSources(sources);
                        }
                    }
                    finally
                    {
                        sources.Clear();
                        try { cachedEffects?.Dispose(); }
                        finally { ReleaseEnvironment(); }
                    }
                }
            }
        }
        finally
        {
            var device = Device;
            var context = Context;
            Device = Context = 0;
            extensions.Clear();
            procedures.Clear();
            try
            {
                try
                {
                    if (contextCurrent && !backend.MakeContextCurrent(0))
                        backend.Report($"Failed to clear current context: {backend.DeviceError(device)}");
                }
                finally
                {
                    if (context != 0) backend.DestroyContext(context);
                }
            }
            finally
            {
                contextCurrent = false;
                backend.CloseDevice(device);
            }
        }
    }
}
