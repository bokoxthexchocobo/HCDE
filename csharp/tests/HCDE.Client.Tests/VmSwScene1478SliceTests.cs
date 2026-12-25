using System.Runtime.InteropServices;
using Scene = HCDE.Client.VmSwScene1478Slice;

namespace HCDE.Client.Tests;

public class VmSwScene1478SliceTests
{
    [Fact]
    public void ScreenRenderClearsBgraPaddingAndCopiesOnlyVisiblePixels()
    {
        var host = new RecordingHost { ClearBuffer = true, SceneThreadSetting = 2 };
        var scene = new Scene(host);
        scene.SetClearColor(42);
        var bytes = new byte[24];
        var target = new Scene.Canvas(bytes, 2, 2, 3, true);
        var output = Enumerable.Repeat((byte)0xee, 32).ToArray();
        scene.RenderView(host.Actor, host.Actor, target, output, 4);
        Assert.All(MemoryMarshal.Cast<byte, uint>(bytes).ToArray(), pixel => Assert.Equal(0xff123456u, pixel));
        Assert.Equal(new uint[] { 0xff123456, 0xff123456, 0xeeeeeeee, 0xeeeeeeee,
            0xff123456, 0xff123456, 0xeeeeeeee, 0xeeeeeeee }, MemoryMarshal.Cast<byte, uint>(output).ToArray());
        Assert.Equal(new[] { (0, 0, 3), (1, 3, 7) }, host.Slices);
        Assert.Equal(new[] { "publish:1", "wake", "main", "wait:5", "range:0:7", "sprites" },
            host.Calls.TakeLast(6));
        Assert.Equal(Scene.MaybeInvisible, host.FlagsWhileRendering);
        Assert.Equal(0u, host.Actor.RenderFlags);
        Assert.Equal("original", host.View.Data);
        Assert.Equal(3, host.SelectedColormap);
    }

    [Fact]
    public void ScreenRenderSkipsCopyWhenBufferViewsShareTheSameStart()
    {
        var host = new RecordingHost { Multithreaded = false };
        var bytes = new byte[8];
        var target = new Scene.Canvas(bytes, 2, 2, 4, false);
        new Scene(host).RenderView(host.Actor, host.Actor, target, bytes.AsMemory(0, 2), 4);
        Assert.Contains("sprites", host.Calls);
    }

    [Fact]
    public void CanvasRenderRestoresViewportAndFlagsIfAWorkerTimesOut()
    {
        var host = new RecordingHost { SceneThreadSetting = 2, WorkersFinish = false, SpecialBlend = true };
        var scene = new Scene(host);
        var saved = (host.Target, host.ViewWindow, host.View);
        var canvas = new Scene.Canvas(new byte[16], 4, 4, 4, false);
        Assert.Throws<TimeoutException>(() => scene.RenderViewToCanvas(host.Actor, canvas, 2, 3, 4, 4, true));

        Assert.Equal(saved, (host.Target, host.ViewWindow, host.View));
        Assert.False(host.RenderingToCanvas);
        Assert.True(host.DontMapLines);
        Assert.Equal(0u, host.Actor.RenderFlags);
        Assert.Equal(0, host.SelectedColormap);
        Assert.Equal((2, 3, 4, 4, true), host.WindowWhileRendering);
        Assert.DoesNotContain("sprites", host.Calls);
    }

    [Fact]
    public void SoftwareThreadDisableUsesOneSliceAndSkipsWorkerWait()
    {
        var host = new RecordingHost { Multithreaded = false, SceneThreadSetting = 4 };
        var scene = new Scene(host);
        scene.RenderThreadSlices();
        scene.RenderThreadSlices();
        scene.Deinitialize();
        Assert.Equal(new[] { (0, 0, 7), (0, 0, 7) }, host.Slices);
        Assert.Equal(new[] { "publish:1", "main", "range:0:7", "publish:2", "main", "range:0:7",
            "deinit-translucent", "cleanup-clip" }, host.Calls);
    }

    private sealed class RecordingHost : Scene.Host
    {
        public RecordingHost()
        {
            View = new(Actor, false, "original");
            var palette = new uint[256];
            palette[42] = 0x00123456;
            Palette = palette;
        }

        public Scene.Actor Actor { get; } = new(new object());
        public Scene.Viewpoint View { get; set; }
        public Scene.Window ViewWindow { get; set; } = new(0, 0, 7, 2, 1.6f, false);
        public Scene.Canvas Target { get; set; } = new(new byte[2], 1, 2, 1, false);
        public bool RenderingToCanvas { get; set; }
        public bool DontMapLines { get; set; }
        public bool ClearBuffer { get; init; }
        public bool DebugDraw => false;
        public int ScreenWidth => 7;
        public int ScreenHeight => 2;
        public ReadOnlyMemory<uint> Palette { get; }
        public int HardwareThreads => 8;
        public int SceneThreadSetting { get; init; } = 1;
        public bool Multithreaded { get; init; } = true;
        public int WorkerCount { get; private set; } = 1;
        public int OldBlend => 3;
        public int SelectedColormap { get; private set; }
        public bool SpecialBlend { get; init; }
        public bool WorkersFinish { get; init; } = true;
        public uint FlagsWhileRendering { get; private set; }
        public (int X, int Y, int Width, int Height, bool Active) WindowWhileRendering { get; private set; }
        public List<(int Worker, int Start, int End)> Slices { get; } = [];
        public List<string> Calls { get; } = [];
        public bool IsSpecialBlend(int blend) => SpecialBlend;
        public float ActiveRatio(int width, int height) => 1.6f;
        public void ExecuteSetViewSize() { }
        public void SetViewport(object level, int width, int height, float ratio) { }
        public void ResetSceneTimers() { }
        public void SetupFrame(Scene.Actor actor) { }
        public void SelectNormalColormap(int index) => SelectedColormap = index;
        public void SetCameraLight(Scene.Actor actor) { }
        public void SetupFreelook() { }
        public void UpdateFuzzPosition() { }
        public void RenderPlayerSprites()
        {
            Assert.Equal("original", View.Data);
            Calls.Add("sprites");
        }
        public void ResizeWorkers(int count) => WorkerCount = count;
        public void PrepareSlice(int workerIndex, int x1, int x2) => Slices.Add((workerIndex, x1, x2));
        public void PublishSlices(int runId) => Calls.Add($"publish:{runId}");
        public void WakeWorkers() => Calls.Add("wake");
        public void RenderMainSlice()
        {
            FlagsWhileRendering = Actor.RenderFlags;
            WindowWhileRendering = (ViewWindow.X, ViewWindow.Y, ViewWindow.Width, ViewWindow.Height, ViewWindow.Active);
            View = View with { Data = "mirror" };
            Calls.Add("main");
        }
        public bool WaitForWorkers(TimeSpan timeout)
        {
            Calls.Add($"wait:{timeout.TotalSeconds}");
            return WorkersFinish;
        }
        public void SetMainSliceRange(int x1, int x2) => Calls.Add($"range:{x1}:{x2}");
        public void SetCanvasWindow(int blocks, int width, int height, int statusBarHeight) =>
            ViewWindow = ViewWindow with { Width = width, Height = height };
        public void DeinitTranslucentPass() => Calls.Add("deinit-translucent");
        public void Cleanup3DClip() => Calls.Add("cleanup-clip");
    }
}
