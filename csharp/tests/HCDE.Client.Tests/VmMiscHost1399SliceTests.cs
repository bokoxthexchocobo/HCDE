using S = HCDE.Client.VmMiscHost1399Slice;

namespace HCDE.Client.Tests;

public class VmMiscHost1399SliceTests
{
    [Fact]
    public void RealFrameWritesPcxWithNativeAutomaticNameAndMessage()
    {
        WithDirectory(root =>
        {
            var log = new List<string>();
            S host = Host(root, log);
            host.ScreenshotType = "PCX";
            string? path = host.ScreenShot();
            Assert.NotNull(path);
            Assert.EndsWith("Screenshot_doom_20261127_030405.pcx", path);
            byte[] image = File.ReadAllBytes(path);
            Assert.True(VmPcxTextureImage.TryCreate(image, out _, out int width, out int height));
            Assert.Equal(2, width);
            Assert.Equal(1, height);
            Assert.Equal(new[] { "Captured Screenshot_doom_20261127_030405.pcx" }, log);
            Assert.NotEqual(path, host.ScreenShot()); // Existing file advances collision suffix.
        });
    }

    [Fact]
    public void DirectoryPriorityAndFolderCommandsNormalizeCreateThenOpen()
    {
        var events = new List<string>();
        var host = Host("default", new(), path => { events.Add("normalize:" + path); return path; },
            path => events.Add("open:" + path));
        host.MakeDirectory = path => events.Add("create:" + path);
        host.ScreenshotDirectory = "configured";
        host.ShotDirectory = "override";
        Assert.Equal("override/", host.OpenScreenshots());
        Assert.Equal(new[] { "normalize:override/", "create:override/", "open:override/" }, events);
        host.ShotDirectory = "";
        Assert.Equal("configured/", host.OpenScreenshots());
        host.ScreenshotDirectory = "";
        Assert.Equal("default/", host.OpenScreenshots());
        host.AppDataDirectory = "wads\\";
        Assert.Equal("wads\\", host.OpenWadDirectory());
        Assert.Equal("open:wads\\", events[^1]);
    }

    [Fact]
    public void ExplicitFilenameKeepsExistingExtensionAndDoesNotCreateDirectory()
    {
        WithDirectory(root =>
        {
            var log = new List<string>();
            var host = Host(root, log);
            host.ScreenshotType = "pcx";
            host.MakeDirectory = _ => throw new InvalidOperationException("Explicit paths do not create folders.");
            host.LongSaveMessages = true;
            string filename = Path.Combine(root, "custom.dat");
            Assert.Equal(filename, host.ScreenShot(filename));
            Assert.Equal("Captured " + filename, log.Single());
            Assert.Equal(Path.Combine(root, "noextension.pcx"), host.ScreenShot(Path.Combine(root, "noextension")));
        });
    }

    [Fact]
    public void NonPcxUsesRequiredPngEncoderAndOwnsTheOutputStream()
    {
        var log = new List<string>();
        S.ScreenshotBuffer captured = Image() with { Gamma = 2.2f };
        var stream = new MemoryStream();
        bool encoded = false;
        var host = new S("shots", "wads", () => captured,
            (output, image) => { Assert.Equal(captured, image); encoded = true; output.Write("encoded-by-host"u8); },
            path => path, _ => throw new InvalidOperationException(), log.Add);
        host.OpenOutput = _ => stream;
        host.Quiet = true;
        Assert.Equal("shot.png", host.ScreenShot("shot"));
        Assert.True(encoded);
        Assert.False(stream.CanWrite);
        Assert.Empty(log);
    }

    [Fact]
    public void EmptyCaptureAndFailedOpenRespectNativeQuietRules()
    {
        var log = new List<string>();
        var host = new S("shots", "wads", () => default,
            (_, _) => throw new InvalidOperationException(), path => path, _ => throw new InvalidOperationException(), log.Add);
        host.OpenOutput = _ => throw new InvalidOperationException("Empty capture must not open output.");
        Assert.Null(host.ScreenShot("shot"));
        Assert.Equal("Could not create screenshot.", log.Single());
        log.Clear();
        host.Quiet = true;
        Assert.Null(host.ScreenShot("shot"));
        Assert.Empty(log);
        host = Host("shots", log);
        host.Quiet = true;
        host.OpenOutput = _ => null;
        Assert.Null(host.ScreenShot("shot"));
        Assert.Equal("Could not open shot.png", log.Single());
    }

    [Fact]
    public void RealOutputOpenFailureReportsTheAttemptedPath()
    {
        WithDirectory(root =>
        {
            string blocker = Path.Combine(root, "file");
            File.WriteAllText(blocker, "blocker");
            var log = new List<string>();
            S host = Host(root, log);
            string path = Path.Combine(blocker, "shot.png");
            Assert.Null(host.ScreenShot(path));
            Assert.Equal("Could not open " + path, log.Single());
        });
    }

    [Fact]
    public void NameExhaustionDoesNotCaptureAndWriterFailureClosesWithoutSuccessLog()
    {
        var log = new List<string>();
        var host = new S("shots", "wads", () => throw new InvalidOperationException("Must not capture."),
            (_, _) => throw new InvalidOperationException(), path => path, _ => throw new InvalidOperationException(), log.Add);
        host.Exists = _ => true;
        host.MakeDirectory = _ => log.Add("directory-created");
        Assert.Null(host.ScreenShot());
        Assert.Equal("M_ScreenShot: Delete some screenshots", log[^1]);
        var stream = new MemoryStream();
        log.Clear();
        host = new S("shots", "wads", Image, (_, _) => throw new IOException("encoder failure"),
            path => path, _ => throw new InvalidOperationException(), log.Add);
        host.OpenOutput = _ => stream;
        Assert.Throws<IOException>(() => host.ScreenShot("shot"));
        Assert.False(stream.CanWrite);
        Assert.Empty(log);
    }

    [Fact]
    public void SaveDefaultsArchivesAndWritesRealConfigThenRestoresOriginalPath()
    {
        WithDirectory(root =>
        {
            var config = new VmConfigFile();
            string oldPath = Path.Combine(root, "original.ini"), newPath = Path.Combine(root, "override.ini");
            config.ChangePathName(oldPath);
            var calls = new List<string>();
            Assert.True(S.SaveDefaults(config, "doom", newPath,
                file => { calls.Add("global"); file.SetSection("Global", true); file.SetValueForKey("value", "1"); },
                (file, game) => { calls.Add(game); file.SetSection(game, true); file.SetValueForKey("value", "2"); },
                file => { calls.Add("write"); File.WriteAllText(file.PathName, file.WriteToText()); return true; }));
            Assert.Equal(new[] { "global", "doom", "write" }, calls);
            Assert.Equal(oldPath, config.PathName);
            Assert.False(File.Exists(oldPath));
            Assert.Contains("[doom]", File.ReadAllText(newPath));
        });
    }

    [Fact]
    public void SaveDefaultsHandlesAbsentConfigEmptyGameFailureAndExceptions()
    {
        Assert.True(S.SaveDefaults(null, "", null, null!, null!, null!));
        var config = new VmConfigFile();
        config.ChangePathName("old.ini");
        int globals = 0;
        Assert.False(S.SaveDefaults(config, "", "new.ini", _ => globals++,
            (_, _) => throw new InvalidOperationException("No game archive for empty name."), _ => false));
        Assert.Equal(1, globals);
        Assert.Equal("old.ini", config.PathName);
        Assert.Throws<IOException>(() => S.SaveDefaults(config, "doom", "new.ini",
            _ => throw new IOException(), (_, _) => throw new InvalidOperationException(), _ => true));
        Assert.Equal("old.ini", config.PathName);
    }

    static S Host(string directory, List<string> log, Func<string, string>? normalize = null, Action<string>? open = null) =>
        new(directory, directory, Image, (_, _) => throw new InvalidOperationException("Unexpected PNG encoding."),
            normalize ?? (path => path), open ?? (_ => throw new InvalidOperationException("Unexpected folder open.")), log.Add)
        { LocalTime = () => new DateTime(2026, 11, 27, 3, 4, 5) };

    static S.ScreenshotBuffer Image()
    {
        var frame = new SoftwareFrame(2, 1);
        frame.Clear(10, 20, 30);
        return new(frame.Pixels, frame.Width, frame.Height, frame.Width * 3, VmScreenshot1394Slice.PixelFormat.Rgb);
    }

    static void WithDirectory(Action<string> action)
    {
        string root = Path.Combine(Path.GetTempPath(), "hcde1399-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { action(root); }
        finally
        {
            foreach (string file in Directory.EnumerateFiles(root)) File.Delete(file);
            Directory.Delete(root);
        }
    }
}
