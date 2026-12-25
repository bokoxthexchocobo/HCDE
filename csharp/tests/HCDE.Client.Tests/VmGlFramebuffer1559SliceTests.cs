using System.Numerics;
using static HCDE.Client.VmGlRenderBuffers1558Slice;

namespace HCDE.Client.Tests;

public class VmGlFramebuffer1559SliceTests
{
    [Fact]
    public void FramebufferAttachesMultisampleTexturesAndRestoresClearState()
    {
        var host = new Recorder();
        using var buffers = new VmGlRenderBuffers1558Slice(host);
        buffers.Setup(640, 480, 620, 460, 4, true);
        var attachments = host.Attached.Where(item => item.Framebuffer == buffers.SceneDataFramebuffer.Id).ToArray();
        Assert.Equal(new[] { Attachment.Color0, Attachment.Color1, Attachment.Color2, Attachment.DepthStencil },
            attachments.Select(item => item.Slot));
        Assert.All(attachments, item => Assert.True(item.Multisample));
        Assert.Equal(buffers.SceneNormal.Id, attachments[2].Handle);
        Assert.Equal(ClearMask.Color | ClearMask.Depth | ClearMask.Stencil, host.Clears[^1]);
        Assert.Equal((true, 3, 0.75), (host.ScissorEnabled, host.StencilClearValue, host.DepthClearValue));
        buffers.BindSceneDepthTexture(2);
        Assert.Equal(2, host.ActiveTextureUnit);
        Assert.Equal(buffers.SceneDepth.Id, host.MultisampleTexture);
    }

    [Fact]
    public void IncompleteFramebuffersReportStatusWithoutClearing()
    {
        var host = new Recorder { Status = FramebufferStatus.IncompleteMultisample };
        using var buffers = new VmGlRenderBuffers1558Slice(host);
        buffers.Setup(16, 16, 16, 16, 4, false);
        Assert.Empty(host.Clears);
        Assert.Equal(4, host.Errors.Count);
        Assert.All(host.Errors, message => Assert.Contains("GL_FRAMEBUFFER_INCOMPLETE_MULTISAMPLE", message));
        buffers.BindSceneColorTexture(0);
        Assert.Equal(0, host.MultisampleTexture);
        Assert.Contains(host.Attached, item => item.IsRenderbuffer && item.Slot == Attachment.Color0);
    }

    [Fact]
    public void ResolveResetsPingPongAndEyeBlitsRespectInvalidation()
    {
        var host = new Recorder();
        using var buffers = new VmGlRenderBuffers1558Slice(host);
        buffers.Setup(640, 480, 620, 460, 4, false);
        buffers.NextTexture();
        buffers.BindCurrentFramebuffer();
        Assert.Equal(buffers.PipelineFramebuffers[1].Id, host.BoundFramebuffer);
        buffers.BindNextFramebuffer();
        Assert.Equal(buffers.PipelineFramebuffers[0].Id, host.BoundFramebuffer);
        buffers.BlitSceneToTexture();
        Assert.Equal(0, buffers.CurrentPipelineTexture);
        Assert.Equal((buffers.SceneFramebuffer.Id, buffers.PipelineFramebuffers[0].Id, 640, 480), Assert.Single(host.Blits));
        Assert.Equal(1, host.Invalidations);
        buffers.BlitToEyeTexture(1, allowInvalidate: false);
        Assert.Equal(1, host.Invalidations);
        buffers.BlitFromEyeTexture(1);
        Assert.Equal(2, host.Invalidations);
        Assert.Equal((buffers.EyeFramebuffers[1].Id, buffers.PipelineFramebuffers[0].Id, 640, 480), host.Blits[^1]);
        Assert.Equal((0, 0), (host.Read, host.Draw));
        buffers.BindEyeTexture(1, 5);
        Assert.Equal(5, host.ActiveTextureUnit);
        Assert.Equal(buffers.EyeTextures[1].Id, host.BoundTexture2D);
    }

    [Fact]
    public void ShadowMapReusesSizeThenRecreatesWithNearestSampling()
    {
        var host = new Recorder();
        using var buffers = new VmGlRenderBuffers1558Slice(host);
        buffers.BindShadowMapFramebuffer(512);
        int framebuffer = host.BoundFramebuffer;
        buffers.BindShadowMapTexture(3, 512);
        int texture = host.BoundTexture2D;
        Assert.Equal(framebuffer, host.BoundFramebuffer);
        Assert.Equal(3, host.ActiveTextureUnit);
        Assert.Equal((Sampling.Nearest, Wrap.Clamp), host.SamplingMode);
        var first = Assert.Single(host.Textures);
        Assert.Equal((Format.R32f, 512, 1024), (first.Format, first.Width, first.Height));
        Assert.Equal(ClearMask.Color, Assert.Single(host.Clears));
        buffers.BindShadowMapFramebuffer(1024);
        Assert.NotEqual(framebuffer, host.BoundFramebuffer);
        Assert.Contains(new Resource(framebuffer, ResourceKind.Framebuffer), host.Deleted);
        Assert.Contains(new Resource(texture, ResourceKind.Texture), host.Deleted);
        Assert.Equal(1024, host.Textures[^1].Width);
    }

    private sealed class Recorder : FramebufferHost
    {
        private int _next = 1;
        private readonly Dictionary<int, int> _texturesByUnit = [];
        public int MaxSamples => 4;
        public int ActiveTextureUnit { get; private set; }
        public int BoundTexture2D => _texturesByUnit.GetValueOrDefault(ActiveTextureUnit);
        public int BoundFramebuffer { get; private set; }
        public bool FailedCreate => false;
        public int DebugLevel => 1;
        public bool ScissorEnabled { get; private set; } = true;
        public int StencilClearValue { get; private set; } = 3;
        public double DepthClearValue { get; private set; } = 0.75;
        public bool CanInvalidate => true;
        public FramebufferStatus Status { get; init; } = FramebufferStatus.Complete;
        public int MultisampleTexture { get; private set; }
        public int Read { get; private set; }
        public int Draw { get; private set; }
        public int Invalidations { get; private set; }
        public (Sampling, Wrap) SamplingMode { get; private set; }
        public List<ClearMask> Clears { get; } = [];
        public List<string> Errors { get; } = [];
        public List<TextureRequest> Textures { get; } = [];
        public List<Resource> Deleted { get; } = [];
        public List<(int Framebuffer, Attachment Slot, int Handle, bool Multisample, bool IsRenderbuffer)> Attached { get; } = [];
        public List<(int Read, int Draw, int Width, int Height)> Blits { get; } = [];
        public void ActivateTexture(int unit) => ActiveTextureUnit = unit;
        public void BindTexture2D(int handle) => _texturesByUnit[ActiveTextureUnit] = handle;
        public void BindDither(int handle, int unit) { }
        public void BindRenderbuffer(int handle) { }
        public void BindFramebuffer(int handle) => BoundFramebuffer = handle;
        public int CreateTexture(TextureRequest request)
        {
            Textures.Add(request);
            int handle = _next++;
            if (request.Samples == 1)
                BindTexture2D(handle);
            return handle;
        }
        public int CreateRenderbuffer(RenderbufferRequest request) => _next++;
        public int CreateFramebuffer(string name, Attachments attachments) => throw new InvalidOperationException();
        public void Delete(Resource resource) => Deleted.Add(resource);
        public void ClearShadowMap() => throw new InvalidOperationException();
        public int GenerateFramebuffer(string label) => _next++;
        public void AttachTexture(Attachment slot, int handle, bool multisample) => Attached.Add((BoundFramebuffer, slot, handle, multisample, false));
        public void AttachRenderbuffer(Attachment slot, int handle) => Attached.Add((BoundFramebuffer, slot, handle, false, true));
        public FramebufferStatus CheckFramebufferStatus() => Status;
        public void LogFramebufferError(string message) => Errors.Add(message);
        public void EnableScissor(bool enabled) => ScissorEnabled = enabled;
        public void SetClearColor(Vector4 color) { }
        public void SetClearDepth(double depth) => DepthClearValue = depth;
        public void SetClearStencil(int stencil) => StencilClearValue = stencil;
        public void Clear(ClearMask mask) => Clears.Add(mask);
        public void BindFramebuffer(FramebufferTarget target, int handle)
        {
            if (target == FramebufferTarget.Read)
                Read = handle;
            else
                Draw = handle;
        }
        public void BlitColorNearest(int width, int height) => Blits.Add((Read, Draw, width, height));
        public void InvalidateReadAttachments(ReadOnlySpan<Attachment> attachments) => Invalidations++;
        public void BindMultisampleTexture(int handle) => MultisampleTexture = handle;
        public void SetTextureSampling(Sampling filter, Wrap wrap) => SamplingMode = (filter, wrap);
    }
}
