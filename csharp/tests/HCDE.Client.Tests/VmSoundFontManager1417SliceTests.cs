using System.Text;
using System.Text.Json;
using static HCDE.Client.VmSoundFontManager1417Slice;
using Readers = HCDE.Client.VmSoundFontReaders1416Slice;

namespace HCDE.Client.Tests;

public class VmSoundFontManager1417SliceTests
{
    private sealed class Input(Capture owner, string path, byte[] data) : Probe
    {
        public int Closed { get; private set; }
        public override int Read(Span<byte> destination)
        {
            owner.Trace.Add("file:read:" + destination.Length);
            if (owner.FailRead) throw new IOException("read failed");
            var count = Math.Min(destination.Length, data.Length); data.AsSpan(0, count).CopyTo(destination); return count;
        }
        public override void Dispose() { Closed++; owner.Trace.Add("file:close:" + path); }
    }
    private sealed class Handle(Capture owner, string path) : Readers.FileHandle
    {
        public int Closed { get; private set; }
        public override void Dispose() { Closed++; owner.Trace.Add("file:close:" + path); }
    }
    private sealed class DirectoryConfig(Capture owner, JsonElement? options) : SearchConfig
    {
        private int position;
        public override bool SetSection(string section)
        {
            owner.Trace.Add("config:section:" + section); position = 0;
            return options is not { } c || c.GetProperty("section").GetBoolean();
        }
        public override (string Key, string Value)? Next()
        {
            owner.Trace.Add("config:next");
            if (options is not { } c) return null;
            var settings = c.GetProperty("settings");
            if (position >= settings.GetArrayLength()) return null;
            var entry = settings[position++]; return (entry[0].GetString()!, entry[1].GetString()!);
        }
    }
    private sealed class Resource(Capture owner) : Catalog
    {
        public int Closed { get; private set; }
        public override int EntryCount { get { owner.Trace.Add("archive:count"); return owner.Entries.Count; } }
        public override int FindEntry(string name)
        {
            owner.Trace.Add("archive:find:" + name);
            if (owner.FailFind) throw new IOException("find failed");
            return owner.Entries.IndexOf(name);
        }
        public override void Dispose() { Closed++; owner.Trace.Add("archive:close"); }
    }
    private sealed class ReaderArchive(Capture owner) : Readers.Archive
    {
        public int Closed { get; private set; }
        public override int FindEntry(string name) { owner.Trace.Add("archive:find:" + name); return owner.Entries.IndexOf(name); }
        public override Readers.FileHandle OpenNewSeekableEntry(int index) => owner.NewHandle("entry:" + index);
        public override void Dispose() { Closed++; owner.Trace.Add("archive:close"); }
    }
    private sealed class Capture
    {
        public List<string> Trace { get; } = [];
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);
        public List<string> Entries { get; } = ["timidity.cfg", "patch.pat"];
        public List<string> Lumps { get; } = [];
        public List<Input> Probes { get; } = [];
        public List<Handle> Handles { get; } = [];
        public List<Resource> Catalogs { get; } = [];
        public List<ReaderArchive> Archives { get; } = [];
        public List<Readers.FileHandle> Wrapped { get; } = [];
        public bool FailRead { get; set; }
        public bool FailFind { get; set; }
        public VmSoundFontManager1417Slice Manager { get; }
        public Capture(JsonElement? options = null)
        {
            bool B(string name) => options is not { } c || c.GetProperty(name).GetBoolean();
            if (options is { } data)
            {
                foreach (var file in data.GetProperty("files").EnumerateObject()) Files.Add(file.Name, Bytes(file.Value.GetString()!));
                Entries.Clear(); Entries.AddRange(data.GetProperty("entries").EnumerateArray().Select(s => s.GetString()!));
                if (data.TryGetProperty("lumps", out var lumps)) Lumps.AddRange(lumps.EnumerateArray().Select(s => s.GetString()!));
            }
            var readers = new Readers.Host {
                Windows = true, ProgramDirectory = "P:/app",
                IsAbsolutePath = path => path.Length > 0 && (path[0] is '/' or '\\' || path.Length > 1 && char.IsAsciiLetter(path[0]) && path[1] == ':'),
                OpenLooseFile = path => { Trace.Add("file:open:" + path); return Files.ContainsKey(path) ? NewHandle(path) : null; },
                OpenMemory = bytes => { Trace.Add("memory:" + Convert.ToHexString(bytes.Span).ToLowerInvariant()); return NewHandle("memory"); },
                OpenArchive = path => {
                    Trace.Add("archive:open:" + path + ":0");
                    Assert.All(Probes, p => Assert.Equal(1, p.Closed));
                    if (!B("archive")) return null;
                    var archive = new ReaderArchive(this); Archives.Add(archive); return archive;
                },
                CheckLump = path => { Trace.Add("lump:check:" + path); return Lumps.IndexOf(path); },
                ReopenLump = index => index < 0 ? null : NewHandle("lump:" + index),
                WrapMusicReader = file => { Wrapped.Add(file); return new(Wrapped.Count); }
            };
            var config = new DirectoryConfig(this, options);
            Manager = new(new Host {
                Readers = readers,
                ExtractBase = (path, extension) => VmCmdLibPaths.ExtractFileBase(path, extension, forceBackslash: true),
                OpenProbe = path => {
                    Trace.Add("file:open:" + path);
                    if (!Files.TryGetValue(path, out var bytes)) return null;
                    var probe = new Input(this, path, bytes); Probes.Add(probe); return probe;
                },
                OpenCatalog = (path, quiet) => {
                    Trace.Add("archive:open:" + path + ":" + (quiet ? 1 : 0));
                    if (!B("catalog")) return null;
                    var catalog = new Resource(this); Catalogs.Add(catalog); return catalog;
                },
                GetConfig = B("callback") ? () => { Trace.Add("config:get"); return B("config") ? config : null; } : null,
                ScanDirectory = (directory, mask, recursive) => {
                    Trace.Add($"scan:{directory}:{mask}:{(recursive ? 1 : 0)}");
                    if (options is not { } c || !c.GetProperty("directories").TryGetProperty(directory, out var list)) return null;
                    return list.EnumerateArray().Select(e => new DirectoryEntry(e.GetProperty("path").GetString()!, e.GetProperty("directory").GetBoolean())).ToArray();
                },
                NicePath = path => {
                    Trace.Add("nice:" + path);
                    return options is { } c && c.GetProperty("nice").TryGetProperty(path, out var result) ? result.GetString()! : path;
                },
                FileExists = path => { Trace.Add("exists:" + path); return Files.ContainsKey(path); },
                Debug = (level, text) => Trace.Add((level == DebugLevel.Spammy ? "spam:" : "notify:") + text)
            });
        }
        public Handle NewHandle(string path) { var handle = new Handle(this, path); Handles.Add(handle); return handle; }
        public static byte[] Bytes(string kind) => Encoding.ASCII.GetBytes(kind switch {
            "sf2" => "RIFF1234sfbkLIST", "wopl" => "WOPL3-BANK\0", "wopn" => "WOPN2-BANK\0", "wopn2" => "WOPN2-B2NK\0",
            "zip" => "PKarchive", "short" => "RIFF", "empty" => "", "bad" => "not a bank", "shortwopl" => "WOPL3-BANK",
            _ => throw new ArgumentException("Unknown fixture format", nameof(kind)) });
    }

    [Fact]
    public void DiscoverySelectionAndReaderIntegrationMatchTwentyFourExtractedNativeCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures/soundfont-manager1417-native.json")));
        var cases = fixture.RootElement.GetProperty("cases"); var expected = fixture.RootElement.GetProperty("expected");
        Assert.Equal(24, cases.GetArrayLength());
        for (var i = 0; i < cases.GetArrayLength(); i++)
        {
            var c = cases[i]; var e = expected[i]; var capture = new Capture(c); var manager = capture.Manager;
            foreach (var file in c.GetProperty("process").EnumerateArray()) manager.ProcessOneFile(file.GetString()!);
            for (var n = 0; n < c.GetProperty("collect").GetInt32(); n++) manager.InitSoundFonts();
            var found = new List<int>(); var opened = new List<string>();
            foreach (var query in c.GetProperty("find").EnumerateArray())
            {
                var info = manager.FindSoundFont(query[0].GetString(), query[1].GetInt32());
                found.Add(info is null ? -1 : manager.SoundFonts.ToList().IndexOf(info));
            }
            foreach (var query in c.GetProperty("open").EnumerateArray())
            {
                using var reader = manager.OpenSoundFont(query[0].GetString(), query[1].GetInt32());
                opened.Add(reader switch { Readers.Sf2Reader => "sf2", Readers.ZipReader z => z.IsOk ? "zip" : "zip-invalid",
                    Readers.PatchSetReader => "patch", Readers.LumpPatchSetReader => "lump", null => "none", _ => throw new InvalidOperationException("Unexpected reader") });
                if (reader is Readers.Sf2Reader sf2) { using var memory = sf2.OpenMainConfigFile(); }
            }
            Assert.Equal(e.GetProperty("trace").EnumerateArray().Select(s => s.GetString()), capture.Trace);
            Assert.Equal(e.GetProperty("found").EnumerateArray().Select(s => s.GetInt32()), found);
            Assert.Equal(e.GetProperty("opened").EnumerateArray().Select(s => s.GetString()), opened);
            var fonts = e.GetProperty("fonts"); Assert.Equal(fonts.GetArrayLength(), manager.SoundFonts.Count);
            for (var n = 0; n < fonts.GetArrayLength(); n++)
            {
                var actual = manager.SoundFonts[n]; var native = fonts[n];
                Assert.Equal(native[0].GetString(), actual.Name); Assert.Equal(native[1].GetString(), actual.NameWithExtension);
                Assert.Equal(native[2].GetString(), actual.Filename); Assert.Equal(native[3].GetInt32(), (int)actual.Type);
            }
            Assert.All(capture.Probes, p => Assert.Equal(1, p.Closed)); Assert.All(capture.Handles, p => Assert.Equal(1, p.Closed));
            Assert.All(capture.Catalogs, p => Assert.Equal(1, p.Closed)); Assert.All(capture.Archives, p => Assert.Equal(1, p.Closed));
        }
    }

    [Fact]
    public void ReadFailureClosesProbeAndPropagatesWithoutAddingFont()
    {
        var c = new Capture { FailRead = true }; c.Files.Add("a.sf2", Capture.Bytes("sf2"));
        Assert.Equal("read failed", Assert.Throws<IOException>(() => c.Manager.ProcessOneFile("a.sf2")).Message);
        Assert.Empty(c.Manager.SoundFonts); Assert.Equal(1, Assert.Single(c.Probes).Closed);
    }

    [Fact]
    public void CatalogFailureClosesArchiveAndOuterProbe()
    {
        var c = new Capture { FailFind = true }; c.Files.Add("z.zip", Capture.Bytes("zip"));
        Assert.Equal("find failed", Assert.Throws<IOException>(() => c.Manager.ProcessOneFile("z.zip")).Message);
        Assert.Empty(c.Manager.SoundFonts); Assert.Equal(1, Assert.Single(c.Catalogs).Closed); Assert.Equal(1, Assert.Single(c.Probes).Closed);
    }

    [Fact]
    public void BackendAdaptersResolveRealReaderAndTransferItsMemoryHandle()
    {
        var c = new Capture(); c.Files.Add("path/bank.sf2", Capture.Bytes("sf2")); c.Manager.ProcessOneFile("path/bank.sf2");
        Assert.Equal("path/bank.sf2", c.Manager.BackendInfo("bank", 1)!.Filename);
        var backend = Assert.IsType<VmMusicInit1415Slice.SoundFontReader>(c.Manager.BackendReader("bank", 1));
        var custom = backend.OpenInterface(null!); Assert.NotNull(custom);
        Assert.Equal(0, Assert.IsType<Handle>(Assert.Single(c.Wrapped)).Closed);
        backend.Close(); c.Wrapped[0].Dispose(); Assert.Equal(1, c.Handles[0].Closed);
    }

    [Fact]
    public void TenByteBankHeaderUsesNativeZeroInitializedTailAndDuplicatesSkipIo()
    {
        var c = new Capture(); c.Files.Add("x.wopl", Capture.Bytes("shortwopl")); c.Manager.ProcessOneFile("x.wopl");
        Assert.Equal(Format.Wopl, Assert.Single(c.Manager.SoundFonts).Type); c.Trace.Clear();
        c.Manager.ProcessOneFile("other/X.zip"); Assert.Equal(new[] { "spam:SF.s: other/X.zip\n" }, c.Trace);
    }

    [Fact]
    public void LumpConfigPrecedesAllowedMaskAndShortNamesAreSafe()
    {
        var c = new Capture(); c.Lumps.Add("custom.cfg");
        using var reader = c.Manager.OpenSoundFont("custom.cfg", 0); Assert.IsType<Readers.LumpPatchSetReader>(reader);
        Assert.Equal(new[] { "lump:check:custom.cfg", "lump:check:custom.cfg" }, c.Trace);
        c.Trace.Clear(); Assert.Null(c.Manager.OpenSoundFont("", 0)); Assert.Empty(c.Trace);
    }
}
