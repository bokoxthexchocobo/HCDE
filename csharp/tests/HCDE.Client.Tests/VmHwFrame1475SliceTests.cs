using System.Numerics;
using Frame = HCDE.Client.VmHwFrame1475Slice;
using Viewport = HCDE.Client.VmHwViewpoint1474Slice;

namespace HCDE.Client.Tests;

public class VmHwFrame1475SliceTests
{
    [Fact]
    public void PictureAppliesModulationThenBlendAndPassesNegativePitch()
    {
        var host = new RecordingHost { Blend = new(new Vector4(20, 40, 60, 0.5f), 0xffff80ff) };
        var pixels = new byte[] { 100, 100, 100, 50, 20, 10 };
        new Frame(host).WritePicture(Stream.Null, Frame.PixelFormat.Rgb, pixels, 1, 2, 7, true);
        Assert.Equal(new byte[] { 60, 45, 80, 35, 25, 35 }, host.Pixels);
        Assert.Equal((3, -3, 7), (host.Start, host.Pitch, host.BlendSector));
        Assert.Empty(host.Palette);

        host.Blend = new(new Vector4(100, 50, 20, 0.5f), uint.MaxValue);
        new Frame(host).WritePicture(Stream.Null, Frame.PixelFormat.Paletted, new byte[] { 0 }, 1, 1, null, false);
        Assert.Equal(256, host.Palette.Length);
        Assert.Equal(0x00311809u, host.Palette[0]);
        Assert.Equal(new byte[] { 0 }, host.Pixels);
    }

    [Fact]
    public void SaveRenderUsesIsolatedViewAndRestoresTargetsWhenEncodingFails()
    {
        var host = new RecordingHost { FailEncode = true };
        var frame = new Frame(host);
        Assert.Throws<IOException>(() => frame.WriteSavePicture(null, Stream.Null, 2, 1));
        Assert.Equal((true, false, true), host.Draws.Single().Flags);
        Assert.Equal((1.6f, 1.6f), host.Draws.Single().Ratios);
        Assert.Equal(new Viewport.Bounds(0, 0, 2, 1), host.Draws.Single().Bounds);
        Assert.Equal(new[] { "wait", "save:True", "transition", "tonemap", "fakeflats", "reset", "vertex",
            "lights", "bones", "viewpoints", "view", "stencil:False", "softlight", "copy", "png",
            "viewport:False", "save:False" }, host.Calls);
    }

    [Fact]
    public void SaveBuffersAreReleasedEvenIfViewportRestoreFails()
    {
        var host = new RecordingHost { FailViewportRestore = true };
        Assert.Throws<IOException>(() => new Frame(host).WriteSavePicture(null, Stream.Null, 1, 1));
        Assert.Equal("save:False", host.Calls[^1]);
    }

    [Fact]
    public void MainRenderUpdatesTexturesBeforeRestoringInterpolationAndRenderingMainView()
    {
        var host = new RecordingHost { NoInterpolateView = true };
        var frame = new Frame(host);
        Assert.Equal(7, frame.RenderView(host.SaveCamera));
        Assert.Equal(99UL, host.FirstFrame);
        Assert.Equal(0.25, host.TicFraction);
        Assert.Equal(2, host.Draws.Count);
        Assert.Equal((false, false, true), host.Draws[0].Flags);
        Assert.False(host.Draws[0].NoInterpolateView);
        Assert.Equal((1.5f, 1.5f), host.Draws[0].Ratios);
        Assert.Equal((true, true, false), host.Draws[1].Flags);
        Assert.True(host.Draws[1].NoInterpolateView);
        Assert.Equal((1.8f, 1.333333f), host.Draws[1].Ratios);
        Assert.Equal(new[] { "canvas:8x4", "canvas:clear", "canvas:updated" }, host.TestCanvas.Calls);
        Assert.Equal("stop", host.Calls[^1]);
    }

    [Fact]
    public void ShaderTimerResetsForNewShaderOrPrecisionWindowAndSoftwareDrawerIsReused()
    {
        Assert.Equal(49UL, Frame.CheckTimer(0, 50, 0));
        Assert.Equal(99UL, Frame.CheckTimer(50, 100, 50));
        Assert.Equal((1UL << 24) + 49, Frame.CheckTimer(50, (1UL << 24) + 50, 0));
        Assert.Equal(50UL, Frame.CheckTimer(50, 100, 49));
        var host = new RecordingHost { HardwareRenderer = false };
        var frame = new Frame(host);
        Assert.Equal(9, frame.RenderView(null));
        Assert.Equal(9, frame.RenderView(null));
        frame.WriteSavePicture(null, Stream.Null, 1, 1);
        Assert.Single(host.Calls, call => call == "software:create");
        Assert.Contains("software:save", host.Calls);
        Assert.Empty(host.Draws);
    }

    private sealed class RecordingHost : Frame.Host, Frame.SoftwareDrawer
    {
        public RecordingHost() => SaveCamera = new(new([], false, false, false, null, null, null), default, false);
        public bool HardwareRenderer { get; init; } = true;
        public bool NoAmbientOcclusion => false;
        public int? TonemapMode => null;
        public bool CapFps => false;
        public bool NoInterpolate => false;
        public bool NoInterpolateView { get; set; }
        public double TicFraction { get; set; }
        public double TimeFraction => 0.25;
        public ulong FrameTime => 100;
        public ulong FirstFrame { get; set; }
        public ulong GetShaderStartTime(Viewport.Camera camera) => 50;
        public float FieldOfView => 90;
        public float WidescreenRatio => 1.8f;
        public float Gamma => 1;
        public Viewport.Camera SaveCamera { get; }
        public TestCanvas TestCanvas { get; } = new();
        public IReadOnlyList<Frame.Canvas> Canvases => [TestCanvas];
        public IEnumerable<Frame.CameraTexture> UpdatedCameraTextures => [new(SaveCamera, new object(), 3f, 2f, 85)];
        public ReadOnlyMemory<uint> BasePalette { get; } = new uint[256];
        public bool FlipSavePicture => true;
        public bool FailEncode { get; init; }
        public bool FailViewportRestore { get; init; }
        public Frame.ScreenBlend Blend { get; set; } = new(default, uint.MaxValue);
        public List<string> Calls { get; } = [];
        public List<((bool MainView, bool ToScreen, bool Isolated) Flags, (float Ratio, float FovRatio) Ratios,
            Viewport.Bounds? Bounds, bool NoInterpolateView)> Draws { get; } = [];
        public byte[] Pixels { get; private set; } = [];
        public uint[] Palette { get; private set; } = [];
        public int Start { get; private set; }
        public int Pitch { get; private set; }
        public int? BlendSector { get; private set; }

        public void SetVertexBuffer() => Calls.Add("vertex");
        public void ResetVertexBuffer() => Calls.Add("reset");
        public void SetTonemapMode(int mode) => Calls.Add("tonemap");
        public void DisableAmbientOcclusion() => Calls.Add("ao:off");
        public void SetActiveRenderTarget() => Calls.Add("target");
        public Frame.SoftwareDrawer CreateSoftwareDrawer() { Calls.Add("software:create"); return this; }
        int? Frame.SoftwareDrawer.RenderView(Viewport.Camera? camera) { Calls.Add("software:view"); return 9; }
        public void ClearFakeFlats() => Calls.Add("fakeflats");
        public void ResetDynamicLightCounters() => Calls.Add("dynamic");
        public void CheckBenchActive() => Calls.Add("bench");
        public void ResetProfiling() => Calls.Add("profiling");
        public void ClearLights() => Calls.Add("lights");
        public void ClearBones() => Calls.Add("bones");
        public void ClearViewpoints() => Calls.Add("viewpoints");
        public void RenderTextureView(object target, Action<Viewport.Bounds> render) => render(new(0, 0, 8, 4));
        public void SetViewport(Viewport.Bounds? bounds)
        {
            Calls.Add($"viewport:{bounds.HasValue}");
            if (bounds is null && FailViewportRestore)
                throw new IOException("Test viewport failure.");
        }
        public void TransitionScene(bool render) => Calls.Add("transition");
        public int? RenderViewpoint(Viewport.Camera camera, Viewport.Bounds? bounds, float fov, float ratio,
            float fovRatio, bool mainView, bool toScreen, bool isolated)
        {
            Calls.Add("view");
            Draws.Add(((mainView, toScreen, isolated), (ratio, fovRatio), bounds, NoInterpolateView));
            return 7;
        }
        public void StopFrameTimer() => Calls.Add("stop");
        public void WriteSoftwareSavePicture(Viewport.Camera? camera, Stream file, int width, int height) =>
            Calls.Add("software:save");
        public void WaitForCommands(bool finish) => Calls.Add("wait");
        public void UseSaveBuffers(bool enabled) => Calls.Add($"save:{enabled}");
        public void EnableStencil(bool enabled) => Calls.Add($"stencil:{enabled}");
        public void SetNoSoftLightLevel() => Calls.Add("softlight");
        public void CopyScreen(int width, int height, Span<byte> rgb) => Calls.Add("copy");
        public Frame.ScreenBlend CalculateBlend(int? sector) { BlendSector = sector; return Blend; }
        public void WritePng(Stream file, ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> palette, Frame.PixelFormat format,
            int width, int height, int start, int pitch, float gamma)
        {
            Calls.Add("png");
            if (FailEncode)
                throw new IOException("Test encoder failure.");
            Pixels = pixels.ToArray();
            Palette = palette.ToArray();
            Start = start;
            Pitch = pitch;
        }
    }

    private sealed class TestCanvas : Frame.Canvas
    {
        public object Target { get; } = new();
        public int Width => 8;
        public int Height => 4;
        public List<string> Calls { get; } = [];
        public bool NeedsUpdate() => true;
        public void Draw(int width, int height) => Calls.Add($"canvas:{width}x{height}");
        public void Clear() => Calls.Add("canvas:clear");
        public void SetUpdated() => Calls.Add("canvas:updated");
    }
}
