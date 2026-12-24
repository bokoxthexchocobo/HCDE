namespace HCDE.Gamedata;

/// <summary>Full-name sound namespace lookup before SNDINFO registration.</summary>
public sealed class VmSndInfoArchiveSounds1451(VmSndInfoPlayerRegistry1450Slice registry,
    Func<string, string?> findSoundResource)
{
    public bool TryAddSound(string name, string lumpName, out string? error) =>
        registry.TrySetResource(name, findSoundResource(lumpName) ?? "", out error);

    public string? AddPlayerSound(string className, int gender, string slot, string? lumpName) =>
        registry.RegisterLump(className, gender, slot, lumpName is null ? null : findSoundResource(lumpName));
}
