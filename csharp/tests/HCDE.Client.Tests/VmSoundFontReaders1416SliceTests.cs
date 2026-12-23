using System.Text;
using System.Text.Json;
using static HCDE.Client.VmSoundFontReaders1416Slice;

namespace HCDE.Client.Tests;

public class VmSoundFontReaders1416SliceTests
{
    private sealed class File(string key) : FileHandle
    {
        public string Key { get; } = key;
        public int CloseCount { get; private set; }
        public override void Dispose() => CloseCount++;
    }
    private sealed class Resource(Capture owner) : Archive
    {
        public int CloseCount { get; private set; }
        public override int FindEntry(string name)
        {
            owner.Trace.Add("archive:find:" + name); return owner.Entries.IndexOf(name);
        }
        public override FileHandle? OpenNewSeekableEntry(int index)
        {
            owner.Trace.Add("archive:entry:new:seekable:" + index);
            return owner.FailEntry ? null : owner.NewFile("entry:" + index);
        }
        public override void Dispose() { CloseCount++; owner.Trace.Add("archive:close"); }
    }
    private sealed class Capture
    {
        public List<string> Trace { get; } = [];
        public HashSet<string> Files { get; } = new(StringComparer.Ordinal);
        public List<string> Entries { get; } = [];
        public List<string> Lumps { get; } = [];
        public List<File> Opened { get; } = [];
        public List<File> Wrapped { get; } = [];
        public Resource? Archive { get; private set; }
        public bool FailWrap { get; set; }
        public bool FailEntry { get; set; }
        public Host Services { get; }
        public Capture(bool windows = false, bool archive = true)
        {
            Services = new Host {
                Windows = windows, ProgramDirectory = "P:/app",
                IsAbsolutePath = path => path.Length > 0 && (path[0] == '/' || windows &&
                    (path[0] == '\\' || path.Length > 1 && char.IsAsciiLetter(path[0]) && path[1] == ':')),
                OpenLooseFile = path => { Trace.Add("open:" + path); return Files.Contains(path) ? NewFile("file:" + path) : null; },
                OpenMemory = data => {
                    var key = "memory:" + Convert.ToHexString(data.Span).ToLowerInvariant(); Trace.Add(key); return NewFile(key);
                },
                OpenArchive = path => { Trace.Add("archive:open:" + path); Archive = archive ? new(this) : null; return Archive; },
                CheckLump = path => { Trace.Add("lump:check:" + path); return Lumps.IndexOf(path); },
                ReopenLump = index => { Trace.Add("lump:reopen:" + index); return index < 0 ? null : NewFile("lump:" + index); },
                WrapMusicReader = file => {
                    var typed = Assert.IsType<File>(file); Trace.Add("wrap:" + typed.Key);
                    if (FailWrap) throw new InvalidOperationException("wrap failed");
                    Wrapped.Add(typed); return new(Wrapped.Count);
                }
            };
        }
        public File NewFile(string key) { var file = new File(key); Opened.Add(file); return file; }
        public static Capture From(JsonElement c)
        {
            var capture = new Capture(c.GetProperty("windows").GetBoolean(), c.GetProperty("archive").GetBoolean());
            capture.Files.UnionWith(c.GetProperty("files").EnumerateArray().Select(s => s.GetString()!));
            capture.Entries.AddRange(c.GetProperty("entries").EnumerateArray().Select(s => s.GetString()!));
            capture.Lumps.AddRange(c.GetProperty("lumps").EnumerateArray().Select(s => s.GetString()!));
            return capture;
        }
        public Reader Create(string kind, string filename) => kind switch {
            "sf2" => new Sf2Reader(Services, filename), "zip" => new ZipReader(Services, filename),
            "patch" => new PatchSetReader(Services, filename), "lump" => new LumpPatchSetReader(Services, filename),
            _ => throw new ArgumentException("Unknown reader kind", nameof(kind)) };
    }
    private static string Key(FileHandle? reader) => reader is null ? string.Empty : Assert.IsType<File>(reader).Key;

    [Fact]
    public void AllReaderPathsMatchTwentySixExtractedNativeWindowsAndPosixCases()
    {
        using var fixture = JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures/soundfont-readers1416-native.json")));
        var cases = fixture.RootElement.GetProperty("cases"); var expected = fixture.RootElement.GetProperty("expected");
        Assert.Equal(26, cases.GetArrayLength());
        for (var i = 0; i < cases.GetArrayLength(); i++)
        {
            var c = cases[i]; var e = expected[i]; var capture = Capture.From(c);
            var reader = capture.Create(c.GetProperty("kind").GetString()!, c.GetProperty("filename").GetString()!);
            foreach (var path in c.GetProperty("paths").EnumerateArray()) reader.AddPath(path.GetString()!);
            var results = new List<string[]>();
            foreach (var query in c.GetProperty("queries").EnumerateArray())
            {
                var result = reader.Open(query.GetString());
                using var file = result.Reader;
                results.Add([Key(file), result.Filename]);
            }
            var custom = reader.OpenInterface(c.GetProperty("interface").GetString());
            var customKey = custom is null ? string.Empty : capture.Wrapped[custom.Id - 1].Key;
            Assert.Equal(e.GetProperty("paths").EnumerateArray().Select(s => s.GetString()), reader.Paths);
            Assert.Equal(e.GetProperty("base").GetString(), reader.BasePath);
            Assert.Equal(e.GetProperty("main").GetString(), reader.MainConfigFilename);
            reader.Dispose();
            Assert.Equal(e.GetProperty("trace").EnumerateArray().Select(s => s.GetString()), capture.Trace);
            Assert.Equal(e.GetProperty("custom").GetString(), customKey);
            var nativeResults = e.GetProperty("results"); Assert.Equal(nativeResults.GetArrayLength(), results.Count);
            for (var n = 0; n < results.Count; n++)
                Assert.Equal(nativeResults[n].EnumerateArray().Select(s => s.GetString()), results[n]);
            foreach (var file in capture.Opened)
                Assert.Equal(capture.Wrapped.Contains(file) ? 0 : 1, file.CloseCount);
            foreach (var file in capture.Wrapped) file.Dispose();
        }
    }

    [Fact]
    public void ConfigProbeClosesEverySuccessAndLastFallbackWins()
    {
        var c = new Capture(); c.Files.UnionWith(["/usr/local/lib/timidity/timidity.cfg", "/etc/timidity/timidity.cfg", "/etc/timidity.cfg"]);
        using var reader = new PatchSetReader(c.Services, "timidity.cfg");
        Assert.Equal("/etc/", reader.BasePath); Assert.Equal(3, c.Opened.Count);
        Assert.All(c.Opened, file => Assert.Equal(1, file.CloseCount));
        using var result = reader.OpenMainConfigFile(); Assert.Equal("file:/etc/timidity.cfg", Key(result));
    }

    [Fact]
    public void BackendCallbacksTransferFileOwnershipAndCloseArchiveOnce()
    {
        var c = new Capture(); c.Entries.Add("patch.pat");
        var reader = new ZipReader(c.Services, "patch.zip"); var callbacks = reader.AsBackendReader();
        callbacks.AddPath("patches"); var custom = callbacks.OpenInterface("patch.pat");
        Assert.NotNull(custom); Assert.Equal(0, Assert.Single(c.Wrapped).CloseCount);
        callbacks.Close(); callbacks.Close(); Assert.Equal(1, c.Archive!.CloseCount);
        c.Wrapped[0].Dispose(); Assert.Equal(1, c.Wrapped[0].CloseCount);
        Assert.Throws<ObjectDisposedException>(() => reader.Open("patch.pat"));
    }

    [Fact]
    public void FailedWrapperClosesFileAndPropagatesError()
    {
        var c = new Capture { FailWrap = true }; c.Files.Add("bank.sf2");
        using var reader = new Sf2Reader(c.Services, "bank.sf2");
        Assert.Equal("wrap failed", Assert.Throws<InvalidOperationException>(() => reader.OpenInterface("bank.sf2")).Message);
        Assert.Equal(1, Assert.Single(c.Opened).CloseCount); Assert.Empty(c.Wrapped);
    }

    [Fact]
    public void ExistingArchiveEntryFailureDoesNotFallBackToLooseFile()
    {
        var c = new Capture { FailEntry = true }; c.Entries.Add("patch.pat"); c.Files.Add("patch.pat");
        using var reader = new ZipReader(c.Services, "patch.zip");
        Assert.Null(reader.OpenFile("patch.pat")); Assert.DoesNotContain("open:patch.pat", c.Trace);
    }

    [Fact]
    public void Sf2ConfigPreservesUtf8AndQuotedFilenameWithoutOpeningLooseFiles()
    {
        var c = new Capture(); const string filename = "bank-\u00e9.sf2";
        using var reader = new Sf2Reader(c.Services, filename);
        using var file = reader.OpenMainConfigFile();
        Assert.Equal("memory:" + Convert.ToHexString(Encoding.UTF8.GetBytes($"soundfont \"{filename}\"\n")).ToLowerInvariant(), Key(file));
        Assert.DoesNotContain(c.Trace, s => s.StartsWith("open:"));
    }
}
