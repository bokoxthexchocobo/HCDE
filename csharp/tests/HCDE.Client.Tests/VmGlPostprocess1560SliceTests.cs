using System.Buffers.Binary;
using System.Numerics;
using static HCDE.Client.VmHardwarePostprocessBloom1554Slice;
using Buffers = HCDE.Client.VmGlRenderBuffers1558Slice;
using Pipeline = HCDE.Client.VmHardwarePostprocessPipeline1557Slice;

namespace HCDE.Client.Tests;

public class VmGlPostprocess1560SliceTests
{
    [Fact]
    public void DrawCompilesUniformPrologOnceAndAdvancesPipelineAfterScreenQuad()
    {
        var host = new Recorder();
        using var buffers = new Buffers(host);
        using var renderer = new VmGlPostprocess1560Slice(buffers, host) { Time = new(0.125f, 8, 3) };
        buffers.Setup(80, 60, 80, 60, 1, false);
        var viewport = new Viewport(0, 0, 40, 30);
        var pass = new Pass(new Shader("test.fp"), viewport, new Input(InputKind.Current, Filter.Linear), new Output(null, Next: true),
            Blend.Add, new ExtractUniforms(new Vector2(0.5f, 0.75f), new Vector2(0.25f, 0)));
        renderer.Draw(pass);
        renderer.Draw(pass);
        var compile = Assert.Single(host.Compiles);
        Assert.Equal("shaders/pp/screenquad.vp", compile.Vertex);
        Assert.Contains("layout(std140, binding = 2) uniform Uniforms", compile.Prolog);
        Assert.Contains("vec2 Scale;", compile.Prolog);
        Assert.Contains("uniform float InputTimeGame;", compile.Prolog);
        Assert.Equal((2, "Uniforms"), Assert.Single(host.UniformBlocks));
        Assert.Equal(1, host.UniformAllocations);
        Assert.Equal(2, host.UniformData.Count);
        Assert.Equal(0.75f, BinaryPrimitives.ReadSingleLittleEndian(host.UniformData[0].AsSpan(4)));
        Assert.Equal(0.25f, BinaryPrimitives.ReadSingleLittleEndian(host.UniformData[0].AsSpan(8)));
        Assert.Equal(new[] { buffers.PipelineFramebuffers[1].Id, buffers.PipelineFramebuffers[0].Id }, host.QuadFramebuffers);
        Assert.Equal(0, buffers.CurrentPipelineTexture);
        Assert.Equal(new[] { (1, 0.125f), (2, 8f), (1, 0.125f), (2, 8f) }, host.AutomaticUniforms);
        Assert.Equal(viewport, renderer.CurrentViewport);
        Assert.Equal(host.ScreenViewport, host.LastViewport);
        Assert.Equal(new[] { Blend.Add, Blend.Add }, host.Blends);
    }

    [Fact]
    public void TextureOutputIsAllocatedOnceAndHistoryCopiesFromCurrentFramebuffer()
    {
        var host = new Recorder();
        using var buffers = new Buffers(host);
        using var renderer = new VmGlPostprocess1560Slice(buffers, host);
        buffers.Setup(80, 60, 80, 60, 1, false);
        var texture = new Texture(20, 15, PixelFormat.R32f, new byte[20 * 15 * 4]);
        var pass = new Pass(new Shader("target.fp"), new Viewport(0, 0, 20, 15), new Input(InputKind.Current, Filter.Nearest), new Output(texture));
        renderer.Draw(pass);
        renderer.Draw(pass);
        Assert.True(renderer.HasTextureBackend(texture));
        var allocated = Assert.Single(host.Textures, request => request.Name == "PPTexture");
        Assert.Equal(Buffers.Format.R32f, allocated.Format);
        Assert.Equal(texture.Data, allocated.Data);
        Assert.Equal(host.QuadFramebuffers[0], host.QuadFramebuffers[1]);
        renderer.CopyToTexture(texture);
        Assert.Equal((buffers.PipelineFramebuffers[0].Id, 20, 15), Assert.Single(host.Copies));
        Assert.Equal(0, host.BoundTexture2D);
    }

    [Fact]
    public void DrawBindsSparseInputsAndSceneOutputAndSkipsUnsupportedShadowTarget()
    {
        var host = new Recorder { GlslVersion = 3.3f };
        using var buffers = new Buffers(host);
        using var renderer = new VmGlPostprocess1560Slice(buffers, host);
        buffers.Setup(80, 60, 80, 60, 4, true);
        var texture = new Texture(4, 4, PixelFormat.Rgba16Snorm);
        var pass = new Pass(new Shader("scene.fp"), host.ScreenViewport,
            new Input(InputKind.SceneDepth, Filter.Nearest), new Output(null, SceneColor: true),
            Uniforms: new ExtractUniforms(Vector2.One, Vector2.Zero),
            AdditionalInputs: new Dictionary<int, Input> { [3] = new Input(InputKind.Texture, Filter.Nearest, texture, Repeat: true) });
        renderer.Draw(pass);
        Assert.Equal(new[] { 1, 2, 3, 4 }, host.SavedUnits);
        Assert.Equal((0, buffers.SceneDepth.Id), Assert.Single(host.MultisampleBindings));
        Assert.Equal(buffers.SceneFramebuffer.Id, Assert.Single(host.QuadFramebuffers));
        Assert.Contains((3, Buffers.Sampling.Nearest, Buffers.Wrap.Repeat), host.Sampling);
        Assert.Contains("layout(std140) uniform Uniforms", Assert.Single(host.Compiles).Prolog);
        Assert.Throws<InvalidOperationException>(() => renderer.Draw(pass with { Output = new Output(null, ShadowMap: true) }));
    }

    [Fact]
    public void EyeAdvanceSavesCurrentImageAndLoadsPreviouslyAllocatedEye()
    {
        var host = new Recorder();
        using var buffers = new Buffers(host);
        using var renderer = new VmGlPostprocess1560Slice(buffers, host);
        buffers.Setup(80, 60, 80, 60, 1, false);
        Assert.Equal(0, renderer.NextEye(1));
        Assert.Empty(host.Blits);
        Assert.Equal(1, renderer.NextEye(2));
        Assert.Single(host.Blits);
        Assert.Equal(0, renderer.NextEye(2));
        Assert.Equal(3, host.Blits.Count);
        Assert.Equal((buffers.EyeFramebuffers[0].Id, buffers.PipelineFramebuffers[0].Id), host.Blits[^1]);
    }

    internal sealed class Recorder : VmGlPostprocess1560Slice.Host
    {
        private int _next = 1;
        private int _read;
        private int _draw;
        public float GlslVersion { get; init; } = 4.5f;
        public Viewport ScreenViewport => new(0, 0, 80, 60);
        public Viewport LastViewport { get; private set; }
        public int MaxSamples => 4;
        public int ActiveTextureUnit { get; private set; }
        public int BoundTexture2D { get; private set; }
        public int BoundFramebuffer { get; private set; }
        public bool FailedCreate => false;
        public int DebugLevel => 0;
        public bool ScissorEnabled => false;
        public int StencilClearValue => 0;
        public double DepthClearValue => 1;
        public bool CanInvalidate => true;
        public int UniformAllocations { get; private set; }
        public List<(string Vertex, string Fragment, string Prolog, int Version)> Compiles { get; } = [];
        public List<(int Binding, string Name)> UniformBlocks { get; } = [];
        public List<byte[]> UniformData { get; } = [];
        public List<(int Location, float Value)> AutomaticUniforms { get; } = [];
        public List<int> QuadFramebuffers { get; } = [];
        public List<int> SavedUnits { get; } = [];
        public List<(int Read, int Draw)> Blits { get; } = [];
        public List<(int Source, int Width, int Height)> Copies { get; } = [];
        public List<(int Unit, int Texture)> MultisampleBindings { get; } = [];
        public List<(int Unit, Buffers.Sampling Filter, Buffers.Wrap Wrap)> Sampling { get; } = [];
        public List<Blend> Blends { get; } = [];
        public List<Buffers.TextureRequest> Textures { get; } = [];
        public Pipeline.TextureSource? FindTexture(string name) => null;
        public VmGlPostprocess1560Slice.SavedState SavePostProcessState() => new State(this);
        public int CompileAndLink(string vertex, string fragment, string fragmentProlog, int version)
        {
            Compiles.Add((vertex, fragment, fragmentProlog, version));
            return _next++;
        }
        public void SetUniformBlockBinding(int program, string name, int binding) => UniformBlocks.Add((binding, name));
        public int CreateUniformBuffer(int binding)
        {
            UniformAllocations++;
            return _next++;
        }
        public void UploadAndBindUniformBuffer(int buffer, ReadOnlySpan<byte> data) => UniformData.Add(data.ToArray());
        public void DeleteUniformBuffer(int buffer) { }
        public void DeleteProgram(int program) { }
        public void UseProgram(int program) { }
        public int GetUniformLocation(int program, string name) => name switch { "InputTimeDelta" => 1, "InputTime" => 2, _ => -1 };
        public void SetUniformFloat(int location, float value) => AutomaticUniforms.Add((location, value));
        public void SetPostProcessBlend(Blend blend) => Blends.Add(blend);
        public void SetViewport(Viewport viewport) => LastViewport = viewport;
        public void RenderScreenQuad() => QuadFramebuffers.Add(BoundFramebuffer);
        public void CopyFramebufferToTexture2D(int width, int height) => Copies.Add((_read, width, height));
        public void PushGroup(string name) { }
        public void PopGroup() { }
        public void ActivateTexture(int unit) => ActiveTextureUnit = unit;
        public void BindTexture2D(int handle) => BoundTexture2D = handle;
        public void BindDither(int handle, int unit) { }
        public void BindRenderbuffer(int handle) { }
        public void BindFramebuffer(int handle) => BoundFramebuffer = handle;
        public int CreateTexture(Buffers.TextureRequest request)
        {
            Textures.Add(request);
            return _next++;
        }
        public int CreateRenderbuffer(Buffers.RenderbufferRequest request) => _next++;
        public int CreateFramebuffer(string name, Buffers.Attachments attachments) => throw new InvalidOperationException();
        public void Delete(Buffers.Resource resource) { }
        public void ClearShadowMap() => throw new InvalidOperationException();
        public int GenerateFramebuffer(string label) => _next++;
        public void AttachTexture(Buffers.Attachment slot, int handle, bool multisample) { }
        public void AttachRenderbuffer(Buffers.Attachment slot, int handle) { }
        public Buffers.FramebufferStatus CheckFramebufferStatus() => Buffers.FramebufferStatus.Complete;
        public void LogFramebufferError(string message) { }
        public void EnableScissor(bool enabled) { }
        public void SetClearColor(Vector4 color) { }
        public void SetClearDepth(double depth) { }
        public void SetClearStencil(int stencil) { }
        public void Clear(Buffers.ClearMask mask) { }
        public void BindFramebuffer(Buffers.FramebufferTarget target, int handle)
        {
            if (target == Buffers.FramebufferTarget.Read)
                _read = handle;
            else
                _draw = handle;
        }
        public void BlitColorNearest(int width, int height) => Blits.Add((_read, _draw));
        public void InvalidateReadAttachments(ReadOnlySpan<Buffers.Attachment> attachments) { }
        public void BindMultisampleTexture(int handle) => MultisampleBindings.Add((ActiveTextureUnit, handle));
        public void SetTextureSampling(Buffers.Sampling filter, Buffers.Wrap wrap) => Sampling.Add((ActiveTextureUnit, filter, wrap));
        private sealed class State(Recorder host) : VmGlPostprocess1560Slice.SavedState
        {
            public void SaveTextureBindings(int units) => host.SavedUnits.Add(units);
            public void Dispose() { }
        }
    }
}
