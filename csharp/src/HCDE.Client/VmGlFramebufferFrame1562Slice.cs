using Buffers = HCDE.Client.VmGlRenderBuffers1558Slice;
using Screenshot = HCDE.Client.VmMiscHost1399Slice.ScreenshotBuffer;
using Viewport = HCDE.Client.VmHardwarePostprocessBloom1554Slice.Viewport;

namespace HCDE.Client;

/// <summary>Coordinates framebuffer capture, renderer resources, and per-frame OpenGL operations.</summary>
public sealed class VmGlFramebufferFrame1562Slice(VmGlFramebufferLifecycle1561Slice lifecycle,
    VmGlFramebufferFrame1562Slice.Target screen, VmGlFramebufferFrame1562Slice.Target save, VmGlFramebufferFrame1562Slice.Host host)
{
    public sealed record Target(Buffers Buffers, VmGlPostprocess1560Slice PostProcess);
    public readonly record struct ShadowUpdate(int Quality, int NodesCount, int LightRows,
        object LightList, object Nodes, object Lines);
    public readonly record struct MaterialLayer(HardwareTexture Texture, object Source, int ScaleFlags);
    public enum BufferKind { Vertex, Index, Data }

    public interface Material
    {
        bool SoftwareCanvas { get; }
        int LayerCount { get; }
        MaterialLayer GetLayer(int index, int translation);
    }

    public interface HardwareTexture : IDisposable
    {
        bool BindOrCreate(object source, int unit, int translation, int scaleFlags);
    }

    public interface WipeTexture : IDisposable
    {
        void Allocate(string label, int width, int height);
        void Bind(int unit, bool linear);
    }

    public interface Host
    {
        bool RendererAvailable { get; }
        Viewport SceneViewport { get; }
        Viewport ScreenViewport { get; }
        Viewport OutputLetterbox { get; }
        bool HdrActive { get; }
        bool Fullscreen { get; }
        bool HardwareRenderer { get; }
        bool AllowShaderStorage { get; }
        int PassDrawBufferCount { get; }
        int ActiveTextureUnit { get; }
        object RenderState { get; }
        HardwareTexture CreateHardwareTexture(int channels);
        IDisposable CreateBuffer(BufferKind kind, int binding, bool storage);
        void UnbindHardwareTextures();
        void ClearLastMaterial();
        void BlurScene(float amount);
        int CreateTextureArray();
        void ActivateTexture(int unit);
        void BindTextureArray(int handle);
        void UploadLightmapRgb16f(int size, int layers, ReadOnlySpan<ushort> halfFloats);
        void SetTextureArrayLinearFilter();
        void GenerateTextureArrayMipmap();
        void ClearTonemapPalette();
        void EnableDrawBuffers(int count);
        void AmbientOccludeScene(float projectionY);
        void SetViewport(Viewport viewport);
        void ApplyRenderState();
        ShadowUpdate? PerformShadowUpdate();
        void FinishShadowUpdate();
        void PushGroup(string name);
        void PopGroup();
        IDisposable SavePostProcessState();
        void BindShadowBuffer(object buffer);
        void BindShadowShader();
        void UploadAndBindShadowUniforms(float quality, int nodesCount);
        void RenderScreenQuad();
        void Finish();
        void ClearViewpoints();
        void BeginRendererFrame();
        void SetPackAlignment(int alignment);
        void ReadPixelsRgb(Viewport viewport, Span<byte> destination);
        void Draw2D();
        void PostProcessScene(int fixedColormap, float flash, Action? afterBloom);
        bool CompileNextShader();
        void Flush();
        WipeTexture CreateWipeTexture();
        void CopyFramebufferToBoundTexture2D(Viewport source);
    }

    private const ulong ShaderStorageBuffer = 4;
    private const int LightmapUnit = 17;
    private const int ShadowUnit = 16;
    private int _lightmapId;
    private Target Active => Saving ? save : screen;
    public object RenderState => host.RenderState;
    public bool Saving { get; private set; }

    public HardwareTexture CreateHardwareTexture(int channels) => host.CreateHardwareTexture(channels);
    public IDisposable CreateVertexBuffer() => host.CreateBuffer(BufferKind.Vertex, 0, false);
    public IDisposable CreateIndexBuffer() => host.CreateBuffer(BufferKind.Index, 0, false);
    public IDisposable CreateDataBuffer(int binding, bool storage, bool needsResize) => host.CreateBuffer(BufferKind.Data, binding, storage);
    public void BlurScene(float amount) => host.BlurScene(amount);

    public void PrecacheMaterial(Material material, int translation)
    {
        if (material.SoftwareCanvas)
            return;
        try
        {
            MaterialLayer primary = material.GetLayer(0, translation);
            if (primary.Texture.BindOrCreate(primary.Source, 0, translation, primary.ScaleFlags))
            {
                for (int index = 1; index < material.LayerCount; index++)
                {
                    MaterialLayer layer = material.GetLayer(index, 0);
                    layer.Texture.BindOrCreate(layer.Source, index, 0, layer.ScaleFlags);
                }
            }
        }
        finally
        {
            host.UnbindHardwareTextures();
            host.ClearLastMaterial();
        }
    }

    public void InitLightmap(int size, int layers, ref ushort[] data)
    {
        if (data.Length == 0)
            return;
        int active = host.ActiveTextureUnit;
        host.ActivateTexture(LightmapUnit);
        try
        {
            if (_lightmapId == 0)
                _lightmapId = host.CreateTextureArray();
            host.BindTextureArray(_lightmapId);
            host.UploadLightmapRgb16f(size, layers, data);
            host.SetTextureArrayLinearFilter();
            host.GenerateTextureArrayMipmap();
        }
        finally
        {
            host.ActivateTexture(active);
        }
        data = [];
    }

    public void UpdatePalette()
    {
        if (host.RendererAvailable)
            host.ClearTonemapPalette();
    }

    public void AmbientOccludeScene(float projectionY)
    {
        host.EnableDrawBuffers(1);
        try
        {
            host.AmbientOccludeScene(projectionY);
        }
        finally
        {
            host.SetViewport(host.SceneViewport);
            Active.Buffers.BindSceneFramebuffer(sceneData: true);
            host.EnableDrawBuffers(host.PassDrawBufferCount);
            host.ApplyRenderState();
        }
    }

    public void FirstEye() => Active.PostProcess.CurrentEye = 0;
    public void NextEye(int eyeCount) => Active.PostProcess.NextEye(eyeCount);
    public void SetSceneRenderTarget(bool useSsao) => Active.Buffers.BindSceneFramebuffer(useSsao);

    public void UpdateShadowMap()
    {
        if (host.PerformShadowUpdate() is not ShadowUpdate update)
            return;
        host.PushGroup("ShadowMap");
        IDisposable? saved = null;
        try
        {
            try
            {
                saved = host.SavePostProcessState();
                host.BindShadowBuffer(update.LightList);
                host.BindShadowBuffer(update.Nodes);
                host.BindShadowBuffer(update.Lines);
                Active.Buffers.BindShadowMapFramebuffer(update.Quality);
                host.BindShadowShader();
                host.UploadAndBindShadowUniforms(update.Quality, update.NodesCount);
                host.SetViewport(new Viewport(0, 0, update.Quality, update.LightRows));
                try
                {
                    host.RenderScreenQuad();
                }
                finally
                {
                    host.SetViewport(host.ScreenViewport);
                }
                Active.Buffers.BindShadowMapTexture(ShadowUnit, update.Quality);
            }
            finally
            {
                host.PopGroup();
            }
            host.FinishShadowUpdate();
        }
        finally
        {
            saved?.Dispose();
        }
    }

    public void WaitForCommands(bool finish) => host.Finish();

    public void SetSaveBuffers(bool enabled)
    {
        if (host.RendererAvailable)
            Saving = enabled;
    }

    public void BeginFrame()
    {
        lifecycle.SetViewportRects(null);
        host.ClearViewpoints();
        if (host.RendererAvailable)
            host.BeginRendererFrame();
    }

    public Screenshot GetScreenshotBuffer(int width, int height)
    {
        Viewport source = host.OutputLetterbox;
        if (source.Width <= 0 || source.Height <= 0 || width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Screenshot dimensions must be positive.");

        var pixels = new byte[checked(source.Width * source.Height * 3)];
        host.SetPackAlignment(1);
        try
        {
            host.ReadPixelsRgb(source, pixels);
        }
        finally
        {
            host.SetPackAlignment(4);
        }
        int pitch = checked(width * 3);
        var screenshot = new byte[checked(pitch * height)];
        float reciprocalWidth = 1f / width;
        float reciprocalHeight = 1f / height;
        for (int y = 0; y < height; y++)
        {
            int sy = (int)((y + 0.5f) * reciprocalHeight * source.Height);
            for (int x = 0; x < width; x++)
            {
                int sx = (int)((x + 0.5f) * reciprocalWidth * source.Width);
                int input = (sx + sy * source.Width) * 3;
                int output = (x + (height - y - 1) * width) * 3;
                pixels.AsSpan(input, 3).CopyTo(screenshot.AsSpan(output, 3));
            }
        }
        return new Screenshot(screenshot, width, height, pitch, VmScreenshot1394Slice.PixelFormat.Rgb,
            Gamma: host.HdrActive && host.Fullscreen ? 2.2f : 1);
    }

    public void Draw2D()
    {
        if (!host.RendererAvailable)
            return;
        Active.Buffers.BindCurrentFramebuffer();
        host.Draw2D();
    }

    public void PostProcessScene(bool softwareScene, int fixedColormap, float flash, Action? afterBloomDrawEndScene2D)
    {
        if (!softwareScene)
            Active.Buffers.BlitSceneToTexture();
        host.PostProcessScene(fixedColormap, flash, afterBloomDrawEndScene2D);
    }

    public bool CompileNextShader() => host.CompileNextShader();

    public bool SupportsHardwareShadowmaps()
    {
        ulong flags = lifecycle.Driver?.Flags ?? 0;
        return host.AllowShaderStorage && (flags == 0 ? host.HardwareRenderer : (flags & ShaderStorageBuffer) != 0);
    }

    public WipeTexture WipeStartScreen() => CaptureWipe("WipeStartScreen");

    public WipeTexture WipeEndScreen()
    {
        host.Flush();
        return CaptureWipe("WipeEndScreen");
    }

    private WipeTexture CaptureWipe(string label)
    {
        Viewport viewport = host.ScreenViewport;
        WipeTexture texture = host.CreateWipeTexture();
        try
        {
            texture.Allocate(label, viewport.Width, viewport.Height);
            host.Finish();
            texture.Bind(0, linear: false);
            Active.Buffers.BindCurrentFramebuffer();
            host.CopyFramebufferToBoundTexture2D(viewport);
            return texture;
        }
        catch
        {
            texture.Dispose();
            throw;
        }
    }
}
