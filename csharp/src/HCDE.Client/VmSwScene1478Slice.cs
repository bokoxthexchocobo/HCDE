using System.Runtime.InteropServices;

namespace HCDE.Client;

/// <summary>Dispatches software screen and canvas views through the renderer's scene workers.</summary>
public sealed class VmSwScene1478Slice(VmSwScene1478Slice.Host host)
{
    public const uint MaybeInvisible = 0x02000000;

    public sealed record Canvas(Memory<byte> Pixels, int Width, int Height, int Pitch, bool Bgra);
    public sealed class Actor(object level)
    {
        public object Level { get; } = level;
        public uint RenderFlags { get; set; }
    }
    public sealed record Viewpoint(Actor Camera, bool ShowViewer, object? Data = null);
    public sealed record Window(int X, int Y, int Width, int Height, float WidescreenRatio, bool Active);

    public interface Host
    {
        Viewpoint View { get; set; }
        Window ViewWindow { get; set; }
        Canvas Target { get; set; }
        bool RenderingToCanvas { get; set; }
        bool DontMapLines { set; }
        bool ClearBuffer { get; }
        bool DebugDraw { get; }
        int ScreenWidth { get; }
        int ScreenHeight { get; }
        ReadOnlyMemory<uint> Palette { get; }
        int HardwareThreads { get; }
        int SceneThreadSetting { get; }
        bool Multithreaded { get; }
        int WorkerCount { get; }
        int OldBlend { get; }
        bool IsSpecialBlend(int blend);
        float ActiveRatio(int width, int height);
        void ExecuteSetViewSize();
        void SetViewport(object level, int width, int height, float ratio);
        void ResetSceneTimers();
        void SetupFrame(Actor actor);
        void SelectNormalColormap(int index);
        void SetCameraLight(Actor actor);
        void SetupFreelook();
        void UpdateFuzzPosition();
        void RenderPlayerSprites();
        void ResizeWorkers(int count);
        void PrepareSlice(int workerIndex, int x1, int x2);
        void PublishSlices(int runId);
        void WakeWorkers();
        void RenderMainSlice();
        bool WaitForWorkers(TimeSpan timeout);
        void SetMainSliceRange(int x1, int x2);
        void SetCanvasWindow(int blocks, int width, int height, int statusBarHeight);
        void DeinitTranslucentPass();
        void Cleanup3DClip();
    }

    private int _clearColor;
    private int _runId;

    public void SetClearColor(int color) => _clearColor = color;

    public void RenderView(Actor player, Actor camera, Canvas target, Memory<byte> videoBuffer, int videoPitch)
    {
        host.Target = target;
        host.RenderingToCanvas = false;
        host.ExecuteSetViewSize();
        var width = host.ScreenWidth;
        var height = host.ScreenHeight;
        host.SetViewport(camera.Level, width, height, host.ActiveRatio(width, height));

        if (host.ClearBuffer || host.DebugDraw)
        {
            var count = checked(target.Pitch * target.Height);
            if (target.Bgra)
            {
                var color = host.Palette.Span[_clearColor] | 0xff000000;
                MemoryMarshal.Cast<byte, uint>(target.Pixels.Span)[..count].Fill(color);
            }
            else
                target.Pixels.Span[..count].Fill((byte)_clearColor);
        }

        RenderActorView(player, renderPlayerSprites: true, dontMapLines: false);

        if (!videoBuffer.Span.Overlaps(target.Pixels.Span, out var offset) || offset != 0)
        {
            var size = target.Bgra ? 4 : 1;
            var rowBytes = checked(target.Width * size);
            var sourceStride = checked(target.Pitch * size);
            var destStride = checked(videoPitch * size);
            for (var row = 0; row < target.Height; row++)
                target.Pixels.Span.Slice(checked(row * sourceStride), rowBytes)
                    .CopyTo(videoBuffer.Span.Slice(checked(row * destStride), rowBytes));
        }
    }

    public void RenderActorView(Actor actor, bool renderPlayerSprites, bool dontMapLines)
    {
        host.ResetSceneTimers();
        host.SetupFrame(actor);
        var blend = host.OldBlend;
        host.SelectNormalColormap(host.IsSpecialBlend(blend) ? 0 : blend);
        host.SetCameraLight(actor);
        host.SetupFreelook();
        host.DontMapLines = dontMapLines;
        host.UpdateFuzzPosition();

        var originalView = host.View;
        var camera = originalView.Camera;
        var savedFlags = camera.RenderFlags;
        if (!originalView.ShowViewer)
            camera.RenderFlags |= MaybeInvisible;
        try
        {
            try { RenderThreadSlices(); }
            finally { host.View = originalView; }
            if (renderPlayerSprites)
                RenderPlayerSprites();
        }
        finally
        {
            camera.RenderFlags = savedFlags;
        }
    }

    public void RenderPlayerSprites() => host.RenderPlayerSprites();

    public void RenderThreadSlices()
    {
        var count = Math.Max(1, host.HardwareThreads);
        var setting = host.SceneThreadSetting;
        if (setting == 0 || !host.Multithreaded)
            count = 1;
        else if (setting != 1)
            count = setting;

        if (count < 1)
            throw new InvalidOperationException("The software scene worker count must be positive.");
        if (count != host.WorkerCount)
            host.ResizeWorkers(count);

        var width = host.ViewWindow.Width;
        for (var index = 0; index < count; index++)
        {
            var start = (int)((long)width * index / count);
            var end = (int)((long)width * (index + 1) / count);
            host.PrepareSlice(index, start, end);
        }
        host.PublishSlices(++_runId);
        if (count > 1)
            host.WakeWorkers();

        host.RenderMainSlice();
        if (count > 1 && !host.WaitForWorkers(TimeSpan.FromSeconds(5)))
            throw new TimeoutException("Software render workers did not finish within five seconds.");

        host.SetMainSliceRange(0, width);
    }

    public void RenderViewToCanvas(Actor actor, Canvas canvas, int x, int y, int width, int height, bool dontMapLines)
    {
        var view = host.View;
        var window = host.ViewWindow;
        var target = host.Target;
        host.Target = canvas;
        host.RenderingToCanvas = true;
        try
        {
            host.SetCanvasWindow(12, width, height, height);
            host.ViewWindow = host.ViewWindow with { X = x, Y = y, Active = true };
            host.SetViewport(actor.Level, width, height, host.ViewWindow.WidescreenRatio);
            RenderActorView(actor, renderPlayerSprites: false, dontMapLines);
        }
        finally
        {
            host.RenderingToCanvas = false;
            host.View = view;
            host.ViewWindow = window;
            host.Target = target;
        }
    }

    public void Deinitialize()
    {
        host.DeinitTranslucentPass();
        host.Cleanup3DClip();
    }
}
