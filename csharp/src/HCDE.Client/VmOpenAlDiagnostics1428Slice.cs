using System.Globalization;
using Channel = HCDE.Client.VmOpenAlChannels1426Slice.Channel;

namespace HCDE.Client;

/// <summary>OpenAL status, device menus and source eviction ranking from oalsound.cpp.</summary>
public sealed class VmOpenAlDiagnostics1428Slice(VmOpenAlDiagnostics1428Slice.Backend backend, Action<string> print)
{
    public enum DeviceField { Frequency, Major, Minor, MonoSources, StereoSources, EfxMajor, EfxMinor, AuxiliarySends, Refresh }
    public enum DeviceText { Name, AllNames, Extensions }
    public enum AlText { Vendor, Renderer, Version, Extensions }
    public sealed record SourceCounts(uint Total, uint Effects, uint Streams, uint Free);
    public sealed record RankedChannel(Channel Channel, int Priority);
    public sealed record Option(string Value, string Label);

    public abstract class Backend
    {
        public abstract string? GetDeviceText(DeviceText field, bool current);
        public abstract int GetDeviceInteger(DeviceField field, int fallback = 0);
        public abstract bool DeviceExtension(string name, bool current);
        public abstract string? GetDeviceError(bool current);
        public abstract string? GetAlText(AlText field);
        public abstract void CheckAlError();
        public abstract SourceCounts GetSourceCounts();
        public abstract bool IsOpenAlPresent();
        public abstract bool HasCurrentContext();
        public abstract bool HasResamplerExtension();
        public abstract Func<int, string?>? ResolveResamplerName();
        public abstract int GetResamplerCount();
        public abstract IEnumerable<RankedChannel> ActiveChannels();
    }

    private const string Blue = "\u001cH";
    private const string Orange = "\u001cI";
    private const string Yellow = "\u001cK";
    private const string Normal = "\u001c-";
    private const string Bold = "\u001c+";
    private const string EnumerateAll = "ALC_ENUMERATE_ALL_EXT";

    public void PrintStatus()
    {
        print($"Output device: {Orange}{Text(backend.GetDeviceText(DeviceText.Name, true))}\n");
        backend.GetDeviceError(true);
        var rate = backend.GetDeviceInteger(DeviceField.Frequency);
        var major = backend.GetDeviceInteger(DeviceField.Major);
        var minor = backend.GetDeviceInteger(DeviceField.Minor);
        var mono = backend.GetDeviceInteger(DeviceField.MonoSources);
        var stereo = backend.GetDeviceInteger(DeviceField.StereoSources);
        if (backend.GetDeviceError(true) is null)
        {
            print(FormattableString.Invariant($"Device sample rate: {Blue}{rate}{Normal}hz\n"));
            print(FormattableString.Invariant($"ALC Version: {Blue}{major}.{minor}\n"));
            print($"ALC Extensions: {Orange}{Text(backend.GetDeviceText(DeviceText.Extensions, true))}\n");
            print(FormattableString.Invariant($"Available sources: {Blue}{mono + stereo}{Normal} ({Blue}{mono}{Normal} mono, {Blue}{stereo}{Normal} stereo)\n"));
        }
        if (!backend.DeviceExtension("ALC_EXT_EFX", true))
        {
            print("EFX not found\n");
        }
        else
        {
            major = backend.GetDeviceInteger(DeviceField.EfxMajor);
            minor = backend.GetDeviceInteger(DeviceField.EfxMinor);
            var sends = backend.GetDeviceInteger(DeviceField.AuxiliarySends);
            if (backend.GetDeviceError(true) is null)
            {
                print(FormattableString.Invariant($"EFX Version: {Blue}{major}.{minor}\n"));
                print(FormattableString.Invariant($"Auxiliary sends: {Blue}{sends}\n"));
            }
        }
        print($"Vendor: {Orange}{Text(backend.GetAlText(AlText.Vendor))}\n");
        print($"Renderer: {Orange}{Text(backend.GetAlText(AlText.Renderer))}\n");
        print($"Version: {Orange}{Text(backend.GetAlText(AlText.Version))}\n");
        print($"Extensions: {Orange}{Text(backend.GetAlText(AlText.Extensions))}\n");
        backend.CheckAlError();
    }

    public string GatherStats()
    {
        var refresh = backend.GetDeviceInteger(DeviceField.Refresh, 1);
        backend.GetDeviceError(true);
        var counts = backend.GetSourceCounts();
        var interval = refresh == 0 ? "inf" : (1000f / refresh).ToString("F1", CultureInfo.InvariantCulture);
        return FormattableString.Invariant($"{counts.Total} sources ({Yellow}{counts.Effects + counts.Streams}{Normal} active, {Yellow}{counts.Free}{Normal} free), Update interval: {Yellow}{interval}{Normal}ms");
    }

    public void PrintDriversList(string configured)
    {
        var names = GetDriverList();
        if (names is null)
        {
            print($"{Yellow}Failed to retrieve device list: {Text(backend.GetDeviceError(false))}\n");
            return;
        }
        var current = backend.DeviceExtension(EnumerateAll, true)
            ? backend.GetDeviceText(DeviceText.AllNames, true) : null;
        if (backend.GetDeviceError(true) is not null || current is null)
            current = backend.GetDeviceText(DeviceText.Name, true);
        if (current is null)
        {
            print($"{Yellow}Failed to retrieve device name: {Text(backend.GetDeviceError(true))}\n");
            return;
        }
        print($" {(configured == "Default" ? Bold : "")} 0. Default\n");
        var index = 1;
        foreach (var driver in ParseNames(names))
        {
            var marker = current == driver ? '*' : ' ';
            var style = configured == driver ? Bold : "";
            print(FormattableString.Invariant($"{marker}{style}{index,2}. {driver}\n"));
            index++;
        }
    }

    public Channel? FindLowestChannel()
    {
        RankedChannel? lowest = null;
        foreach (var candidate in backend.ActiveChannels())
        {
            if (candidate.Channel.Source is null) continue;
            if (lowest is null || candidate.Priority < lowest.Priority ||
                (candidate.Priority == lowest.Priority && candidate.Channel.DistanceSquared > lowest.Channel.DistanceSquared))
                lowest = candidate;
        }
        return lowest?.Channel;
    }

    public void BuildDeviceList(IList<Option> options, bool noOpenAl = false)
    {
        ResetOptions(options);
        if (noOpenAl || !backend.IsOpenAlPresent()) return;
        var names = GetDriverList();
        if (names is null)
        {
            print($"Failed to get device list: {Text(backend.GetDeviceError(false))}\n");
            return;
        }
        foreach (var name in ParseNames(names)) options.Add(new(name, name));
    }

    public void BuildResamplerList(IList<Option> options, bool noOpenAl = false)
    {
        ResetOptions(options);
        if (noOpenAl || !backend.IsOpenAlPresent() || !backend.HasCurrentContext() ||
            !backend.HasResamplerExtension()) return;
        var resolve = backend.ResolveResamplerName();
        if (resolve is null) return;
        var count = backend.GetResamplerCount();
        for (var index = 0; index < count; index++)
        {
            var name = resolve(index);
            if (name is not null) options.Add(new(name, name));
        }
    }

    private string? GetDriverList() => backend.GetDeviceText(
        backend.DeviceExtension(EnumerateAll, false) ? DeviceText.AllNames : DeviceText.Name, false);

    private static IEnumerable<string> ParseNames(string names)
    {
        foreach (var name in names.Split('\0'))
        {
            if (name.Length == 0) yield break;
            yield return name;
        }
    }

    private static void ResetOptions(IList<Option> options)
    {
        options.Clear();
        options.Add(new("Default", "Default"));
    }

    private static string Text(string? value) => value ?? "(null)";
}
