using HCDE.Playsim;

namespace HCDE.Client;

/// <summary>Canvas sizing and framebuffer startup from v_video.cpp.</summary>
public sealed class VmVideoMode1456Slice(VmVideoMode1456Slice.Host host)
{
    public readonly record struct Size(int Width, int Height);
    public readonly record struct Scale(int Factor, int Width, int Height);
    public sealed record ModeSize(Size Display, Scale Menu, Scale Alternate);

    public sealed class CacheInfo
    {
        public int DataLineSize { get; set; }
        public int AssumedLineSize { get; init; } = 64;
    }

    public sealed class Canvas
    {
        private readonly CacheInfo cache;

        public Canvas(int width, int height, bool bgra, CacheInfo cache)
        {
            this.cache = cache;
            Bgra = bgra;
            Resize(width, height);
        }

        public int Width { get; private set; }
        public int Height { get; private set; }
        public int Pitch { get; private set; }
        public bool Bgra { get; }
        public byte[] Pixels { get; private set; } = [];

        public void Resize(int width, int height, bool optimizePitch = true)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(width);
            ArgumentOutOfRangeException.ThrowIfNegative(height);
            var pitch = width;
            if (width > 640 && optimizePitch)
            {
                if (cache.DataLineSize == 0) cache.DataLineSize = cache.AssumedLineSize;
                pitch = checked(width + cache.DataLineSize);
            }
            var length = checked(pitch * height * (Bgra ? 4 : 1));
            if (Pixels.Length == length) Array.Clear(Pixels);
            else Pixels = new byte[length];
            Width = width;
            Height = height;
            Pitch = pitch;
        }
    }

    public sealed class VideoError(string message) : Exception(message);

    public interface Framebuffer : IDisposable
    {
        Size Dimensions { get; }
        void InitializeState();
        void SetVSync(bool enabled);
    }

    public interface Host
    {
        int PreferredBackend { get; set; }
        int RenderMode { get; set; }
        bool HasVulkan { get; }
        bool HasSoftwareRenderer { get; }
        bool VSync { get; }
        void Report(string message);
        void GuardClientSubsystem(string name);
        void SetTickerDefault(bool enabled);
        void InitializeGraphics();
        Framebuffer CreateDummyFramebuffer(Size size);
        Framebuffer? CreateFramebuffer();
        void PrepareRenderer(Framebuffer framebuffer);
        void BeginDrawing(Size size);
        void EndDrawing();
        void AdjustConsole();
        void NotifySizeChanged();
        void ResetColors();
        void SetCustomMenuSize(Size size);
    }

    public Framebuffer? Screen { get; private set; }
    public Size DefaultSize { get; private set; } = new(640, 480);
    public ModeSize CurrentSize { get; private set; } = Measure(new(640, 480));
    public bool SizeChangePending { get; private set; }

    public static ModeSize Measure(Size display, Size? framebuffer = null)
    {
        var size = framebuffer ?? display;
        var width = Math.Max(size.Width, 1);
        var height = Math.Max(size.Height, 1);
        var menuFactor = Math.Max(Math.Min(width / 400, height / 240), 1);
        if (menuFactor >= 4) menuFactor--;
        var menu = new Scale(menuFactor, Math.Max(width / menuFactor, 1), Math.Max(height / menuFactor, 1));

        var aspect = (double)width / height;
        if (aspect > 1.7) width = (int)(width * 1.7 / aspect);
        var alternateFactor = width < 1360 ? 1 : width < 1920 ? 2 : Math.Max(1, (int)(width / 640 * 0.7));
        var alternate = new Scale(alternateFactor, Math.Max(display.Width, 1) / alternateFactor,
            Math.Max(display.Height, 1) / alternateFactor);
        return new(display, menu, alternate);
    }

    public void UpdateModeSize(Size display) => CurrentSize = Measure(display, Screen?.Dimensions);

    public void OutputResized(Size display)
    {
        var screen = Screen ?? throw new InvalidOperationException("Video has no framebuffer.");
        UpdateModeSize(display);
        host.BeginDrawing(screen.Dimensions);
        host.EndDrawing();
        SizeChangePending = true;
        host.AdjustConsole();
        host.NotifySizeChanged();
    }

    public void InitializeScreenSize(string? widthArgument, string? heightArgument, Size configured)
    {
        var width = VmVideoScale1251.Atoi(widthArgument);
        var height = VmVideoScale1251.Atoi(heightArgument);
        if (width == 0 && height == 0)
            DefaultSize = configured;
        else
            DefaultSize = new(width == 0 ? height * 8 / 6 : width, height == 0 ? width * 6 / 8 : height);
    }

    public void InitializeScreen() => Screen = host.CreateDummyFramebuffer(DefaultSize);

    public bool SetResolution()
    {
        MigrateRenderer();
        var ready = TryCreate("Framebuffer creation");
        if (!ready && host.HasVulkan && host.PreferredBackend == VmHcdeRendererFallback.BackendVulkan)
        {
            host.Report("Falling back to desktop OpenGL: hardware renderer initialization failed");
            host.PreferredBackend = VmHcdeRendererFallback.ForceDesktopOpenGlFallback(host.PreferredBackend);
            ready = TryCreate("Desktop OpenGL framebuffer creation");
        }
        if (!ready)
        {
            if (host.HasSoftwareRenderer && host.RenderMode != VmHcdeRendererFallback.SoftwareRenderMode)
            {
                host.Report("Falling back to software renderer: hardware renderer unavailable");
                host.RenderMode = VmHcdeRendererFallback.ActivateSoftwareRendererFallback(host.RenderMode);
            }
            ready = TryCreate("Software renderer framebuffer creation");
        }
        if (ready) UpdateModeSize(Screen!.Dimensions);
        return ready;
    }

    private bool TryCreate(string stage)
    {
        Framebuffer? candidate;
        try
        {
            candidate = host.CreateFramebuffer();
        }
        catch (VideoError error)
        {
            host.Report($"{stage} failed: {error.Message}");
            return false;
        }
        if (candidate is null) return false;

        var previous = Screen;
        Screen = candidate;
        var ready = false;
        try
        {
            host.PrepareRenderer(candidate);
            try
            {
                candidate.InitializeState();
                ready = true;
                return true;
            }
            catch (VideoError error)
            {
                host.Report($"{stage} initialization failed: {error.Message}");
                return false;
            }
        }
        finally
        {
            if (!ready)
            {
                Screen = previous;
                candidate.Dispose();
            }
            else if (!ReferenceEquals(previous, candidate))
            {
                previous?.Dispose();
            }
        }
    }

    public void Initialize(bool developerMode)
    {
        MigrateRenderer();
        host.GuardClientSubsystem("video renderer");
        var previous = Screen;
        Screen = null;
        previous?.Dispose();
        host.SetTickerDefault(developerMode);
        host.InitializeGraphics();
        if (!SetResolution())
            throw new VideoError("Failed to initialize video (Vulkan, OpenGL, and software fallback all failed).");

        var screen = Screen!;
        var size = screen.Dimensions;
        host.Report($"Resolution: {size.Width} x {size.Height}");
        host.SetCustomMenuSize(size);
        screen.SetVSync(host.VSync);
        host.ResetColors();
        host.AdjustConsole();
        SizeChangePending = true;
    }

    private void MigrateRenderer()
    {
        var preferred = host.PreferredBackend;
        var migrated = VmHcdeRendererFallback.MigratePreferBackend(preferred);
        if (preferred == VmHcdeRendererFallback.LegacyOpenGlEsBackend)
            host.Report("Migrating vid_preferbackend from OpenGL ES (2) to Vulkan (1).");
        if (migrated != preferred) host.PreferredBackend = migrated;
    }
}
