using System.Globalization;
using System.Text;
using S = HCDE.Client.VmCmdLibFileSystem1398Slice;

namespace HCDE.Client.Tests;

public class VmCmdLibFileSystem1398SliceTests
{
    [Fact]
    public void QueriesDistinguishFilesDirectoriesMissingAndUnicodePaths()
    {
        WithDirectory(root =>
        {
            string file = Path.Combine(root, "palette-\u00e9.dat");
            File.WriteAllText(file, "palette");
            Assert.True(S.FileExists(file));
            Assert.False(S.DirExists(file));
            Assert.True(S.DirEntryExists(root, out bool isDirectory));
            Assert.True(isDirectory);
            Assert.True(S.DirExists(root));
            Assert.False(S.FileExists(root));
            Assert.False(S.DirEntryExists(Path.Combine(root, "missing"), out isDirectory));
            Assert.False(isDirectory);
            Assert.False(S.DirEntryExists(null, out isDirectory));
            Assert.False(isDirectory);
            Assert.False(S.FileExists(""));
            Assert.True(S.FileReadable(file));
            using (var locked = File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.True(S.FileReadable(file));
            Assert.True(S.FileReadable(root));
            Assert.False(S.FileReadable(Path.Combine(root, "missing")));
            Assert.False(S.FileReadable(null));
            Assert.False(S.FileReadable("invalid\0path"));
        });
    }

    [Fact]
    public void RecursiveSearchFindsNestedFilesAndPrefersTheBaseDirectory()
    {
        WithDirectory(root =>
        {
            string nested = Path.Combine(root, "one", "two");
            S.CreatePath(nested);
            S.CreatePath(nested + Path.DirectorySeparatorChar);
            Assert.True(Directory.Exists(nested));
            File.WriteAllText(Path.Combine(nested, "mod.wad"), "nested");
            Assert.Equal(Path.GetFullPath(Path.Combine(nested, "mod.wad")),
                Path.GetFullPath(S.RecursiveFileExists(root, "mod.wad")));
            File.WriteAllText(Path.Combine(root, "mod.wad"), "base");
            Assert.Equal(root + "/mod.wad", S.RecursiveFileExists(root, "mod.wad"));
            Assert.Equal("", S.RecursiveFileExists(root, "missing.wad"));
            Assert.Equal("", S.RecursiveFileExists(Path.Combine(root, "missing"), "mod.wad"));
        });
    }

    [Fact]
    public void RecursiveSearchSkipsHiddenDirectoriesAndCreationErrorsPropagate()
    {
        WithDirectory(root =>
        {
            string hidden = Path.Combine(root, ".hidden");
            Directory.CreateDirectory(hidden);
            if (OperatingSystem.IsWindows()) File.SetAttributes(hidden, FileAttributes.Directory | FileAttributes.Hidden);
            File.WriteAllText(Path.Combine(hidden, "hidden.wad"), "hidden");
            Assert.Equal("", S.RecursiveFileExists(root, "hidden.wad"));
            string blocker = Path.Combine(root, "file");
            File.WriteAllText(blocker, "blocker");
            Assert.ThrowsAny<IOException>(() => S.CreatePath(Path.Combine(blocker, "child")));
            Assert.Throws<ArgumentException>(() => S.CreatePath(""));
        });
    }

    [Fact]
    public void GuidFormattingMatchesNativeCaseBracesTruncationAndTermination()
    {
        var guid = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");
        byte[] output = Enumerable.Repeat((byte)0xcc, 64).ToArray();
        S.FormatGuid(guid, output);
        Assert.Equal("{00112233-4455-6677-8899-aabbccddeeff}", Encoding.ASCII.GetString(output, 0, 38));
        Assert.Equal(0, output[38]);
        Assert.All(output[39..], value => Assert.Equal(0xcc, value));
        byte[] small = new byte[5];
        S.FormatGuid(guid, small);
        Assert.Equal("{001", Encoding.ASCII.GetString(small, 0, 4));
        Assert.Equal(0, small[4]);
        byte[] one = { 99 };
        S.FormatGuid(guid, one);
        Assert.Equal(0, one[0]);
        S.FormatGuid(guid, []);
    }

    [Fact]
    public void GeneratedGuidBuffersMatchCompiledNativeReference()
    {
        uint state = 1398;
        uint Next() { state ^= state << 13; state ^= state >> 17; state ^= state << 5; return state; }
        ulong hash = 14695981039346656037UL;
        for (int sample = 0; sample < 32; sample++)
        {
            uint first = Next();
            ushort second = (ushort)Next(), third = (ushort)Next();
            var tail = new byte[8];
            for (int i = 0; i < 8; i++) tail[i] = (byte)Next();
            var guid = new Guid(unchecked((int)first), unchecked((short)second), unchecked((short)third), tail);
            foreach (int size in new[] { 0, 1, 5, 39, 64 })
            {
                byte[] output = Enumerable.Repeat((byte)0xcc, 64).ToArray();
                S.FormatGuid(guid, output.AsSpan(0, size));
                foreach (byte value in output) hash = unchecked((hash ^ value) * 1099511628211UL);
            }
        }
        Assert.Equal(0x3379fe0bc40209a2UL, hash);
    }

    [Fact]
    public void EveryGuidCapacityPreservesTerminationAndSentinels()
    {
        Guid guid = Guid.Parse("01234567-89ab-cdef-0123-456789abcdef");
        byte[] expected = Encoding.ASCII.GetBytes("{01234567-89ab-cdef-0123-456789abcdef}");
        for (int size = 0; size <= 64; size++)
        {
            byte[] buffer = Enumerable.Repeat((byte)0xcc, 65).ToArray();
            S.FormatGuid(guid, buffer.AsSpan(0, size));
            if (size == 0) { Assert.All(buffer, value => Assert.Equal(0xcc, value)); continue; }
            int length = Math.Min(38, size - 1);
            Assert.Equal(expected[..length], buffer[..length]);
            Assert.Equal(0, buffer[length]);
            Assert.All(buffer[(length + 1)..], value => Assert.Equal(0xcc, value));
        }
    }

    [Fact]
    public void AsciiTimeUsesInvariantGregorianFieldsAndNativeUnknownFallback()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            Assert.Equal("2026-11-27 03:04:05", S.AsciiTime(() => new DateTime(2026, 11, 27, 3, 4, 5)));
            Assert.Equal("Unknown\n", S.AsciiTime(() => null));
            Assert.Throws<InvalidOperationException>(() => S.AsciiTime(() => throw new InvalidOperationException()));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    static void WithDirectory(Action<string> action)
    {
        string root = Path.Combine(Path.GetTempPath(), "hcde1398-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { action(root); }
        finally
        {
            // Remove only this test's files, then its empty directories; no recursive delete.
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) File.Delete(file);
            foreach (string dir in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(path => path.Length))
                Directory.Delete(dir);
            Directory.Delete(root);
        }
    }
}
