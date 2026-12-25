namespace HCDE.Client;

/// <summary>Owns OpenGL render targets for the scene, post-processing pipeline, and stereo eyes.</summary>
public sealed partial class VmGlRenderBuffers1558Slice(VmGlRenderBuffers1558Slice.Host host) : IDisposable
{
    public enum ResourceKind { Texture, Renderbuffer, Framebuffer }
    public enum Format
    {
        Rgba8, Rgba16, Rgba16f, Rgba32f, Rgba16Snorm, R32f, R16f, Rg32f, Rg16f, Rgb10A2,
        Depth24, Stencil8, Depth24Stencil8
    }
    public enum PixelChannels { Rgba, Red, Rg, Depth, Stencil, DepthStencil }
    public enum PixelType { UnsignedByte, UnsignedShort, Float, Short, UnsignedInt1010102, Int, UnsignedInt248 }
    public readonly record struct Resource(int Id, ResourceKind Kind)
    {
        public bool Exists => Id != 0;
    }
    public readonly record struct Upload(PixelChannels Channels, PixelType Type);
    public sealed record TextureRequest(string Name, Format Format, int Width, int Height, int Samples,
        Upload? Upload, ReadOnlyMemory<byte> Data, bool LinearClamp, bool FixedSampleLocations);
    public sealed record RenderbufferRequest(string Name, Format Format, int Width, int Height, int Samples);
    public readonly record struct Attachments(Resource Color, Resource DepthStencil, Resource Fog = default, Resource Normal = default,
        bool MultisampleTextures = false);

    public interface Host
    {
        int MaxSamples { get; }
        int ActiveTextureUnit { get; }
        int BoundTexture2D { get; }
        int BoundFramebuffer { get; }
        bool FailedCreate { get; }
        void ActivateTexture(int unit);
        void BindTexture2D(int handle);
        void BindDither(int handle, int unit);
        void BindRenderbuffer(int handle);
        void BindFramebuffer(int handle);
        int CreateTexture(TextureRequest request);
        int CreateRenderbuffer(RenderbufferRequest request);
        int CreateFramebuffer(string name, Attachments attachments);
        void Delete(Resource resource);
        void ClearShadowMap();
    }

    private const int PipelineCount = 2;
    private readonly int _maxSamples = host.MaxSamples;
    private readonly Resource[] _pipelineTextures = new Resource[PipelineCount];
    private readonly Resource[] _pipelineFramebuffers = new Resource[PipelineCount];
    private readonly List<Resource> _eyeTextures = [];
    private readonly List<Resource> _eyeFramebuffers = [];
    private Resource _sceneFramebuffer;
    private Resource _sceneDataFramebuffer;
    private Resource _sceneColor;
    private Resource _sceneDepth;
    private Resource _sceneFog;
    private Resource _sceneNormal;
    private Resource _pipelineDepth;
    private Resource _dither;
    private bool _disposed;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public int SceneWidth { get; private set; }
    public int SceneHeight { get; private set; }
    public int Samples { get; private set; }
    public bool SceneUsesTextures { get; private set; }
    public Resource SceneFramebuffer => _sceneFramebuffer;
    public Resource SceneDataFramebuffer => _sceneDataFramebuffer;
    public Resource SceneColor => _sceneColor.Exists ? _sceneColor : _pipelineTextures[0];
    public Resource SceneDepth => _sceneDepth;
    public Resource SceneFog => _sceneFog;
    public Resource SceneNormal => _sceneNormal;
    public IReadOnlyList<Resource> PipelineTextures => _pipelineTextures;
    public IReadOnlyList<Resource> PipelineFramebuffers => _pipelineFramebuffers;
    public IReadOnlyList<Resource> EyeTextures => _eyeTextures;
    public IReadOnlyList<Resource> EyeFramebuffers => _eyeFramebuffers;

    public void Setup(int width, int height, int sceneWidth, int sceneHeight, int requestedSamples, bool needsSceneTextures)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), $"Requested invalid render buffer sizes: screen = {width}x{height}.");
        int samples = Math.Clamp(requestedSamples, 0, _maxSamples);
        int active = host.ActiveTextureUnit;
        host.ActivateTexture(0);
        int texture = host.BoundTexture2D;
        try
        {
            bool resized = width != Width || height != Height;
            if (resized)
                CreatePipeline(width, height);
            if (resized || samples != Samples || SceneUsesTextures != needsSceneTextures)
                CreateScene(width, height, samples, needsSceneTextures);
            if (host.FailedCreate)
                throw new InvalidOperationException("Unable to create render buffers.");

            Width = width;
            Height = height;
            Samples = samples;
            SceneUsesTextures = needsSceneTextures;
            SceneWidth = sceneWidth;
            SceneHeight = sceneHeight;
        }
        catch
        {
            ClearScene();
            ClearPipeline();
            ClearEyeBuffers();
            Width = Height = SceneWidth = SceneHeight = Samples = 0;
            SceneUsesTextures = false;
            throw;
        }
        finally
        {
            host.BindTexture2D(texture);
            host.ActivateTexture(active);
            host.BindRenderbuffer(0);
            host.BindFramebuffer(0);
        }
    }

    private void CreateScene(int width, int height, int samples, bool needsSceneTextures)
    {
        ClearScene();
        bool multisample = samples > 1;
        if (needsSceneTextures)
        {
            if (multisample)
                _sceneColor = Create2DMultisampleTexture("SceneMultisample", Format.Rgba16f, width, height, samples, false);
            _sceneDepth = CreateAttachment("SceneDepthStencil", Format.Depth24Stencil8);
            _sceneFog = CreateAttachment("SceneFog", Format.Rgba8);
            _sceneNormal = CreateAttachment("SceneNormal", Format.Rgb10A2);
            _sceneFramebuffer = CreateFramebuffer("SceneFB", new Attachments(SceneColor, _sceneDepth, MultisampleTextures: multisample));
            _sceneDataFramebuffer = CreateFramebuffer("SceneGBufferFB",
                new Attachments(SceneColor, _sceneDepth, _sceneFog, _sceneNormal, multisample));
        }
        else
        {
            if (multisample)
                _sceneColor = CreateRenderbuffer("SceneMultisample", Format.Rgba16f, width, height, samples);
            _sceneDepth = CreateRenderbuffer("SceneDepthStencil", Format.Depth24Stencil8, width, height, samples);
            _sceneFramebuffer = CreateFramebuffer("SceneFB", new Attachments(SceneColor, _sceneDepth));
            _sceneDataFramebuffer = CreateFramebuffer("SceneGBufferFB", new Attachments(SceneColor, _sceneDepth));
        }
        return;

        Resource CreateAttachment(string name, Format format) => multisample
            ? Create2DMultisampleTexture(name, format, width, height, samples, false)
            : Create2DTexture(name, format, width, height);
    }

    private void CreatePipeline(int width, int height)
    {
        ClearPipeline();
        ClearEyeBuffers();
        _pipelineDepth = CreateRenderbuffer("PipelineDepthStencil", Format.Depth24Stencil8, width, height);
        for (int index = 0; index < PipelineCount; index++)
        {
            _pipelineTextures[index] = Create2DTexture("PipelineTexture", Format.Rgba16f, width, height);
            _pipelineFramebuffers[index] = CreateFramebuffer("PipelineFB", new Attachments(_pipelineTextures[index], _pipelineDepth));
        }
    }

    public void CreateEyeBuffers(int eye)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(eye);
        if (_eyeFramebuffers.Count > eye)
            return;
        if (Width == 0 || Height == 0)
            throw new InvalidOperationException("Set up render buffers before allocating eye buffers.");

        int active = host.ActiveTextureUnit;
        host.ActivateTexture(0);
        int texture = host.BoundTexture2D;
        int framebuffer = host.BoundFramebuffer;
        int initial = _eyeFramebuffers.Count;
        try
        {
            while (_eyeFramebuffers.Count <= eye)
            {
                Resource eyeTexture = Create2DTexture("EyeTexture", Format.Rgba16f, Width, Height);
                _eyeTextures.Add(eyeTexture);
                _eyeFramebuffers.Add(CreateFramebuffer("EyeFB", new Attachments(eyeTexture, default)));
            }
            if (host.FailedCreate)
                throw new InvalidOperationException("Unable to create eye buffers.");
        }
        catch
        {
            ClearEyesFrom(initial);
            throw;
        }
        finally
        {
            host.BindTexture2D(texture);
            host.ActivateTexture(active);
            host.BindFramebuffer(framebuffer);
        }
    }

    public Resource Create2DTexture(string name, Format format, int width, int height, ReadOnlyMemory<byte> data = default)
    {
        Upload upload = format switch
        {
            Format.Rgba8 => new(PixelChannels.Rgba, PixelType.UnsignedByte),
            Format.Rgba16 => new(PixelChannels.Rgba, PixelType.UnsignedShort),
            Format.Rgba16f or Format.Rgba32f => new(PixelChannels.Rgba, PixelType.Float),
            Format.Rgba16Snorm => new(PixelChannels.Rgba, PixelType.Short),
            Format.R32f or Format.R16f => new(PixelChannels.Red, PixelType.Float),
            Format.Rg32f or Format.Rg16f => new(PixelChannels.Rg, PixelType.Float),
            Format.Rgb10A2 => new(PixelChannels.Rgba, PixelType.UnsignedInt1010102),
            Format.Depth24 => new(PixelChannels.Depth, PixelType.Float),
            Format.Stencil8 => new(PixelChannels.Stencil, PixelType.Int),
            Format.Depth24Stencil8 => new(PixelChannels.DepthStencil, PixelType.UnsignedInt248),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        return new Resource(host.CreateTexture(new TextureRequest(name, format, width, height, 1, upload, data, true, false)), ResourceKind.Texture);
    }

    public Resource Create2DMultisampleTexture(string name, Format format, int width, int height, int samples, bool fixedLocations) =>
        new(host.CreateTexture(new TextureRequest(name, format, width, height, samples, null, default, false, fixedLocations)), ResourceKind.Texture);

    public Resource CreateRenderbuffer(string name, Format format, int width, int height, int samples = 1) =>
        new(host.CreateRenderbuffer(new RenderbufferRequest(name, format, width, height, Math.Max(1, samples))), ResourceKind.Renderbuffer);

    internal Resource CreateFramebuffer(string name, Attachments attachments) =>
        host is FramebufferHost gl ? AttachFramebuffer(gl, name, attachments) : new(host.CreateFramebuffer(name, attachments), ResourceKind.Framebuffer);

    public void BindDitherTexture(int unit, VmHardwarePostprocessBloom1554Slice.Texture texture)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_dither.Exists)
        {
            host.ActivateTexture(unit);
            _dither = Create2DTexture("DitherTexture", Format.R32f, texture.Width, texture.Height, texture.Data);
        }
        host.BindDither(_dither.Id, 1);
    }

    private void ClearScene()
    {
        Delete(ref _sceneFramebuffer);
        Delete(ref _sceneDataFramebuffer);
        Delete(ref _sceneColor);
        Delete(ref _sceneFog);
        Delete(ref _sceneNormal);
        Delete(ref _sceneDepth);
    }

    private void ClearPipeline()
    {
        Delete(ref _pipelineDepth);
        for (int index = 0; index < PipelineCount; index++)
        {
            Delete(ref _pipelineFramebuffers[index]);
            Delete(ref _pipelineTextures[index]);
        }
    }

    private void ClearEyeBuffers() => ClearEyesFrom(0);

    private void ClearEyesFrom(int start)
    {
        for (int index = start; index < _eyeFramebuffers.Count; index++)
        {
            Resource item = _eyeFramebuffers[index];
            Delete(ref item);
        }
        for (int index = start; index < _eyeTextures.Count; index++)
        {
            Resource item = _eyeTextures[index];
            Delete(ref item);
        }
        _eyeFramebuffers.RemoveRange(start, _eyeFramebuffers.Count - start);
        _eyeTextures.RemoveRange(start, _eyeTextures.Count - start);
    }

    private void Delete(ref Resource resource)
    {
        if (resource.Exists)
            host.Delete(resource);
        resource = default;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        ClearScene();
        ClearPipeline();
        ClearEyeBuffers();
        ClearShadowMap();
        Delete(ref _dither);
    }
}
