using System.Numerics;
using Viewport = HCDE.Client.VmHardwarePostprocessBloom1554Slice.Viewport;

namespace HCDE.Client;

/// <summary>Initializes an OpenGL framebuffer and coordinates presentation, readbacks, and camera views.</summary>
public sealed class VmGlFramebufferLifecycle1561Slice : IDisposable
{
    public enum Capability { Dither, CullFace, PolygonOffsetFill, PolygonOffsetLine, Blend, DepthClamp, DepthTest, LineSmooth }
    public enum BufferKind { Sky, Viewpoints, Lights, Bones }
    public enum Timing { TwoD, Flush3D, Finish }
    public enum Binding { Draw, Read }
    public sealed record DriverInfo(ulong Flags, float GlslVersion, int UniformBlockAlignment, int MaxUniformBlock,
        string Vendor, string Model, int MaxTextureSize);

    public sealed class StartupState
    {
        internal bool Initialized { get; set; }
    }

    public interface VertexBuffer : IDisposable
    {
        void DropSync();
        void NextPipelineBuffer();
        void WaitSync();
    }

    public interface Canvas
    {
        int Width { get; }
        int Height { get; }
        void SetUpdated(bool updated);
    }

    public interface Renderer : IDisposable
    {
        bool HasSamplerManager { get; }
        void Initialize(int width, int height);
        void Flush();
        void CopyToBackbuffer(Viewport bounds, bool applyGamma);
        void StartOffscreen();
        void BindToFramebuffer(Canvas canvas);
        void EndOffscreen();
        void SetTextureFilterMode();
    }

    public interface Host
    {
        int Width { get; }
        int Height { get; }
        int PipelineDepth { get; }
        int MaxPipelineBuffers { get; }
        bool FinishBeforeSwap { get; }
        void SetPlatformVSync(bool enabled);
        void InitHardwareTextureState();
        void ResetRenderState();
        bool LoadFunctions();
        DriverInfo LoadExtensions();
        void PrintStartupLog();
        void SetDepthLess();
        void SetCapability(Capability capability, bool enabled);
        void SetSourceAlphaBlend();
        void SetClearColor(Vector4 color);
        void SetClearDepth(double depth);
        void ClearColorAndDepth();
        void SetBaseViewportRects(Viewport? bounds);
        void AdjustVrViewport();
        VertexBuffer CreateVertexBuffer(int width, int height, int pipelineCount);
        IDisposable CreateBuffer(BufferKind kind, int pipelineCount);
        Renderer CreateRenderer();
        void BindBufferBase(IDisposable buffer);
        void CreateDebug();
        void UpdateDebug();
        void ResetTiming(Timing timing);
        void StartTiming(Timing timing);
        void StopTiming(Timing timing);
        void UpdatePlatform();
        void Finish();
        void ReadPixelsRgb(int width, int height, Span<byte> destination);
        int GetTextureDimension(int dimension);
        void LimitFps();
        void SwapBuffers();
        void UnbindHardwareTextures();
        void ClearLastMaterial();
        int GetFramebufferBinding(Binding target);
        void BindFramebuffer(Binding target, int handle);
        void ResetPostProcessResources();
        void ResetShadowMap();
    }

    private readonly Host _host;
    private readonly StartupState _startup;
    private VertexBuffer? _vertices;
    private IDisposable? _sky;
    private IDisposable? _viewpoints;
    private IDisposable? _lights;
    private IDisposable? _bones;
    private Renderer? _renderer;
    private bool _disposed;

    public VmGlFramebufferLifecycle1561Slice(Host host, StartupState startup, bool vSync)
    {
        _host = host;
        _startup = startup;
        host.SetPlatformVSync(vSync);
        host.InitHardwareTextureState();
        host.ResetRenderState();
    }

    public DriverInfo? Driver { get; private set; }
    public int PipelineCount { get; private set; }
    public bool UsesPipeline { get; private set; }
    public int CameraTextureCount { get; private set; }
    public string DeviceName => Driver?.Model ?? "";
    public int MaxShadowMapTextureSize => Driver?.MaxTextureSize ?? 0;

    public void InitializeState()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_renderer is not null)
            throw new InvalidOperationException("The framebuffer is already initialized.");
        bool first = !_startup.Initialized;
        if (first && !_host.LoadFunctions())
            throw new InvalidOperationException("Failed to load OpenGL functions.");

        Driver = _host.LoadExtensions();
        PipelineCount = Math.Clamp(_host.PipelineDepth, 1, _host.MaxPipelineBuffers);
        UsesPipeline = _host.PipelineDepth > 0;
        if (first)
        {
            _startup.Initialized = true;
            _host.PrintStartupLog();
        }

        _host.SetDepthLess();
        _host.SetCapability(Capability.Dither, true);
        _host.SetCapability(Capability.CullFace, false);
        _host.SetCapability(Capability.PolygonOffsetFill, false);
        _host.SetCapability(Capability.PolygonOffsetLine, true);
        _host.SetCapability(Capability.Blend, true);
        _host.SetCapability(Capability.DepthClamp, true);
        _host.SetCapability(Capability.DepthTest, false);
        _host.SetCapability(Capability.LineSmooth, false);
        _host.SetSourceAlphaBlend();
        _host.SetClearColor(Vector4.Zero);
        _host.SetClearDepth(1);
        _host.ClearColorAndDepth();
        SetViewportRects(null);

        try
        {
            _vertices = _host.CreateVertexBuffer(_host.Width, _host.Height, PipelineCount);
            _sky = _host.CreateBuffer(BufferKind.Sky, 1);
            _viewpoints = _host.CreateBuffer(BufferKind.Viewpoints, PipelineCount);
            _lights = _host.CreateBuffer(BufferKind.Lights, PipelineCount);
            _bones = _host.CreateBuffer(BufferKind.Bones, PipelineCount);
            _renderer = _host.CreateRenderer();
            _renderer.Initialize(_host.Width, _host.Height);
            _host.BindBufferBase(_lights);
            _host.BindBufferBase(_bones);
            _host.CreateDebug();
            _host.UpdateDebug();
        }
        catch
        {
            ReleaseRenderer();
            throw;
        }
    }

    public void Update()
    {
        _host.ResetTiming(Timing.TwoD);
        _host.ResetTiming(Timing.Flush3D);
        _host.StartTiming(Timing.Flush3D);
        try
        {
            GetRenderer().Flush();
        }
        finally
        {
            _host.StopTiming(Timing.Flush3D);
        }
        Swap();
        _host.UpdatePlatform();
    }

    public void CopyScreenToBuffer(int width, int height, Span<byte> destination)
    {
        GetRenderer().CopyToBackbuffer(new Viewport(0, 0, width, height), applyGamma: false);
        _host.Finish();
        _host.ReadPixelsRgb(width, height, destination);
    }

    public void RenderTextureView(Canvas canvas, Action<Viewport> render)
    {
        Renderer renderer = GetRenderer();
        renderer.StartOffscreen();
        try
        {
            renderer.BindToFramebuffer(canvas);
            render(new Viewport(0, 0, _host.GetTextureDimension(canvas.Width), _host.GetTextureDimension(canvas.Height)));
        }
        finally
        {
            renderer.EndOffscreen();
        }
        canvas.SetUpdated(true);
        CameraTextureCount++;
    }

    public void Swap()
    {
        bool finishBeforeSwap = _host.FinishBeforeSwap && CameraTextureCount == 0;
        _host.ResetTiming(Timing.Finish);
        _host.StartTiming(Timing.Finish);
        try
        {
            if (_host.PipelineDepth < 1)
            {
                if (finishBeforeSwap)
                    _host.Finish();
                _host.LimitFps();
                _host.SwapBuffers();
                if (!finishBeforeSwap)
                    _host.Finish();
            }
            else
            {
                VertexBuffer vertices = _vertices ?? throw new InvalidOperationException("The framebuffer is not initialized.");
                vertices.DropSync();
                _host.LimitFps();
                _host.SwapBuffers();
                vertices.NextPipelineBuffer();
                vertices.WaitSync();
            }
        }
        finally
        {
            _host.StopTiming(Timing.Finish);
        }
        CameraTextureCount = 0;
        _host.UnbindHardwareTextures();
        _host.ClearLastMaterial();
        _host.UpdateDebug();
    }

    public void SetVSync(bool enabled)
    {
        int draw = _host.GetFramebufferBinding(Binding.Draw);
        int read = _host.GetFramebufferBinding(Binding.Read);
        _host.BindFramebuffer(Binding.Draw, 0);
        _host.BindFramebuffer(Binding.Read, 0);
        try
        {
            _host.SetPlatformVSync(enabled);
        }
        finally
        {
            _host.BindFramebuffer(Binding.Draw, draw);
            _host.BindFramebuffer(Binding.Read, read);
        }
    }

    public void SetTextureFilterMode()
    {
        if (_renderer is { HasSamplerManager: true } renderer)
            renderer.SetTextureFilterMode();
    }

    public void SetViewportRects(Viewport? bounds)
    {
        _host.SetBaseViewportRects(bounds);
        if (bounds is null)
            _host.AdjustVrViewport();
    }

    private Renderer GetRenderer() => _renderer ?? throw new InvalidOperationException("The framebuffer is not initialized.");

    private void ReleaseRenderer()
    {
        _vertices?.Dispose();
        _sky?.Dispose();
        _viewpoints?.Dispose();
        _lights?.Dispose();
        _bones?.Dispose();
        _host.ResetShadowMap();
        _renderer?.Dispose();
        _vertices = null;
        _sky = _viewpoints = _lights = _bones = null;
        _renderer = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _host.ResetPostProcessResources();
        ReleaseRenderer();
    }
}
