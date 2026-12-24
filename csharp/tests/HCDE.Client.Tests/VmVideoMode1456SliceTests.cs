using Video = HCDE.Client.VmVideoMode1456Slice;

namespace HCDE.Client.Tests;

public class VmVideoMode1456SliceTests
{
    private sealed class Frame(string name, Video.Size size, List<string> events, bool fail = false) : Video.Framebuffer
    {
        public Video.Size Dimensions => size;
        public void InitializeState()
        {
            events.Add($"init {name}");
            if (fail) throw new Video.VideoError("invalid device");
        }
        public void SetVSync(bool enabled) => events.Add($"vsync {enabled}");
        public void Dispose() => events.Add($"dispose {name}");
        public override string ToString() => name;
    }

    private sealed class Host : Video.Host
    {
        public List<string> Events { get; } = [];
        public Queue<Func<Video.Framebuffer?>> Candidates { get; } = [];
        public int PreferredBackend { get; set; } = VmHcdeRendererFallback.BackendVulkan;
        public int RenderMode { get; set; } = VmHcdeRendererFallback.HardwareRenderMode;
        public bool HasVulkan { get; init; } = true;
        public bool HasSoftwareRenderer { get; init; } = true;
        public bool VSync => true;
        public Action<Video.Framebuffer>? BeforeInitialize { get; set; }
        public void Report(string message) => Events.Add(message);
        public void GuardClientSubsystem(string name) => Events.Add($"guard {name}");
        public void SetTickerDefault(bool enabled) => Events.Add($"ticker {enabled}");
        public void InitializeGraphics() => Events.Add("graphics");
        public Video.Framebuffer CreateDummyFramebuffer(Video.Size size) => new Frame("dummy", size, Events);
        public Video.Framebuffer? CreateFramebuffer()
        {
            Events.Add($"create {PreferredBackend}/{RenderMode}");
            return Candidates.Dequeue()();
        }
        public void PrepareRenderer(Video.Framebuffer framebuffer)
        {
            Events.Add($"prepare {framebuffer}");
            BeforeInitialize?.Invoke(framebuffer);
        }
        public void BeginDrawing(Video.Size size) => Events.Add($"begin {size.Width}x{size.Height}");
        public void EndDrawing() => Events.Add("end");
        public void AdjustConsole() => Events.Add("console");
        public void NotifySizeChanged() => Events.Add("size changed");
        public void ResetColors() => Events.Add("reset colors");
        public void SetCustomMenuSize(Video.Size size) => Events.Add($"menu {size.Width}x{size.Height}");
    }

    [Fact]
    public void CanvasResizesWithNativePitchAndClearsReusedStorage()
    {
        var cache = new Video.CacheInfo();
        var canvas = new Video.Canvas(640, 10, true, cache);
        Assert.Equal(640, canvas.Pitch);
        Assert.Equal(0, cache.DataLineSize);
        canvas.Resize(641, 10);
        Assert.Equal(64, cache.DataLineSize);
        Assert.Equal(705, canvas.Pitch);
        Assert.Equal(705 * 10 * 4, canvas.Pixels.Length);
        var pixels = canvas.Pixels;
        pixels[0] = 255;
        canvas.Resize(641, 10);
        Assert.Same(pixels, canvas.Pixels);
        Assert.Equal(0, pixels[0]);
        canvas.Resize(641, 10, optimizePitch: false);
        Assert.Equal(641, canvas.Pitch);
        Assert.Equal(641 * 10 * 4, canvas.Pixels.Length);
    }

    [Fact]
    public void ModeSizeUsesSafeFramebufferDimensionsAndKeepsTheReportedDisplaySize()
    {
        var headless = Video.Measure(new(0, 0));
        Assert.Equal(new Video.Scale(1, 1, 1), headless.Menu);
        Assert.Equal(new Video.Size(0, 0), headless.Display);

        var host = new Host();
        var mode = new Video(host);
        mode.InitializeScreenSize("2560px", "1080", new(640, 480));
        mode.InitializeScreen();
        mode.OutputResized(new(1280, 720));
        Assert.Equal(new Video.Scale(3, 853, 360), mode.CurrentSize.Menu);
        Assert.Equal(new Video.Scale(2, 640, 360), mode.CurrentSize.Alternate);
        Assert.Equal(new Video.Size(1280, 720), mode.CurrentSize.Display);
        Assert.True(mode.SizeChangePending);
        Assert.Equal(new[] { "begin 2560x1080", "end", "console", "size changed" }, host.Events);

        mode.InitializeScreenSize(null, "600", new(640, 480));
        Assert.Equal(new Video.Size(800, 600), mode.DefaultSize);
        mode.InitializeScreenSize("800", null, new(640, 480));
        Assert.Equal(new Video.Size(800, 600), mode.DefaultSize);
        mode.InitializeScreenSize(null, null, new(1234, 567));
        Assert.Equal(new Video.Size(1234, 567), mode.DefaultSize);
    }

    [Fact]
    public void StartupTriesVulkanThenOpenGlThenSoftwareAndConfiguresTheWinningFrame()
    {
        var host = new Host { PreferredBackend = VmHcdeRendererFallback.LegacyOpenGlEsBackend };
        var mode = new Video(host);
        var vk = new Frame("vk", new(1280, 720), host.Events, fail: true);
        var sw = new Frame("sw", new(800, 600), host.Events);
        host.Candidates.Enqueue(() => vk);
        host.Candidates.Enqueue(() => throw new Video.VideoError("no device"));
        host.Candidates.Enqueue(() => sw);
        host.BeforeInitialize = frame => Assert.Same(frame, mode.Screen);
        mode.InitializeScreen();
        mode.Initialize(developerMode: true);

        Assert.Same(sw, mode.Screen);
        Assert.Equal(new Video.Size(800, 600), mode.CurrentSize.Display);
        Assert.Equal(new[]
        {
            "Migrating vid_preferbackend from OpenGL ES (2) to Vulkan (1).", "guard video renderer", "dispose dummy",
            "ticker True", "graphics", "create 1/4", "prepare vk", "init vk",
            "Framebuffer creation initialization failed: invalid device", "dispose vk",
            "Falling back to desktop OpenGL: hardware renderer initialization failed", "create 0/4",
            "Desktop OpenGL framebuffer creation failed: no device", "Falling back to software renderer: hardware renderer unavailable",
            "create 0/1", "prepare sw", "init sw", "Resolution: 800 x 600", "menu 800x600", "vsync True", "reset colors", "console"
        }, host.Events);
    }

    [Fact]
    public void ResolutionReplacementKeepsTheLiveFrameUntilACandidateSucceeds()
    {
        var host = new Host();
        var mode = new Video(host);
        mode.InitializeScreen();
        var previous = mode.Screen;
        host.Candidates.Enqueue(() => new Frame("bad", new(800, 600), host.Events, fail: true));
        host.Candidates.Enqueue(() => null);
        host.Candidates.Enqueue(() => null);
        Assert.False(mode.SetResolution());
        Assert.Same(previous, mode.Screen);
        Assert.Contains("dispose bad", host.Events);
        Assert.DoesNotContain("dispose dummy", host.Events);

        var winner = new Frame("winner", new(800, 600), host.Events);
        host.Candidates.Enqueue(() => winner);
        Assert.True(mode.SetResolution());
        Assert.Same(winner, mode.Screen);
        Assert.Equal(new[] { "init winner", "dispose dummy" }, host.Events.TakeLast(2));
    }

    [Fact]
    public void UnavailableRenderersLeaveStartupWithoutAFramebuffer()
    {
        var host = new Host { HasVulkan = false, HasSoftwareRenderer = false };
        host.Candidates.Enqueue(() => null);
        host.Candidates.Enqueue(() => null);
        var mode = new Video(host);
        Assert.Throws<Video.VideoError>(() => mode.Initialize(false));
        Assert.Null(mode.Screen);
        Assert.Equal(new[] { "guard video renderer", "ticker False", "graphics", "create 1/4", "create 1/4" }, host.Events);
        Assert.False(mode.SizeChangePending);
    }
}
