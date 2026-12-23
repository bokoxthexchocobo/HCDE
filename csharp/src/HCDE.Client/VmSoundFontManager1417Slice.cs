using static HCDE.Client.VmSoundFontReaders1416Slice;

namespace HCDE.Client;

/// <summary>Soundfont discovery, selection and reader creation from i_soundfont.cpp.</summary>
public sealed class VmSoundFontManager1417Slice
{
    [Flags]
    public enum Format { Sf2 = 1, Gus = 2, Wopl = 4, Wopn = 8 }
    public enum DebugLevel { Spammy, Notify }
    public sealed record Info(string Name, string NameWithExtension, string Filename, Format Type);
    public sealed record DirectoryEntry(string Path, bool IsDirectory);
    public abstract class Probe : IDisposable
    {
        public abstract int Read(Span<byte> destination);
        public abstract void Dispose();
    }
    public abstract class Catalog : IDisposable
    {
        public abstract int EntryCount { get; }
        public abstract int FindEntry(string name);
        public abstract void Dispose();
    }
    public abstract class SearchConfig
    {
        public abstract bool SetSection(string section);
        public abstract (string Key, string Value)? Next();
    }
    public sealed class Host
    {
        public required VmSoundFontReaders1416Slice.Host Readers { get; init; }
        public required Func<string, Probe?> OpenProbe { get; init; }
        public required Func<string, bool, Catalog?> OpenCatalog { get; init; }
        public Func<SearchConfig?>? GetConfig { get; init; }
        public required Func<string, string, bool, IReadOnlyList<DirectoryEntry>?> ScanDirectory { get; init; }
        public required Func<string, string> NicePath { get; init; }
        public required Func<string, bool> FileExists { get; init; }
        public required Action<DebugLevel, string> Debug { get; init; }
        public Func<string, bool, string> ExtractBase { get; init; } =
            (path, extension) => VmCmdLibPaths.ExtractFileBase(path, extension);
        public string GameName { get; init; } = "hcde";
    }
    private readonly Host host;
    private readonly List<Info> soundfonts = [];
    public IReadOnlyList<Info> SoundFonts => soundfonts.AsReadOnly();
    public VmSoundFontManager1417Slice(Host host)
    {
        ArgumentNullException.ThrowIfNull(host);
        this.host = host;
    }
    private void Log(string type, string path) => host.Debug(DebugLevel.Spammy, $"SF.{type}: {path}\n");
    private static bool IsSf2(ReadOnlySpan<byte> header) =>
        header[..4].SequenceEqual("RIFF"u8) && header[8..16].SequenceEqual("sfbkLIST"u8);

    public void ProcessOneFile(string filename)
    {
        var name = host.ExtractBase(filename, false);
        var withExtension = host.ExtractBase(filename, true);
        foreach (var info in soundfonts)
        {
            if (!string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            Log("s", filename); return;
        }
        using var file = host.OpenProbe(filename);
        if (file is null) return;
        Span<byte> header = stackalloc byte[16]; header.Clear(); file.Read(header);
        if (IsSf2(header))
        {
            Log("riff", filename); soundfonts.Add(new(name, withExtension, filename, Format.Sf2));
        }
        if (header[..11].SequenceEqual("WOPL3-BANK\0"u8))
        {
            Log("wopl", filename); soundfonts.Add(new(name, withExtension, filename, Format.Wopl));
        }
        if (header[..11].SequenceEqual("WOPN2-BANK\0"u8) || header[..11].SequenceEqual("WOPN2-B2NK\0"u8))
        {
            Log("wopn", filename); soundfonts.Add(new(name, withExtension, filename, Format.Wopn));
        }
        else if (header[..2].SequenceEqual("PK"u8))
        {
            Log("zip", filename);
            using var zip = host.OpenCatalog(filename, true);
            if (zip is not null && zip.EntryCount > 1 && zip.FindEntry("timidity.cfg") >= 0)
                soundfonts.Add(new(name, withExtension, filename, Format.Gus));
        }
    }
    public void CollectSoundfonts()
    {
        var config = host.GetConfig?.Invoke();
        if (config is not null && config.SetSection("SoundfontSearch.Directories"))
        {
            while (config.Next() is { } entry)
            {
                if (!string.Equals(entry.Key, "Path", StringComparison.OrdinalIgnoreCase)) continue;
                Log("d", entry.Value);
                var directory = VmCmdLibPaths.FixPathSeparator(host.NicePath(entry.Value));
                if (directory.Length == 0) continue;
                var list = host.ScanDirectory(directory, "*", true);
                if (list is null) continue;
                foreach (var file in list)
                    if (!file.IsDirectory) ProcessOneFile(file.Path);
            }
        }
        if (soundfonts.Count == 0)
            ProcessOneFile(host.NicePath($"$PROGDIR/soundfonts/{host.GameName}.sf2"));
    }
    public Info? FindSoundFont(string? name, int allowed)
    {
        foreach (var info in soundfonts)
        {
            if ((allowed & (int)info.Type) == 0 || !(string.IsNullOrEmpty(name) ||
                string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(info.NameWithExtension, name, StringComparison.OrdinalIgnoreCase))) continue;
            host.Debug(DebugLevel.Notify, $"Found compatible soundfont {info.NameWithExtension}\n");
            return info;
        }
        foreach (var info in soundfonts)
        {
            if ((allowed & (int)info.Type) == 0) continue;
            host.Debug(DebugLevel.Notify, $"Unable to find {name} soundfont. Falling back to {info.NameWithExtension}\n");
            return info;
        }
        return null;
    }
    public Reader? OpenSoundFont(string? name, int allowed)
    {
        if (name is null) return null;
        // Native code only accepts .cfg with at least one character before the extension.
        var configName = name.Length > 4 && name.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase);
        if (configName && host.Readers.CheckLump(name) >= 0) return new LumpPatchSetReader(host.Readers, name);
        if ((allowed & (int)Format.Sf2) != 0)
        {
            Span<byte> header = stackalloc byte[16]; header.Clear();
            using (var file = host.OpenProbe(name)) { file?.Read(header); }
            if (IsSf2(header)) return new Sf2Reader(host.Readers, name);
        }
        if ((allowed & (int)Format.Gus) != 0)
        {
            Span<byte> header = stackalloc byte[2]; header.Clear();
            using (var file = host.OpenProbe(name)) { file?.Read(header); }
            if (header.SequenceEqual("PK"u8))
            {
                var zip = new ZipReader(host.Readers, name);
                if (zip.IsOk) return zip;
                zip.Dispose();
            }
            if (configName && host.FileExists(name)) return new PatchSetReader(host.Readers, name);
        }
        var info = FindSoundFont(name, allowed);
        if (info is null) return null;
        return info.Type == Format.Sf2 ? new Sf2Reader(host.Readers, info.Filename) : new ZipReader(host.Readers, info.Filename);
    }
    public void InitSoundFonts() => CollectSoundfonts();
    public VmMusicInit1415Slice.SoundFontInfo? BackendInfo(string name, int allowed)
    {
        var info = FindSoundFont(name, allowed);
        return info is null ? null : new(info.Filename);
    }
    public VmMusicInit1415Slice.SoundFontReader? BackendReader(string name, int allowed) => OpenSoundFont(name, allowed)?.AsBackendReader();
}
