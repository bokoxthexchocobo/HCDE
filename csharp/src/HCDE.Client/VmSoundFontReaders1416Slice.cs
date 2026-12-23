using System.Text;

namespace HCDE.Client;

/// <summary>Soundfont search paths and SF2/archive/loose/lump readers from i_soundfont.cpp.</summary>
public static class VmSoundFontReaders1416Slice
{
    public abstract class FileHandle : IDisposable
    {
        public abstract void Dispose();
    }
    public abstract class Archive : IDisposable
    {
        public abstract int FindEntry(string name);
        public abstract FileHandle? OpenNewSeekableEntry(int index);
        public abstract void Dispose();
    }
    public sealed class Host
    {
        public bool Windows { get; init; } = OperatingSystem.IsWindows();
        public string ProgramDirectory { get; init; } = AppContext.BaseDirectory;
        public required Func<string, bool> IsAbsolutePath { get; init; }
        public required Func<string, FileHandle?> OpenLooseFile { get; init; }
        public required Func<ReadOnlyMemory<byte>, FileHandle> OpenMemory { get; init; }
        public required Func<string, Archive?> OpenArchive { get; init; }
        public required Func<string, int> CheckLump { get; init; }
        public required Func<int, FileHandle?> ReopenLump { get; init; }
        // A successful wrapper call takes ownership, as GetMusicReader does natively.
        public required Func<FileHandle, VmMusicInit1415Slice.CustomReader> WrapMusicReader { get; init; }
    }
    public sealed record OpenResult(FileHandle? Reader, string Filename);
    public abstract class Reader(Host host) : IDisposable
    {
        protected Host Services { get; } = host;
        protected bool AllowAbsolutePaths { get; init; }
        protected bool CaseSensitivePaths { get; init; }
        private readonly List<string> paths = [];
        private bool disposed;
        public IReadOnlyList<string> Paths => paths.AsReadOnly();
        public virtual string BasePath => string.Empty;
        public virtual string MainConfigFilename => BasePath + "timidity.cfg";
        public abstract FileHandle? OpenMainConfigFile();
        public abstract FileHandle? OpenFile(string name);
        public VmMusicInit1415Slice.SoundFontReader AsBackendReader() => new(OpenInterface, AddPath, Dispose);

        public OpenResult LookupFile(string name)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!Services.IsAbsolutePath(name))
            {
                for (var i = paths.Count - 1; i >= 0; i--)
                {
                    var full = paths[i] + name;
                    var file = OpenFile(full);
                    if (file is not null) return new(file, full);
                }
            }
            var fallback = OpenFile(name);
            return new(fallback, fallback is null ? string.Empty : name);
        }
        public void AddPath(string path)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (path.Length == 0 || !AllowAbsolutePaths && Services.IsAbsolutePath(path)) return;
            var normalized = VmCmdLibPaths.FixPathSeparator(path);
            if (!normalized.EndsWith('/')) normalized += '/';
            for (var i = 0; i < paths.Count; i++)
            {
                if (PathCompare(paths[i], normalized) != 0) continue;
                paths.RemoveAt(i); paths.Add(normalized); return;
            }
            paths.Add(normalized);
        }
        public int PathCompare(string left, string right) => string.Compare(left, right,
            CaseSensitivePaths ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        public OpenResult Open(string? name)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return name is null ? new(OpenMainConfigFile(), MainConfigFilename) : LookupFile(name);
        }
        public VmMusicInit1415Slice.CustomReader? OpenInterface(string? name)
        {
            var file = Open(name).Reader;
            if (file is null) return null;
            var transferred = false;
            try
            {
                var wrapper = Services.WrapMusicReader(file);
                transferred = true; return wrapper;
            }
            finally { if (!transferred) file.Dispose(); }
        }
        public virtual void Dispose()
        {
            paths.Clear(); disposed = true;
        }
    }
    public sealed class Sf2Reader : Reader
    {
        private readonly string filename;
        private readonly byte[] config;
        public Sf2Reader(Host host, string filename) : base(host)
        {
            this.filename = filename;
            config = Encoding.UTF8.GetBytes($"soundfont \"{filename}\"\n");
        }
        public override FileHandle OpenMainConfigFile() => Services.OpenMemory(config);
        public override FileHandle? OpenFile(string name) =>
            string.Equals(filename, name, StringComparison.OrdinalIgnoreCase) ? Services.OpenLooseFile(name) : null;
    }
    public sealed class ZipReader : Reader
    {
        private Archive? archive;
        public bool IsOk => archive is not null;
        public ZipReader(Host host, string filename) : base(host)
        {
            AllowAbsolutePaths = true;
            archive = host.OpenArchive(filename);
        }
        public override FileHandle? OpenMainConfigFile() => OpenFile("timidity.cfg");
        public override FileHandle? OpenFile(string name)
        {
            if (archive is not null)
            {
                var index = archive.FindEntry(name);
                if (index >= 0) return archive.OpenNewSeekableEntry(index);
            }
            return Services.OpenLooseFile(name);
        }
        public override void Dispose()
        {
            var owned = archive; archive = null;
            try { owned?.Dispose(); }
            finally { base.Dispose(); }
        }
    }
    public sealed class PatchSetReader : Reader
    {
        private readonly string fullPath = string.Empty;
        private readonly string basePath = string.Empty;
        public override string BasePath => basePath;
        public PatchSetReader(Host host, string filename) : base(host)
        {
            CaseSensitivePaths = !host.Windows;
            AllowAbsolutePaths = true;
            using var direct = host.OpenLooseFile(filename);
            if (direct is not null) fullPath = filename;
            else if (!host.IsAbsolutePath(filename))
            {
                string[] defaults = host.Windows ? ["C:/TIMIDITY", "/TIMIDITY", host.ProgramDirectory]
                    : ["/usr/local/lib/timidity", "/etc/timidity", "/etc"];
                foreach (var directory in defaults)
                {
                    var full = directory + "/" + filename;
                    using var probe = host.OpenLooseFile(full);
                    if (probe is not null) fullPath = full;
                }
            }
            if (fullPath.Length > 0)
            {
                fullPath = VmCmdLibPaths.FixPathSeparator(fullPath);
                basePath = VmCmdLibPaths.ExtractFilePath(fullPath);
                if (basePath.Length > 0 && !basePath.EndsWith('/')) basePath += '/';
            }
        }
        public override FileHandle? OpenMainConfigFile() => Services.OpenLooseFile(fullPath);
        public override FileHandle? OpenFile(string name) =>
            Services.OpenLooseFile(Services.IsAbsolutePath(name) ? name : basePath + name);
    }
    public sealed class LumpPatchSetReader : Reader
    {
        private readonly int index;
        private readonly string basePath;
        public override string BasePath => basePath;
        public LumpPatchSetReader(Host host, string filename) : base(host)
        {
            index = host.CheckLump(filename);
            basePath = VmCmdLibPaths.ExtractFilePath(VmCmdLibPaths.FixPathSeparator(filename));
            if (basePath.Length > 0 && !basePath.EndsWith('/')) basePath += '/';
        }
        public override FileHandle? OpenMainConfigFile() => Services.ReopenLump(index);
        public override FileHandle? OpenFile(string name)
        {
            if (Services.IsAbsolutePath(name)) return null;
            var found = Services.CheckLump(basePath + name);
            return found < 0 ? null : Services.ReopenLump(found);
        }
    }
}
