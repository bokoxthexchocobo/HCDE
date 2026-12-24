namespace HCDE.Gamedata;

/// <summary>Player sound registration and skin replay from s_advsound.cpp.</summary>
public sealed class VmSndInfoPlayerRegistry1450Slice(SndInfoData initial)
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private sealed record SkinMapping(string ClassName, int Gender, string Slot, string Target, bool Alias);
    private readonly List<SkinMapping> savedSkins = [];

    public SndInfoData Current { get; private set; } = initial;
    public string? DefaultClass => Current.PlayerSounds.FirstOrDefault()?.ClassName;

    public IReadOnlyList<string> GetSortedClasses() =>
        Current.PlayerSounds.Select(entry => entry.ClassName).Distinct(Names).Order(Names).ToArray();

    public bool TrySetResource(string name, string resource, out string? error)
    {
        if (!TrySetResource(Current, name, resource, out var next, out error)) return false;
        Current = next;
        return true;
    }

    public string? RegisterLump(string className, int gender, string slot, string? resource, bool fromSkin = false) =>
        Register(new(className, gender, slot, resource ?? "", false), fromSkin);

    public string? RegisterAlias(string className, int gender, string slot, string target, bool fromSkin = false) =>
        Register(new(className, gender, slot, target, true), fromSkin);

    public string? Duplicate(string className, int gender, string slot, string sourceSlot)
    {
        var target = Current.PlayerReservedSlots.Contains(sourceSlot, Names)
            ? FindRegisteredTarget(Current.PlayerSounds, className, gender, sourceSlot)
            : Current.Sounds.ContainsKey(sourceSlot) || Current.Aliases.ContainsKey(sourceSlot) ||
                Current.RandomGroups.ContainsKey(sourceSlot) ? sourceSlot : "";
        return RegisterAlias(className, gender, slot, target);
    }

    private string? Register(SkinMapping mapping, bool fromSkin)
    {
        if ((uint)mapping.Gender > 2) throw new ArgumentOutOfRangeException("gender");
        if (!Current.PlayerReservedSlots.Contains(mapping.Slot, Names)) return null;
        Current = ApplyPlayerMapping(Current, mapping, out var target);
        if (fromSkin) savedSkins.Add(mapping);
        return target;
    }

    public void Reload(SndInfoData definitions)
    {
        var restored = definitions;
        foreach (var mapping in savedSkins)
        {
            if (restored.PlayerReservedSlots.Contains(mapping.Slot, Names))
                restored = ApplyPlayerMapping(restored, mapping, out _);
        }
        Current = restored;
    }

    public void MarkPlayerSounds(string className, Action<string> markUsed)
    {
        var sounds = Current.PlayerSounds;
        if (!sounds.Any(entry => Names.Equals(entry.ClassName, className)))
            className = DefaultClass ?? "";
        // The native precache pass reads the male list for each gender iteration.
        foreach (var entry in sounds)
            if (entry.Gender == 0 && Names.Equals(entry.ClassName, className) && entry.Target.Length != 0)
                markUsed(entry.Target);
    }

    private static SndInfoData ApplyPlayerMapping(SndInfoData data, SkinMapping mapping, out string target)
    {
        target = mapping.Target;
        if (!mapping.Alias)
        {
            var baseName = PlayerResourceName(mapping.ClassName, mapping.Gender, mapping.Slot);
            target = baseName;
            for (var suffix = 2; data.Sounds.ContainsKey(target) || data.Aliases.ContainsKey(target) ||
                data.RandomGroups.ContainsKey(target); suffix++)
                target = FormattableString.Invariant($"{baseName}#{suffix}");
            var sounds = new Dictionary<string, string>(data.Sounds, Names) { [target] = mapping.Target };
            var settings = new Dictionary<string, SndInfoSoundSettings>(data.Settings, Names)
            {
                [target] = new(PitchMask: data.CurrentPitchMask)
            };
            data = data with { Sounds = sounds, Settings = settings };
        }
        var players = data.PlayerSounds.ToList();
        SetPlayerSound(players, new(mapping.ClassName, mapping.Gender, mapping.Slot, target));
        return data with { PlayerSounds = players.AsReadOnly() };
    }

    internal static string PlayerResourceName(string className, int gender, string slot) =>
        FormattableString.Invariant($"__player/{className}/{gender}/{slot}");

    internal static string FindRegisteredTarget(IReadOnlyList<SndInfoPlayerSound> sounds, string className,
        int gender, string slot)
    {
        var entries = sounds.Where(entry => Names.Equals(entry.ClassName, className)).ToArray();
        if (entries.Length == 0 && sounds.Count > 0)
            entries = sounds.Where(entry => Names.Equals(entry.ClassName, sounds[0].ClassName)).ToArray();
        var selected = entries.Any(entry => entry.Gender == gender) ? gender : entries.Select(entry => entry.Gender).DefaultIfEmpty(0).Min();
        return entries.FirstOrDefault(entry => entry.Gender == selected && Names.Equals(entry.Slot, slot))?.Target ?? "";
    }

    internal static void SetPlayerSound(List<SndInfoPlayerSound> sounds, SndInfoPlayerSound mapping)
    {
        var index = sounds.FindIndex(entry => entry.Gender == mapping.Gender && Names.Equals(entry.ClassName, mapping.ClassName)
            && Names.Equals(entry.Slot, mapping.Slot));
        if (index < 0) sounds.Add(mapping);
        else sounds[index] = mapping;
    }

    internal static bool TrySetResource(SndInfoData data, string name, string resource, out SndInfoData result, out string? error)
    {
        result = data;
        var sounds = new Dictionary<string, string>(data.Sounds, Names);
        var aliases = new Dictionary<string, string>(data.Aliases, Names);
        var groups = new Dictionary<string, IReadOnlyList<string>>(data.RandomGroups, Names);
        var settings = new Dictionary<string, SndInfoSoundSettings>(data.Settings, Names);
        error = AssignResource(name, resource, data.PlayerReservedSlots.Contains(name, Names),
            data.PlayerCompatibilityTargets, data.CurrentPitchMask, sounds, aliases, groups, settings);
        if (error is not null) return false;
        result = data with { Sounds = sounds, Aliases = aliases, RandomGroups = groups, Settings = settings };
        return true;
    }

    internal static string? AssignResource(string name, string resource, bool reserved,
        IReadOnlyDictionary<string, string> compatibility, int pitchMask, Dictionary<string, string> sounds,
        Dictionary<string, string> aliases, Dictionary<string, IReadOnlyList<string>> groups,
        Dictionary<string, SndInfoSoundSettings> settings)
    {
        if (compatibility.ContainsKey(name) && groups.ContainsKey(name))
            return "Redefining a random player compatibility sound is unsupported.";
        if (reserved) return "Sounds that are reserved for players cannot be reassigned.";
        if (compatibility.TryGetValue(name, out var target))
        {
            if (target.Length == 0) return "Replacing a silent player compatibility target is unsupported.";
            name = target;
        }
        var prior = settings.GetValueOrDefault(name) ?? new SndInfoSoundSettings(PitchMask: pitchMask);
        settings[name] = prior.NearLimit == -1
            ? prior with { NearLimit = 2, LimitRange = 65536, IsTentative = false }
            : prior with { IsTentative = false };
        sounds[name] = resource;
        aliases.Remove(name);
        groups.Remove(name);
        return null;
    }
}
