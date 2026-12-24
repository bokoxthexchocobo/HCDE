namespace HCDE.Gamedata;

/// <summary>Sound duration and console inspection from s_advsound.cpp.</summary>
public sealed class VmSndInfoQueries1451Slice(SndInfoData definitions)
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private static readonly string[] Genders = ["male", "female", "other"];

    public uint GetMilliseconds(string sound, Func<string, string?> resolvePlayerSound, Func<string, uint> loadDuration)
    {
        var activeGroups = new HashSet<string>(Names);
        return Measure(sound);

        uint Measure(string name)
        {
            if (definitions.PlayerReservedSlots.Contains(name, Names))
                return Load(resolvePlayerSound(name));
            if (definitions.RandomGroups.TryGetValue(name, out var choices))
            {
                if (!activeGroups.Add(name))
                    throw new InvalidOperationException($"Recursive random sound '{name}'.");
                uint longest = 0;
                foreach (var choice in choices)
                    longest = Math.Max(longest, Measure(choice));
                activeGroups.Remove(name);
                return longest;
            }
            return Load(definitions.Aliases.GetValueOrDefault(name, name));
        }

        uint Load(string? name) => name is not null && definitions.Sounds.TryGetValue(name, out var resource)
            && resource.Length != 0 && !Names.Equals(resource, VmSndInfoLifecycle1449Slice.SilentResource)
            ? loadDuration(resource) : 0;
    }

    public double GetSeconds(string sound, Func<string, string?> resolvePlayerSound, Func<string, uint> loadDuration) =>
        GetMilliseconds(sound, resolvePlayerSound, loadDuration) / 1000.0;

    public IEnumerable<string> DescribeSoundLinks()
    {
        var reserves = definitions.PlayerReservedSlots.ToHashSet(Names);
        foreach (var (name, target) in definitions.Aliases)
            if (!reserves.Contains(name) && !definitions.RandomGroups.ContainsKey(name))
                yield return $"{name} -> {DisplayName(target)}";
    }

    public IEnumerable<string> DescribePlayerSounds()
    {
        foreach (var soundClass in definitions.PlayerSounds.GroupBy(entry => entry.ClassName, Names).OrderBy(group => group.Key, Names))
        {
            foreach (var gender in soundClass.GroupBy(entry => entry.Gender).OrderBy(group => group.Key))
            {
                yield return $"\n{soundClass.Key}, {Genders[gender.Key]}:";
                var targets = new VmPlayerSoundTable1451(gender);
                foreach (var slot in definitions.PlayerReservedSlots)
                    yield return $" {slot,-16}{DisplayName(targets.Lookup(slot))}";
            }
        }
    }

    private static string DisplayName(string target) => target.Length == 0 ? "{ no sound }" : target;
}
