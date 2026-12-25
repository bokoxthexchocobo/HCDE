using System.Numerics;
using static HCDE.Client.VmGlFramebufferLifecycle1561Slice;
using Viewport = HCDE.Client.VmHardwarePostprocessBloom1554Slice.Viewport;

namespace HCDE.Client.Tests;

public class VmGlFramebufferLifecycle1561SliceTests
{
    [Fact]
    public void StartupLoadsFunctionsOnceAndInitializesResourcesInOrder()
    {
        var startup = new StartupState();
        var host = new Recorder { PipelineDepth = 8 };
        var framebuffer = new VmGlFramebufferLifecycle1561Slice(host, startup, true);
        Assert.Equal(new[] { "vsync:True", "texture-state", "reset-state" }, host.Events);
        framebuffer.InitializeState();
        Assert.Equal(4, framebuffer.PipelineCount);
        Assert.True(framebuffer.UsesPipeline);
        Assert.Equal("test GPU", framebuffer.DeviceName);
        Assert.Equal(8192, framebuffer.MaxShadowMapTextureSize);
        Assert.Contains("vr-viewport", host.Events);
        Assert.Equal(new[] { "vertices:320x200:4", "buffer:Sky:1", "buffer:Viewpoints:4", "buffer:Lights:4",
            "buffer:Bones:4", "renderer", "initialize:320x200", "bind:Lights", "bind:Bones", "debug-create", "debug-update" },
            host.Events.TakeLast(11));
        Assert.Equal(8, host.Capabilities.Count);
        var next = new Recorder();
        using var other = new VmGlFramebufferLifecycle1561Slice(next, startup, false);
        other.InitializeState();
        Assert.DoesNotContain("load", next.Events);
        Assert.DoesNotContain("startup-log", next.Events);
        Assert.Contains("extensions", next.Events);

        framebuffer.Dispose();
        framebuffer.Dispose();
        Assert.Equal(new[] { "reset-post", "dispose:vertices", "dispose:Sky", "dispose:Viewpoints", "dispose:Lights",
            "dispose:Bones", "reset-shadow", "dispose:renderer" }, host.Events.TakeLast(8));
    }

    [Fact]
    public void CameraTextureForcesFinishAfterSwapAndReadbackDisablesGamma()
    {
        var host = new Recorder { FinishBeforeSwap = true };
        using var framebuffer = new VmGlFramebufferLifecycle1561Slice(host, new(), true);
        framebuffer.InitializeState();
        var canvas = new CameraCanvas(19, 31);
        framebuffer.RenderTextureView(canvas, view => Assert.Equal(new Viewport(0, 0, 32, 32), view));
        Assert.True(canvas.Updated);
        Assert.Equal(1, framebuffer.CameraTextureCount);
        host.Events.Clear();
        framebuffer.Update();
        Assert.Equal(new[] { "reset:TwoD", "reset:Flush3D", "start:Flush3D", "flush", "stop:Flush3D",
            "reset:Finish", "start:Finish", "limit", "swap", "finish", "stop:Finish", "unbind", "last-material", "debug-update",
            "platform-update" }, host.Events);
        Assert.Equal(0, framebuffer.CameraTextureCount);
        host.Events.Clear();
        framebuffer.Swap();
        Assert.True(host.Events.IndexOf("finish") < host.Events.IndexOf("swap"));
        host.Events.Clear();
        var output = new byte[6];
        framebuffer.CopyScreenToBuffer(2, 1, output);
        Assert.Equal(new[] { "copy:2x1:False", "finish", "read:2x1" }, host.Events);
        Assert.Equal((byte)42, output[0]);
    }

    [Fact]
    public void PipelineSwapRotatesVertexBuffersAndVsyncRestoresFramebufferBindings()
    {
        var host = new Recorder { PipelineDepth = 2, FinishBeforeSwap = true };
        using var framebuffer = new VmGlFramebufferLifecycle1561Slice(host, new(), false);
        framebuffer.InitializeState();
        host.Events.Clear();
        framebuffer.Swap();
        Assert.Equal(new[] { "reset:Finish", "start:Finish", "drop-sync", "limit", "swap", "next-buffer", "wait-sync",
            "stop:Finish", "unbind", "last-material", "debug-update" }, host.Events);

        host.Events.Clear();
        framebuffer.SetVSync(true);
        Assert.Equal(new[] { "Draw:0", "Read:0", "vsync:True", "Draw:7", "Read:9" }, host.Events);
        framebuffer.SetTextureFilterMode();
        Assert.Equal("filter", host.Events[^1]);
    }

    [Fact]
    public void FailedCameraRenderClosesOffscreenPassWithoutMarkingTextureUpdated()
    {
        var host = new Recorder();
        using var framebuffer = new VmGlFramebufferLifecycle1561Slice(host, new(), false);
        framebuffer.InitializeState();
        var canvas = new CameraCanvas(20, 20);
        Assert.Throws<InvalidOperationException>(() =>
            framebuffer.RenderTextureView(canvas, _ => throw new InvalidOperationException("Test camera failure")));
        Assert.Equal(new[] { "offscreen-start", "camera-target", "offscreen-end" }, host.Events.TakeLast(3));
        Assert.False(canvas.Updated);
        Assert.Equal(0, framebuffer.CameraTextureCount);
    }

    private sealed class CameraCanvas(int width, int height) : Canvas
    {
        public int Width => width;
        public int Height => height;
        public bool Updated { get; private set; }
        public void SetUpdated(bool updated) => Updated = updated;
    }

    internal sealed class Recorder : Host
    {
        public int Width => 320;
        public int Height => 200;
        public int PipelineDepth { get; init; }
        public int MaxPipelineBuffers => 4;
        public bool FinishBeforeSwap { get; init; }
        public List<string> Events { get; } = [];
        public List<(Capability, bool)> Capabilities { get; } = [];
        public void SetPlatformVSync(bool enabled) => Events.Add($"vsync:{enabled}");
        public void InitHardwareTextureState() => Events.Add("texture-state");
        public void ResetRenderState() => Events.Add("reset-state");
        public bool LoadFunctions()
        {
            Events.Add("load");
            return true;
        }
        public DriverInfo LoadExtensions()
        {
            Events.Add("extensions");
            return new DriverInfo(8, 4.5f, 256, 16384, "test", "test GPU", 8192);
        }
        public void PrintStartupLog() => Events.Add("startup-log");
        public void SetDepthLess() => Events.Add("depth-less");
        public void SetCapability(Capability capability, bool enabled) => Capabilities.Add((capability, enabled));
        public void SetSourceAlphaBlend() => Events.Add("blend");
        public void SetClearColor(Vector4 color) { }
        public void SetClearDepth(double depth) { }
        public void ClearColorAndDepth() => Events.Add("clear");
        public void SetBaseViewportRects(Viewport? bounds) => Events.Add("viewport");
        public void AdjustVrViewport() => Events.Add("vr-viewport");
        public VertexBuffer CreateVertexBuffer(int width, int height, int pipelineCount)
        {
            Events.Add($"vertices:{width}x{height}:{pipelineCount}");
            return new Vertices(this);
        }
        public IDisposable CreateBuffer(BufferKind kind, int pipelineCount)
        {
            Events.Add($"buffer:{kind}:{pipelineCount}");
            return new Buffer(this, kind);
        }
        public Renderer CreateRenderer()
        {
            Events.Add("renderer");
            return new Render(this);
        }
        public void BindBufferBase(IDisposable buffer) => Events.Add($"bind:{((Buffer)buffer).Kind}");
        public void CreateDebug() => Events.Add("debug-create");
        public void UpdateDebug() => Events.Add("debug-update");
        public void ResetTiming(Timing timing) => Events.Add($"reset:{timing}");
        public void StartTiming(Timing timing) => Events.Add($"start:{timing}");
        public void StopTiming(Timing timing) => Events.Add($"stop:{timing}");
        public void UpdatePlatform() => Events.Add("platform-update");
        public void Finish() => Events.Add("finish");
        public void ReadPixelsRgb(int width, int height, Span<byte> destination)
        {
            Events.Add($"read:{width}x{height}");
            destination[0] = 42;
        }
        public int GetTextureDimension(int dimension) => (int)BitOperations.RoundUpToPowerOf2((uint)dimension);
        public void LimitFps() => Events.Add("limit");
        public void SwapBuffers() => Events.Add("swap");
        public void UnbindHardwareTextures() => Events.Add("unbind");
        public void ClearLastMaterial() => Events.Add("last-material");
        public int GetFramebufferBinding(Binding target) => target == Binding.Draw ? 7 : 9;
        public void BindFramebuffer(Binding target, int handle) => Events.Add($"{target}:{handle}");
        public void ResetPostProcessResources() => Events.Add("reset-post");
        public void ResetShadowMap() => Events.Add("reset-shadow");

        private sealed class Vertices(Recorder host) : VertexBuffer
        {
            public void DropSync() => host.Events.Add("drop-sync");
            public void NextPipelineBuffer() => host.Events.Add("next-buffer");
            public void WaitSync() => host.Events.Add("wait-sync");
            public void Dispose() => host.Events.Add("dispose:vertices");
        }
        private sealed class Buffer(Recorder host, BufferKind kind) : IDisposable
        {
            public BufferKind Kind => kind;
            public void Dispose() => host.Events.Add($"dispose:{kind}");
        }
        private sealed class Render(Recorder host) : Renderer
        {
            public bool HasSamplerManager => true;
            public void Initialize(int width, int height) => host.Events.Add($"initialize:{width}x{height}");
            public void Flush() => host.Events.Add("flush");
            public void CopyToBackbuffer(Viewport bounds, bool applyGamma) => host.Events.Add($"copy:{bounds.Width}x{bounds.Height}:{applyGamma}");
            public void StartOffscreen() => host.Events.Add("offscreen-start");
            public void BindToFramebuffer(Canvas canvas) => host.Events.Add("camera-target");
            public void EndOffscreen() => host.Events.Add("offscreen-end");
            public void SetTextureFilterMode() => host.Events.Add("filter");
            public void Dispose() => host.Events.Add("dispose:renderer");
        }
    }
}
