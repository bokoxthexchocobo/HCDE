namespace HCDE.Client;

/// <summary>Screenshot/folder dispatch and SaveDefaults from m_misc.cpp.</summary>
public sealed class VmMiscHost1399Slice
{
    public readonly record struct ScreenshotBuffer(ReadOnlyMemory<byte> Pixels, int Width, int Height,
        int Pitch, VmScreenshot1394Slice.PixelFormat Format, ReadOnlyMemory<byte> Palette = default, float Gamma = 1);

    private readonly Func<ScreenshotBuffer> capture;
    private readonly Action<Stream, ScreenshotBuffer> writePng;
    private readonly Func<string, string> normalizePath;
    private readonly Action<string> openFolder;
    private readonly Action<string> log;

    public string ShotDirectory { get; set; } = "";
    public string ScreenshotDirectory { get; set; } = "";
    public string DefaultScreenshotDirectory { get; set; }
    public string AppDataDirectory { get; set; }
    public string GameName { get; set; } = "doom";
    public string ScreenshotType { get; set; } = "png";
    public bool Quiet { get; set; }
    public bool LongSaveMessages { get; set; }
    public Func<DateTime?> LocalTime { get; set; } = () => DateTime.Now;
    public Func<string, bool> Exists { get; set; } = VmCmdLibFileSystem1398Slice.FileExists;
    public Action<string> MakeDirectory { get; set; } = VmCmdLibFileSystem1398Slice.CreatePath;
    public Func<string, Stream?> OpenOutput { get; set; } = OpenFile;

    public VmMiscHost1399Slice(string defaultScreenshotDirectory, string appDataDirectory,
        Func<ScreenshotBuffer> capture, Action<Stream, ScreenshotBuffer> writePng,
        Func<string, string> normalizePath, Action<string> openFolder, Action<string> log)
    {
        ArgumentException.ThrowIfNullOrEmpty(defaultScreenshotDirectory);
        ArgumentException.ThrowIfNullOrEmpty(appDataDirectory);
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(writePng);
        ArgumentNullException.ThrowIfNull(normalizePath);
        ArgumentNullException.ThrowIfNull(openFolder);
        ArgumentNullException.ThrowIfNull(log);
        DefaultScreenshotDirectory = defaultScreenshotDirectory;
        AppDataDirectory = appDataDirectory;
        this.capture = capture;
        this.writePng = writePng;
        this.normalizePath = normalizePath;
        this.openFolder = openFolder;
        this.log = log;
    }

    public string? ScreenShot(string? filename = null)
    {
        bool pcx = ScreenshotType.Equals("pcx", StringComparison.OrdinalIgnoreCase);
        string path;
        if (string.IsNullOrEmpty(filename))
        {
            string directory = PrepareDirectory(SelectScreenshotDirectory());
            if (!VmScreenshot1394Slice.FindFreeName(directory, GameName, pcx ? "pcx" : "png", LocalTime, Exists, out path))
            {
                log("M_ScreenShot: Delete some screenshots");
                return null;
            }
        }
        else
        {
            path = filename;
            VmCmdLibPaths.DefaultExtension(ref path, pcx ? ".pcx" : ".png");
        }

        ScreenshotBuffer image = capture();
        if (image.Pixels.IsEmpty)
        {
            if (!Quiet) log("Could not create screenshot.");
            return null;
        }
        Stream? output = OpenOutput(path);
        if (output is null)
        {
            log($"Could not open {path}");
            return null;
        }
        using (output)
        {
            if (pcx)
                VmScreenshot1394Slice.WritePcx(output, image.Pixels.Span, image.Palette.Span,
                    image.Format, image.Width, image.Height, image.Pitch);
            else
                writePng(output, image);
        }
        if (!Quiet)
        {
            int slash = LongSaveMessages ? -1 : path.LastIndexOfAny(new[] { ':', '/', '\\' });
            log($"Captured {path[(slash + 1)..]}");
        }
        return path;
    }

    public string OpenScreenshots()
    {
        string directory = PrepareDirectory(SelectScreenshotDirectory());
        openFolder(directory);
        return directory;
    }

    public string OpenWadDirectory()
    {
        string directory = PrepareDirectory(AppDataDirectory);
        openFolder(directory);
        return directory;
    }

    public static bool SaveDefaults(VmConfigFile? config, string gameName, string? filename,
        Action<VmConfigFile> archiveGlobal, Action<VmConfigFile, string> archiveGame, Func<VmConfigFile, bool> writeConfig)
    {
        if (config is null) return true;
        ArgumentNullException.ThrowIfNull(archiveGlobal);
        ArgumentNullException.ThrowIfNull(archiveGame);
        ArgumentNullException.ThrowIfNull(writeConfig);
        string oldPath = config.PathName;
        if (filename is not null) config.ChangePathName(filename);
        try
        {
            archiveGlobal(config);
            if (!string.IsNullOrEmpty(gameName)) archiveGame(config, gameName);
            return writeConfig(config);
        }
        finally
        {
            // Native captures oldPath but mistakenly reapplies filename; restore the original.
            if (filename is not null) config.ChangePathName(oldPath);
        }
    }

    private string SelectScreenshotDirectory() => ShotDirectory.Length > 0 ? ShotDirectory
        : ScreenshotDirectory.Length > 0 ? ScreenshotDirectory : DefaultScreenshotDirectory;

    private string PrepareDirectory(string directory)
    {
        if (directory.Length > 0 && directory[^1] != '/' && directory[^1] != '\\') directory += '/';
        directory = normalizePath(directory);
        MakeDirectory(directory);
        return directory;
    }

    private static Stream? OpenFile(string path)
    {
        try { return File.Open(path, FileMode.Create, FileAccess.Write, FileShare.Read); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
