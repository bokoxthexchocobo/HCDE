namespace HCDE.Gamedata;

/// <summary>Sound definition loading and link integrity from s_advsound.cpp.</summary>
public sealed class VmSndInfoLifecycle1449Slice(
    Action<string> report, Action resetRumble, Action readyRumble, ISndInfoGameFilter? games = null)
{
    public enum Namespace { Global, StrifeVoices, Other }
    public sealed record Lump(string Name, Namespace Namespace, string Text = "", string? ResourceName = null);

    internal const string SilentSound = "{ no sound }";
    internal const string SilentResource = "DSEMPTY";
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private bool localLocked;
    public SndInfoData Current { get; private set; } = Empty();

    public void Clear()
    {
        Current = Empty();
        resetRumble();
    }

    public void LockLocal() => localLocked = true;

    public bool TryParseGlobal(IEnumerable<Lump> lumps, bool redefine, out string? error)
    {
        error = null;
        if (redefine && localLocked) return true;
        var data = Empty() with
        {
            Sounds = new Dictionary<string, string>(Names) { [SilentSound] = SilentResource }
        };
        foreach (var lump in lumps)
        {
            if (lump.Namespace == Namespace.StrifeVoices)
            {
                if (!TryAddStrifeVoice(data, lump, out var voiceData, out error)) return false;
                data = voiceData;
                continue;
            }
            if (lump.Namespace != Namespace.Global || !Names.Equals(lump.Name, "SNDINFO")) continue;
            if (!TryParseLump(lump, data, out var replacement, out error)) return false;
            data = replacement;
        }

        var finalized = CheckIntegrity(data);
        resetRumble();
        Current = finalized;
        readyRumble();
        return true;
    }

    public bool TryAddLocal(Lump lump, out string? error)
    {
        error = null;
        if (localLocked)
        {
            report("Local SNDINFO cannot be combined with DSDHacked sounds!");
            return true;
        }
        if (!TryParseLump(lump, Current, out var data, out error)) return false;
        Current = CheckIntegrity(data);
        readyRumble();
        return true;
    }

    private bool TryParseLump(Lump lump, SndInfoData previous, out SndInfoData result, out string? error)
    {
        if (SndInfoMapMusicParser.TryParseData(lump.Text, out result, out error, previous, games)) return true;
        error = $"{lump.Name}: {error}";
        return false;
    }

    private SndInfoData CheckIntegrity(SndInfoData data)
    {
        var aliases = new Dictionary<string, string>(data.Aliases, Names);
        var groups = new Dictionary<string, IReadOnlyList<string>>(data.RandomGroups, Names);
        var reserves = data.PlayerReservedSlots.ToHashSet(Names);
        var broken = new List<string>();

        // Diagnose every definition against the original graph before disabling any of them.
        foreach (var name in aliases.Keys.Concat(groups.Keys).Distinct(Names))
        {
            if (FindCycle(name, aliases, groups, reserves) is not { } cycle) continue;
            broken.Add(name);
            report($"Recursive sound {cycle.Directive} found for {name}: {string.Join(" -> ", cycle.Path)}");
        }
        if (broken.Count == 0) return data;

        var sounds = new Dictionary<string, string>(data.Sounds, Names) { [SilentSound] = SilentResource };
        foreach (var name in broken)
        {
            report($"Sound {name} has been disabled");
            groups.Remove(name);
            aliases[name] = SilentSound;
        }
        return data with { Sounds = sounds, Aliases = aliases, RandomGroups = groups };
    }

    private sealed record Cycle(string Directive, IReadOnlyList<string> Path);

    private static Cycle? FindCycle(string root, Dictionary<string, string> aliases,
        Dictionary<string, IReadOnlyList<string>> groups, IReadOnlySet<string> reserves)
    {
        var pending = new Stack<string>();
        var previous = new Dictionary<string, string?>(Names) { [root] = null };
        pending.Push(root);
        while (pending.TryPop(out var sound))
        {
            if (reserves.Contains(sound)) continue;
            var random = groups.TryGetValue(sound, out var choices);
            if (!random)
            {
                if (!aliases.TryGetValue(sound, out var target)) continue;
                choices = [target];
            }

            foreach (var target in choices!)
            {
                if (Names.Equals(target, root))
                    return new(random ? "$random" : "$alias", BuildPath(sound, root, previous));
                if (previous.TryAdd(target, sound)) pending.Push(target);
            }
        }
        return null;
    }

    private static IReadOnlyList<string> BuildPath(string end, string root, Dictionary<string, string?> previous)
    {
        var path = new List<string>();
        for (string? current = end; current is not null; current = previous[current]) path.Add(current);
        path.Reverse();
        path.Add(root);
        return path;
    }

    private static bool TryAddStrifeVoice(SndInfoData data, Lump lump, out SndInfoData result, out string? error)
    {
        var name = $"svox/{lump.Name}";
        if (VmSndInfoPlayerRegistry1450Slice.TrySetResource(data, name, lump.ResourceName ?? lump.Name,
            out result, out error)) return true;
        error = $"{lump.Name}: {error}";
        return false;
    }

    private static SndInfoData Empty() => new(new Dictionary<int, string>(), new Dictionary<string, string>(Names));
}
