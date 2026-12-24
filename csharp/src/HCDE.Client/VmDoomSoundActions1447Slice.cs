using System.Globalization;
using System.Text;
using static HCDE.Client.VmDoomSoundDispatch1444Slice;
using MapPoint = HCDE.Client.VmOpenAlChannels1426Slice.Point;
using Flags = HCDE.Playsim.SimulationSoundFlags;

namespace HCDE.Client;

/// <summary>Doom sound actions, resource selection, and console commands.</summary>
public sealed class VmDoomSoundActions1447Slice(VmDoomSoundActions1447Slice.Host host, VmDoomSoundDispatch1444Slice dispatch)
{
    private const int ChannelMask = 7;
    private const int BodyChannel = 4;
    private const int AutoChannel = 0;
    private const float IdleAttenuation = 1.001f;

    public sealed record Definition(string Name, int PitchMask, int Lump = -1, int? Link = null,
        bool PlayerReserved = false, bool RandomHeader = false);

    public abstract class Host
    {
        public abstract int SoundCount { get; }
        public abstract bool NetGame { get; }
        public abstract MapPoint? ConsolePawnPosition { get; }
        public abstract Definition GetSound(int sound);
        public abstract int FindSound(string name);
        public abstract IReadOnlyList<int> RandomChoices(int list);
        public abstract int NextSoundRandom(int maximum);
        public abstract string LumpShortName(int lump);
        public abstract Stream OpenSoundLump(int lump);
        public abstract void CacheBaseSound(int sound);
        public abstract int ResolveBaseSound(Source source, int sound, ref float attenuation);
        public abstract int FindSkinnedSound(int? actorId, int sound);
        public abstract Actor? SpawnSpeakerIcon(MapPoint position, bool allowReplacement);
        public abstract void Print(string text);
        public abstract void ResetSound();
    }

    public int SoundAction(int sound, int packedChannel, double volume, double attenuation, double pitch, double startTime) =>
        StartSoundAction(sound, packedChannel & ChannelMask, packedChannel & ~ChannelMask, volume, attenuation, pitch, startTime);

    public int StartSoundAction(int sound, int channel, int flags, double volume, double attenuation, double pitch, double startTime)
    {
        dispatch.SoundPitch(channel, (Flags)flags, sound, (float)volume, (float)attenuation, (float)pitch, (float)startTime);
        return 0;
    }

    public void StartAt(MapPoint position, int sound, int channel, int flags, double volume, double attenuation, double pitch, double startTime) =>
        dispatch.SoundPitchAt(position, channel, (Flags)flags, sound, (float)volume, (float)attenuation, (float)pitch, (float)startTime);

    public int StartAtAction(MapPoint position, int sound, int channel, int flags, double volume, double attenuation,
        double pitch, double startTime)
    {
        StartAt(position, sound, channel, flags, volume, attenuation, pitch, startTime);
        return 0;
    }

    public void CacheSound(int sound)
    {
        if (!host.GetSound(sound).PlayerReserved) host.CacheBaseSound(sound);
    }

    public int ResolveSound(Source source, int sound, ref float attenuation)
    {
        if (!host.GetSound(sound).PlayerReserved) return host.ResolveBaseSound(source, sound, ref attenuation);
        return host.FindSkinnedSound(source.Kind == SourceKind.Actor ? source.Id : null, sound);
    }

    public byte[] ReadSound(int lump)
    {
        using var stream = host.OpenSoundLump(lump);
        var buffer = new byte[checked((int)stream.Length)];
        var count = stream.ReadAtLeast(buffer, buffer.Length, false);
        if (count != buffer.Length) Array.Resize(ref buffer, count);
        return buffer;
    }

    public int PickReplacement(int sound)
    {
        var visited = new HashSet<int>();
        while (host.GetSound(sound) is { RandomHeader: true } entry)
        {
            if (!visited.Add(sound))
                throw new InvalidDataException($"Recursive random sound '{entry.Name}'.");
            var choices = GetChoices(entry);
            if (choices.Count == 0)
                throw new InvalidDataException($"Random sound '{entry.Name}' has no choices.");
            sound = choices[host.NextSoundRandom(choices.Count)];
        }
        return sound;
    }

    private IReadOnlyList<int> GetChoices(Definition entry) =>
        host.RandomChoices(entry.Link ?? throw new InvalidDataException($"Random sound '{entry.Name}' has no list."));

    public void PrintSoundList()
    {
        for (var id = 0; id < host.SoundCount; id++)
        {
            var entry = host.GetSound(id);
            var prefix = FormattableString.Invariant($"{id,3}. {entry.Name}");
            if (entry.RandomHeader)
            {
                var text = new StringBuilder(FormattableString.Invariant($"{prefix} -> #{entry.Link} {{"));
                foreach (var choice in GetChoices(entry))
                    text.Append(' ').Append(host.GetSound(choice).Name).Append(' ');
                host.Print(text.Append("}\n").ToString());
            }
            else if (entry.PlayerReserved)
                host.Print(FormattableString.Invariant($"{prefix} <<player sound {entry.Link ?? -1}>>\n"));
            else if (entry.Lump != -1)
                host.Print($"{prefix} ({host.LumpShortName(entry.Lump)})\n");
            else if (entry.Link is int alias)
                host.Print($"{prefix} -> {host.GetSound(alias).Name}\n");
            else
                host.Print($"{prefix} **not present**\n");
            host.Print($"    PitchMask = {entry.PitchMask.ToString(CultureInfo.InvariantCulture)}\n");
        }
    }

    public void SoundListCommand() => PrintSoundList();

    public void PlaySoundCommand(string? name)
    {
        if (name is not null && FindCommandSound(name) is int sound)
            dispatch.Sound(AutoChannel, Flags.Ui, sound, 1f, 0f);
    }

    public void LoopSoundCommand(string? name)
    {
        if (name is null || host.NetGame || host.ConsolePawnPosition is not { } position) return;
        if (FindCommandSound(name) is int sound &&
            host.SpawnSpeakerIcon(position with { Z = position.Z + 32 }, allowReplacement: true) is { } icon)
            dispatch.SoundActor(icon, BodyChannel, Flags.Loop, sound, 1f, IdleAttenuation);
    }

    public void ResetSoundCommand() => host.ResetSound();

    private int? FindCommandSound(string name)
    {
        var id = host.FindSound(name);
        if (id > 0) return id;
        host.Print($"'{name}' is not a sound\n");
        return null;
    }
}
