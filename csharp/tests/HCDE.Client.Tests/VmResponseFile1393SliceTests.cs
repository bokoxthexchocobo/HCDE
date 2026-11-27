using S = HCDE.Client.VmResponseFile1393Slice;

namespace HCDE.Client.Tests;

public class VmResponseFile1393SliceTests
{
    [Fact]
    public void ParserMatchesNativeReferenceForGeneratedCommandLines()
    {
        const string alphabet = " ab\t\n\"\\;#$012";
        uint state = 1393;
        ulong hash = 14695981039346656037UL;
        void Mix(uint value) => hash = unchecked((hash ^ value) * 1099511628211UL);
        for (int sample = 0; sample < 4096; sample++)
        {
            var input = new System.Text.StringBuilder();
            for (int i = 0; i < sample % 97; i++)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                input.Append(alphabet[(int)(state % alphabet.Length)]);
            }
            string[] tokens = S.ParseCommandLine(input.ToString());
            Mix((uint)tokens.Length);
            foreach (string token in tokens)
            {
                Mix((uint)token.Length);
                foreach (char character in token) Mix(character);
            }
        }
        // Standalone g++ build of unchanged m_misc.cpp ParseCommandLine.
        Assert.Equal(0x249516cb9744b261UL, hash);
    }

    [Fact]
    public void ParserKeepsNativeQuoteBoundariesAndEscapes()
    {
        Assert.Equal(new[] { "one", "two three", "", "four", "five", "six" },
            S.ParseCommandLine(" \tone \"two three\" \"\" four\"five\"six\r\n"));
        Assert.Equal(new[] { "a\"b", "c\\d", "unfinished" },
            S.ParseCommandLine("\"a\\\"b\" \"c\\d\" \"unfinished"));
    }

    [Fact]
    public void ParserStopsAtNulAndPreservesLiteralUnquotedBackslashes()
    {
        Assert.Equal(new[] { "a\\b", "$variable", "x;y" },
            S.ParseCommandLine("a\\b $variable x;y\0ignored"));
        Assert.Empty(S.ParseCommandLine("\t\r\n\0ignored"));
        Assert.Equal(new[] { "ab" }, S.ParseCommandLine("\"ab\0ignored"));
    }

    [Fact]
    public void ExpansionPreservesOrderAndReusesCommentRemoval()
    {
        var files = new Dictionary<string, string>
        {
            ["outer"] = "# comment\n --iwad \"doom two.wad\"\n@inner\n--map MAP02",
            ["inner"] = "  # comment\n--skill 4\n--file mod#1.wad"
        };
        var reads = new List<string>();
        var logs = new List<string>();
        string[] original = { "hcde", "before", "@outer", "after" };
        var result = S.Expand(original, path => { reads.Add(path); return files[path]; }, logs.Add);
        Assert.Equal(new[] { "hcde", "before", "--iwad", "doom two.wad", "--skill", "4",
            "--file", "mod#1.wad", "--map", "MAP02", "after" }, result);
        Assert.Equal(new[] { "outer", "inner" }, reads);
        Assert.Equal("@outer", original[2]);
        Assert.Contains("Added 2 response files, now have 11 command-line args:", logs);
    }

    [Fact]
    public void EmptyAndMissingFilesAreRemovedWithoutCountingAsExpansions()
    {
        var logs = new List<string>();
        var result = S.Expand(new[] { "@executable", "@missing", "@empty", "tail" },
            path => path == "empty" ? "# only a comment\n" : null, logs.Add);
        Assert.Equal(new[] { "@executable", "tail" }, result);
        Assert.Equal(new[] { "No such response file (missing)!", "Found response file empty!" }, logs);
    }

    [Fact]
    public void SelfReferenceHitsLimitAndDoesNotReadFurtherFiles()
    {
        int reads = 0;
        var logs = new List<string>();
        var result = S.Expand(new[] { "hcde", "@loop", "@later", "tail" },
            _ => { reads++; return "@loop"; }, logs.Add);
        Assert.Equal(100, reads);
        Assert.Equal(new[] { "hcde", "tail" }, result);
        Assert.Contains("Response file limit of 100 hit.", logs);
        Assert.Contains("Ignored response file loop.", logs);
        Assert.Contains("Ignored response file later.", logs);
    }

    [Fact]
    public void ExpansionTruncatesAtNulAndPropagatesUnexpectedReadErrors()
    {
        var result = S.Expand(new[] { "hcde", "@args" }, _ => "--help\0--bad", _ => { });
        Assert.Equal(new[] { "hcde", "--help" }, result);
        Assert.Throws<UnauthorizedAccessException>(() => S.Expand(new[] { "hcde", "@private" },
            _ => throw new UnauthorizedAccessException(), _ => { }));
    }

    [Fact]
    public void ResponseArgumentsFeedTheExistingLauncher()
    {
        var result = S.Expand(new[] { "hcde", "@args" },
            _ => "--iwad \"doom two.wad\" --map MAP02 --skill 4", _ => { });
        Assert.True(LauncherPlan.TryParse(result[1..], out var selection, out var error), error);
        Assert.Equal("doom two.wad", selection.IwadPath);
        Assert.Equal("MAP02", selection.MapName);
        Assert.Equal(4, selection.Skill);
    }

    [Fact]
    public void FileReaderReadsRealFilesAndReportsMissingPaths()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "--help");
            Assert.Equal("--help", S.ReadFile(path));
        }
        finally
        {
            File.Delete(path);
        }
        Assert.Null(S.ReadFile(path));
    }

    [Fact]
    public void BareAtAndUnreadableFileWarnAndPreserveFollowingArguments()
    {
        string path = Path.GetTempFileName();
        try
        {
            using var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var logs = new List<string>();
            var result = S.Expand(new[] { "hcde", "@", "@" + path, "--help" }, S.ReadFile, logs.Add);
            Assert.Equal(new[] { "hcde", "--help" }, result);
            Assert.Equal(new[] { "No such response file ()!", $"No such response file ({path})!" }, logs);
        }
        finally
        {
            File.Delete(path);
        }
        Assert.Null(S.ReadFile(Path.GetTempPath()));
        Assert.Throws<ArgumentNullException>(() => S.ReadFile(null!));
    }
}
