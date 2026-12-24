namespace HCDE.Gamedata;

/// <summary>One player class and gender's reserved sound mappings.</summary>
internal sealed class VmPlayerSoundTable1451
{
    private readonly Dictionary<string, string> targets = new(StringComparer.OrdinalIgnoreCase);

    public VmPlayerSoundTable1451(IEnumerable<SndInfoPlayerSound> entries)
    {
        foreach (var entry in entries)
            targets[entry.Slot] = entry.Target;
    }

    public string Lookup(string slot) => targets.GetValueOrDefault(slot, "");

    public void MarkUsed(Action<string> markUsed)
    {
        foreach (var target in targets.Values)
            if (target.Length != 0)
                markUsed(target);
    }
}
