using HCDE.Gamedata;

namespace HCDE.MapLoader;

/// <summary>Player sound lookup, skin class selection, and sound equivalence from s_advsound.cpp.</summary>
public static class VmDoomPlayerSound1448Slice
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private const int Male = 0;
    private const int LastGender = 2;

    public sealed record Player(int Gender, int SkinIndex, string? OverrideSoundClass = null, bool PawnDisallowsSkins = false);
    public sealed record Actor(string? DefaultSoundClass, Player? Player);

    public static string GetSoundClass(PlayLevel level, Actor actor, IReadOnlyList<string> skins)
    {
        var player = actor.Player;
        if (!string.IsNullOrEmpty(player?.OverrideSoundClass)) return player.OverrideSoundClass;
        if (player is { PawnDisallowsSkins: false } && (uint)player.SkinIndex < (uint)skins.Count)
        {
            var playerClassCount = level.PlayerSounds.Select(sound => sound.ClassName).Distinct(Names).Count();
            if (player.SkinIndex >= playerClassCount) return skins[player.SkinIndex];
        }
        return string.IsNullOrEmpty(actor.DefaultSoundClass) ? "player" : actor.DefaultSoundClass;
    }

    public static bool TryResolveForActor(PlayLevel level, string sound, Actor? actor, IReadOnlyList<string> skins,
        bool hexen, out string resolved, out string? error, Func<string, bool>? isAvailable = null)
    {
        if (actor?.Player is { } player)
            return TryResolveSlot(level, sound, GetSoundClass(level, actor, skins), out resolved, out error,
                player.Gender, isAvailable);
        return TryResolveSlot(level, sound, hexen ? "fighter" : "player", out resolved, out error,
            Male, isAvailable);
    }

    public static bool TryResolveExtended(PlayLevel level, string name, string extension, Actor? actor,
        IReadOnlyList<string> skins, bool hexen, out string resolved, out string? error,
        Func<string, bool>? isAvailable = null)
    {
        var extended = $"{name}-{extension}";
        if (ContainsSound(level, extended))
            return TryResolveForActor(level, extended, actor, skins, hexen, out resolved, out error, isAvailable);
        if (ContainsSound(level, name))
            return TryResolveForActor(level, name, actor, skins, hexen, out resolved, out error, isAvailable);
        resolved = "";
        error = null;
        return true;
    }

    public static bool TryResolveSlot(PlayLevel level, string sound, string className, out string resolved,
        out string? error, int gender = Male, Func<string, bool>? isAvailable = null)
    {
        if (gender is < Male or > LastGender) throw new ArgumentOutOfRangeException(nameof(gender));
        resolved = sound;
        error = null;
        var definitions = level.PlayerSounds;
        if (!IsPlayerSlot(level, sound)) return true;
        var classes = definitions.ToLookup(entry => entry.ClassName, Names);
        var slots = definitions.Select(entry => entry.Slot).ToHashSet(Names);
        var defaultClass = definitions[0].ClassName;
        var visited = new HashSet<string>(Names);
        while (slots.Contains(resolved))
        {
            if (!visited.Add(resolved))
            {
                error = "sound-player-alias-cycle";
                return false;
            }
            var entry = FindAvailable(classes[className], resolved, gender, isAvailable);
            if (entry is null && !Names.Equals(className, defaultClass))
                entry = FindAvailable(classes[defaultClass], resolved, gender, isAvailable);
            resolved = entry?.Target ?? "";
        }
        return true;
    }

    private static SndInfoPlayerSound? FindAvailable(IEnumerable<SndInfoPlayerSound> source, string slot,
        int gender, Func<string, bool>? isAvailable)
    {
        var entries = source.ToArray();
        if (entries.Length == 0) return null;
        var selectedGender = entries.Any(entry => entry.Gender == gender) ? gender : entries.Min(entry => entry.Gender);
        bool Matches(SndInfoPlayerSound entry) => Names.Equals(entry.Slot, slot) && (isAvailable?.Invoke(entry.Target) ?? true);
        return entries.FirstOrDefault(entry => entry.Gender == selectedGender && Matches(entry))
            ?? (selectedGender != Male ? entries.FirstOrDefault(entry => entry.Gender == Male && Matches(entry)) : null);
    }

    public static bool TryAreEquivalent(PlayLevel level, string first, string second, Actor? actor,
        IReadOnlyList<string> skins, bool hexen, out bool equivalent, out string? error,
        Func<string, bool>? isAvailable = null)
    {
        error = null;
        equivalent = Names.Equals(first, second);
        if (equivalent || first.Length == 0 || second.Length == 0) return true;
        if (!TryResolveIdentity(level, first, actor, skins, hexen, isAvailable, out var resolvedFirst, out error) ||
            !TryResolveIdentity(level, second, actor, skins, hexen, isAvailable, out var resolvedSecond, out error))
            return false;
        equivalent = Names.Equals(resolvedFirst, resolvedSecond);
        return true;
    }

    private static bool TryResolveIdentity(PlayLevel level, string sound, Actor? actor, IReadOnlyList<string> skins,
        bool hexen, Func<string, bool>? isAvailable, out string identity, out string? error)
    {
        var visited = new HashSet<string>(Names);
        error = null;
        identity = sound;
        while (identity.Length != 0)
        {
            if (!visited.Add(identity))
            {
                error = $"sound-alias-cycle: {identity}";
                return false;
            }
            if (IsPlayerSlot(level, identity))
            {
                if (!TryResolveForActor(level, identity, actor, skins, hexen, out identity, out error, isAvailable))
                    return false;
            }
            else if (SoundResourceResolver.TryGetNamedValue(level.RandomSoundGroups, identity, out _) ||
                !SoundResourceResolver.TryGetNamedValue(level.SoundAliases, identity, out var alias))
            {
                break;
            }
            else identity = alias;
        }
        return true;
    }

    private static bool ContainsSound(PlayLevel level, string name) =>
        SoundResourceResolver.TryGetNamedValue(level.SoundDefinitions, name, out _) ||
        SoundResourceResolver.TryGetNamedValue(level.SoundAliases, name, out _) ||
        SoundResourceResolver.TryGetNamedValue(level.RandomSoundGroups, name, out _) ||
        SoundResourceResolver.GetSoundSettings(level, name) is not null || IsPlayerSlot(level, name);

    private static bool IsPlayerSlot(PlayLevel level, string sound) =>
        level.PlayerSounds.Any(entry => Names.Equals(entry.Slot, sound));
}
