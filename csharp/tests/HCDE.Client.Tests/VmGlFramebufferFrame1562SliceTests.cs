using static HCDE.Client.VmGlFramebufferFrame1562Slice;
using Viewport = HCDE.Client.VmHardwarePostprocessBloom1554Slice.Viewport;

namespace HCDE.Client.Tests;

public class VmGlFramebufferFrame1562SliceTests
{
    [Fact]
    public void ScreenshotReadsLetterboxScalesAtPixelCentersAndFlipsRows()
    {
        using var setup = new Setup();
        var image = setup.Frame.GetScreenshotBuffer(4, 2);
        Assert.Equal(new byte[] { 3, 0, 0, 3, 0, 0, 4, 0, 0, 4, 0, 0,
            1, 0, 0, 1, 0, 0, 2, 0, 0, 2, 0, 0 }, image.Pixels.ToArray());
        Assert.Equal(12, image.Pitch);
        Assert.Equal(VmScreenshot1394Slice.PixelFormat.Rgb, image.Format);
        Assert.Equal(2.2f, image.Gamma);
        Assert.Equal(new[] { "pack:1", "read:2,3,2,2", "pack:4" }, setup.Host.Events);
    }

    [Fact]
    public void ShadowUpdateBindsStorageAndRestoresViewportBeforePublishing()
    {
        using var setup = new Setup();
        setup.Frame.UpdateShadowMap();
        Assert.Equal(new[] { "shadow-update" }, setup.Host.Events);
        setup.Host.Events.Clear();
        setup.Host.NextShadow = new ShadowUpdate(512, 11, 7, "lights", "nodes", "lines");
        setup.Frame.UpdateShadowMap();
        Assert.Equal(new[] { "shadow-update", "push:ShadowMap", "save-pp", "bind:lights", "bind:nodes", "bind:lines",
            "shadow-shader", "shadow-uniforms:512:11", "viewport:512x7", "quad", "viewport:80x60", "pop",
            "shadow-finish", "restore-pp" }, setup.Host.Events);
        Assert.Equal(16, setup.Driver.ActiveTextureUnit);
        Assert.True(setup.Frame.SupportsHardwareShadowmaps());
    }

    [Fact]
    public void MaterialPrecacheAndLightmapUploadUseNativeUnitAndCleanup()
    {
        using var setup = new Setup();
        var host = setup.Host;
        var material = new TestMaterial(host, create: true);
        setup.Frame.PrecacheMaterial(material, 13);
        Assert.Equal(new[] { "material:0:13", "texture:0:13:1", "material:1:0", "texture:1:0:2", "unbind", "clear-material" }, host.Events);
        host.Events.Clear();
        setup.Frame.PrecacheMaterial(new TestMaterial(host, create: false), 6);
        Assert.Equal(new[] { "material:0:6", "texture:0:6:1", "unbind", "clear-material" }, host.Events);
        host.Events.Clear();
        ushort[] data = [1, 2, 3];
        setup.Frame.InitLightmap(1, 1, ref data);
        Assert.Empty(data);
        Assert.Equal(new[] { "active:17", "array-create", "array-bind:14", "lightmap:1:1:3", "linear", "mipmap", "active:2" }, host.Events);
        host.Events.Clear();
        data = [4, 5, 6];
        setup.Frame.InitLightmap(1, 1, ref data);
        Assert.DoesNotContain("array-create", host.Events);
    }

    [Fact]
    public void WipeEndFlushesAndSaveBufferSwitchKeepsSceneTargetsDistinct()
    {
        using var setup = new Setup();
        setup.Frame.SetSaveBuffers(true);
        Assert.True(setup.Frame.Saving);
        setup.Frame.SetSceneRenderTarget(true);
        Assert.Equal(setup.Save.Buffers.SceneDataFramebuffer.Id, setup.Driver.BoundFramebuffer);
        setup.Frame.SetSaveBuffers(false);
        setup.Frame.SetSceneRenderTarget(false);
        Assert.Equal(setup.Screen.Buffers.SceneFramebuffer.Id, setup.Driver.BoundFramebuffer);
        setup.Frame.AmbientOccludeScene(2);
        Assert.Equal(new[] { "draw-buffers:1", "ambient:2", "viewport:80x60", "draw-buffers:3", "apply" }, setup.Host.Events);
        Assert.Equal(setup.Screen.Buffers.SceneDataFramebuffer.Id, setup.Driver.BoundFramebuffer);
        setup.Host.Events.Clear();
        using var start = setup.Frame.WipeStartScreen();
        using var end = setup.Frame.WipeEndScreen();
        Assert.Equal(new[] { "wipe:WipeStartScreen:80x60", "finish", "wipe-bind:0:False", "wipe-copy:1,2,80,60",
            "flush", "wipe:WipeEndScreen:80x60", "finish", "wipe-bind:0:False", "wipe-copy:1,2,80,60" }, setup.Host.Events);
        Assert.Equal(setup.Screen.Buffers.PipelineFramebuffers[0].Id, setup.Driver.BoundFramebuffer);
    }

    private sealed class Setup : IDisposable
    {
        private readonly VmGlFramebufferLifecycle1561Slice _lifecycle;
        public VmGlPostprocess1560SliceTests.Recorder Driver { get; } = new();
        public Recorder Host { get; } = new();
        public Target Screen { get; }
        public Target Save { get; }
        public VmGlFramebufferFrame1562Slice Frame { get; }

        public Setup()
        {
            _lifecycle = new VmGlFramebufferLifecycle1561Slice(new VmGlFramebufferLifecycle1561SliceTests.Recorder(), new(), false);
            Screen = MakeTarget();
            Save = MakeTarget();
            Frame = new VmGlFramebufferFrame1562Slice(_lifecycle, Screen, Save, Host);
        }

        private Target MakeTarget()
        {
            var buffers = new VmGlRenderBuffers1558Slice(Driver);
            buffers.Setup(80, 60, 80, 60, 1, false);
            return new Target(buffers, new VmGlPostprocess1560Slice(buffers, Driver));
        }

        public void Dispose()
        {
            Screen.PostProcess.Dispose();
            Save.PostProcess.Dispose();
            Screen.Buffers.Dispose();
            Save.Buffers.Dispose();
            _lifecycle.Dispose();
        }
    }

    private sealed class Recorder : Host
    {
        public List<string> Events { get; } = [];
        public ShadowUpdate? NextShadow { get; set; }
        public bool RendererAvailable => true;
        public Viewport SceneViewport => new(1, 2, 80, 60);
        public Viewport ScreenViewport => SceneViewport;
        public Viewport OutputLetterbox => new(2, 3, 2, 2);
        public bool HdrActive => true;
        public bool Fullscreen => true;
        public bool HardwareRenderer => true;
        public bool AllowShaderStorage => true;
        public int PassDrawBufferCount => 3;
        public int ActiveTextureUnit { get; private set; } = 2;
        public object RenderState => this;
        public HardwareTexture CreateHardwareTexture(int channels) => new TestTexture(this, true);
        public IDisposable CreateBuffer(BufferKind kind, int binding, bool storage) => new Marker(Events, "buffer-dispose");
        public void UnbindHardwareTextures() => Events.Add("unbind");
        public void ClearLastMaterial() => Events.Add("clear-material");
        public void BlurScene(float amount) { }
        public int CreateTextureArray()
        {
            Events.Add("array-create");
            return 14;
        }
        public void ActivateTexture(int unit)
        {
            Events.Add($"active:{unit}");
            ActiveTextureUnit = unit;
        }
        public void BindTextureArray(int handle) => Events.Add($"array-bind:{handle}");
        public void UploadLightmapRgb16f(int size, int layers, ReadOnlySpan<ushort> halfFloats) =>
            Events.Add($"lightmap:{size}:{layers}:{halfFloats.Length}");
        public void SetTextureArrayLinearFilter() => Events.Add("linear");
        public void GenerateTextureArrayMipmap() => Events.Add("mipmap");
        public void ClearTonemapPalette() { }
        public void EnableDrawBuffers(int count) => Events.Add($"draw-buffers:{count}");
        public void AmbientOccludeScene(float projectionY) => Events.Add($"ambient:{projectionY}");
        public void SetViewport(Viewport viewport) => Events.Add($"viewport:{viewport.Width}x{viewport.Height}");
        public void ApplyRenderState() => Events.Add("apply");
        public ShadowUpdate? PerformShadowUpdate()
        {
            Events.Add("shadow-update");
            return NextShadow;
        }
        public void FinishShadowUpdate() => Events.Add("shadow-finish");
        public void PushGroup(string name) => Events.Add($"push:{name}");
        public void PopGroup() => Events.Add("pop");
        public IDisposable SavePostProcessState()
        {
            Events.Add("save-pp");
            return new Marker(Events, "restore-pp");
        }
        public void BindShadowBuffer(object buffer) => Events.Add($"bind:{buffer}");
        public void BindShadowShader() => Events.Add("shadow-shader");
        public void UploadAndBindShadowUniforms(float quality, int nodesCount) => Events.Add($"shadow-uniforms:{quality}:{nodesCount}");
        public void RenderScreenQuad() => Events.Add("quad");
        public void Finish() => Events.Add("finish");
        public void ClearViewpoints() { }
        public void BeginRendererFrame() { }
        public void SetPackAlignment(int alignment) => Events.Add($"pack:{alignment}");
        public void ReadPixelsRgb(Viewport viewport, Span<byte> destination)
        {
            Events.Add($"read:{viewport.Left},{viewport.Top},{viewport.Width},{viewport.Height}");
            new byte[] { 1, 0, 0, 2, 0, 0, 3, 0, 0, 4, 0, 0 }.CopyTo(destination);
        }
        public void Draw2D() { }
        public void PostProcessScene(int fixedColormap, float flash, Action? afterBloom) => afterBloom?.Invoke();
        public bool CompileNextShader() => false;
        public void Flush() => Events.Add("flush");
        public WipeTexture CreateWipeTexture() => new TestWipe(this);
        public void CopyFramebufferToBoundTexture2D(Viewport source) =>
            Events.Add($"wipe-copy:{source.Left},{source.Top},{source.Width},{source.Height}");
    }

    private sealed class Marker(List<string> events, string value) : IDisposable
    {
        public void Dispose() => events.Add(value);
    }
    private sealed class TestMaterial(Recorder host, bool create) : Material
    {
        public bool SoftwareCanvas => false;
        public int LayerCount => 2;
        public MaterialLayer GetLayer(int index, int translation)
        {
            host.Events.Add($"material:{index}:{translation}");
            return new MaterialLayer(new TestTexture(host, create), this, index + 1);
        }
    }
    private sealed class TestTexture(Recorder host, bool create) : HardwareTexture
    {
        public bool BindOrCreate(object source, int unit, int translation, int scaleFlags)
        {
            host.Events.Add($"texture:{unit}:{translation}:{scaleFlags}");
            return create;
        }
        public void Dispose() { }
    }
    private sealed class TestWipe(Recorder host) : WipeTexture
    {
        public void Allocate(string label, int width, int height) => host.Events.Add($"wipe:{label}:{width}x{height}");
        public void Bind(int unit, bool linear) => host.Events.Add($"wipe-bind:{unit}:{linear}");
        public void Dispose() { }
    }
}
