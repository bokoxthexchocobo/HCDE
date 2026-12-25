using System.Numerics;

namespace HCDE.Client;

public sealed partial class VmGlRenderBuffers1558Slice
{
    public enum Attachment { Color0, Color1, Color2, DepthStencil }
    public enum FramebufferTarget { Read, Draw }
    public enum Sampling { Nearest, Linear }
    public enum Wrap { Clamp, Repeat }
    public enum FramebufferStatus
    {
        Complete = 0x8cd5, Undefined = 0x8219, IncompleteAttachment = 0x8cd6, MissingAttachment = 0x8cd7,
        IncompleteDrawBuffer = 0x8cdb, IncompleteReadBuffer = 0x8cdc, Unsupported = 0x8cdd,
        IncompleteMultisample = 0x8d56, IncompleteLayerTargets = 0x8da8
    }

    [Flags]
    public enum ClearMask { Color = 1, Stencil = 2, Depth = 4 }

    public interface FramebufferHost : Host
    {
        int DebugLevel { get; }
        bool ScissorEnabled { get; }
        int StencilClearValue { get; }
        double DepthClearValue { get; }
        bool CanInvalidate { get; }
        int GenerateFramebuffer(string label);
        void AttachTexture(Attachment slot, int handle, bool multisample);
        void AttachRenderbuffer(Attachment slot, int handle);
        FramebufferStatus CheckFramebufferStatus();
        void LogFramebufferError(string message);
        void EnableScissor(bool enabled);
        void SetClearColor(Vector4 color);
        void SetClearDepth(double depth);
        void SetClearStencil(int stencil);
        void Clear(ClearMask mask);
        void BindFramebuffer(FramebufferTarget target, int handle);
        void BlitColorNearest(int width, int height);
        void InvalidateReadAttachments(ReadOnlySpan<Attachment> attachments);
        void BindMultisampleTexture(int handle);
        void SetTextureSampling(Sampling filter, Wrap wrap);
    }

    private int _currentPipelineTexture;
    private int _shadowMapSize;
    private Resource _shadowMapTexture;
    private Resource _shadowMapFramebuffer;
    private FramebufferHost Gl => host as FramebufferHost
        ?? throw new InvalidOperationException("This operation requires an OpenGL framebuffer host.");

    public int CurrentPipelineTexture => _currentPipelineTexture;

    private static Resource AttachFramebuffer(FramebufferHost gl, string name, Attachments attachments)
    {
        int handle = gl.GenerateFramebuffer(name);
        var framebuffer = new Resource(handle, ResourceKind.Framebuffer);
        try
        {
            gl.BindFramebuffer(handle);
            Attach(Attachment.Color0, attachments.Color);
            if (attachments.Fog.Exists)
                Attach(Attachment.Color1, attachments.Fog);
            if (attachments.Normal.Exists)
                Attach(Attachment.Color2, attachments.Normal);
            if (attachments.DepthStencil.Exists)
                Attach(Attachment.DepthStencil, attachments.DepthStencil);
            if (CheckFrameBufferCompleteness(gl))
                ClearFrameBuffer(gl, attachments.DepthStencil.Exists, attachments.DepthStencil.Exists);
            return framebuffer;
        }
        catch
        {
            if (framebuffer.Exists)
                gl.Delete(framebuffer);
            throw;
        }

        void Attach(Attachment slot, Resource resource)
        {
            if (resource.Kind == ResourceKind.Renderbuffer)
                gl.AttachRenderbuffer(slot, resource.Id);
            else
                gl.AttachTexture(slot, resource.Id, attachments.MultisampleTextures);
        }
    }

    private static bool CheckFrameBufferCompleteness(FramebufferHost gl)
    {
        FramebufferStatus status = gl.CheckFramebufferStatus();
        if (status == FramebufferStatus.Complete)
            return true;
        if (gl.DebugLevel > 0)
        {
            string label = status switch
            {
                FramebufferStatus.Undefined => "GL_FRAMEBUFFER_UNDEFINED",
                FramebufferStatus.IncompleteAttachment => "GL_FRAMEBUFFER_INCOMPLETE_ATTACHMENT",
                FramebufferStatus.MissingAttachment => "GL_FRAMEBUFFER_INCOMPLETE_MISSING_ATTACHMENT",
                FramebufferStatus.IncompleteDrawBuffer => "GL_FRAMEBUFFER_INCOMPLETE_DRAW_BUFFER",
                FramebufferStatus.IncompleteReadBuffer => "GL_FRAMEBUFFER_INCOMPLETE_READ_BUFFER",
                FramebufferStatus.Unsupported => "GL_FRAMEBUFFER_UNSUPPORTED",
                FramebufferStatus.IncompleteMultisample => "GL_FRAMEBUFFER_INCOMPLETE_MULTISAMPLE",
                FramebufferStatus.IncompleteLayerTargets => "GL_FRAMEBUFFER_INCOMPLETE_LAYER_TARGETS",
                _ => $"error code {(int)status}"
            };
            gl.LogFramebufferError($"glCheckFramebufferStatus failed: {label}");
        }
        return false;
    }

    private static void ClearFrameBuffer(FramebufferHost gl, bool stencil, bool depth)
    {
        bool scissor = gl.ScissorEnabled;
        int oldStencil = gl.StencilClearValue;
        double oldDepth = gl.DepthClearValue;
        gl.EnableScissor(false);
        try
        {
            gl.SetClearColor(Vector4.Zero);
            gl.SetClearDepth(0);
            gl.SetClearStencil(0);
            ClearMask mask = ClearMask.Color;
            if (stencil)
                mask |= ClearMask.Stencil;
            if (depth)
                mask |= ClearMask.Depth;
            gl.Clear(mask);
        }
        finally
        {
            gl.SetClearStencil(oldStencil);
            gl.SetClearDepth(oldDepth);
            if (scissor)
                gl.EnableScissor(true);
        }
    }

    public void BlitSceneToTexture()
    {
        _currentPipelineTexture = 0;
        if (Samples > 1)
            Blit(_sceneFramebuffer, _pipelineFramebuffers[0], allowInvalidate: true);
    }

    public void BlitToEyeTexture(int eye, bool allowInvalidate)
    {
        CreateEyeBuffers(eye);
        Blit(_pipelineFramebuffers[_currentPipelineTexture], _eyeFramebuffers[eye], allowInvalidate);
    }

    public void BlitFromEyeTexture(int eye)
    {
        if ((uint)eye < (uint)_eyeFramebuffers.Count)
            Blit(_eyeFramebuffers[eye], _pipelineFramebuffers[_currentPipelineTexture], allowInvalidate: true, drawFirst: true);
    }

    private void Blit(Resource read, Resource draw, bool allowInvalidate, bool drawFirst = false)
    {
        FramebufferHost gl = Gl;
        try
        {
            if (drawFirst)
                gl.BindFramebuffer(FramebufferTarget.Draw, draw.Id);
            gl.BindFramebuffer(FramebufferTarget.Read, read.Id);
            if (!drawFirst)
                gl.BindFramebuffer(FramebufferTarget.Draw, draw.Id);
            gl.BlitColorNearest(Width, Height);
            if (allowInvalidate && gl.CanInvalidate)
                gl.InvalidateReadAttachments([Attachment.Color0, Attachment.DepthStencil]);
        }
        finally
        {
            gl.BindFramebuffer(FramebufferTarget.Read, 0);
            gl.BindFramebuffer(FramebufferTarget.Draw, 0);
        }
    }

    public void BindEyeTexture(int eye, int unit)
    {
        CreateEyeBuffers(eye);
        host.ActivateTexture(unit);
        host.BindTexture2D(_eyeTextures[eye].Id);
    }

    public void BindShadowMapFramebuffer(int quality)
    {
        CreateShadowMap(quality);
        host.BindFramebuffer(_shadowMapFramebuffer.Id);
    }

    public void BindShadowMapTexture(int unit, int quality)
    {
        CreateShadowMap(quality);
        host.ActivateTexture(unit);
        host.BindTexture2D(_shadowMapTexture.Id);
    }

    public void ClearShadowMap()
    {
        if (host is not FramebufferHost)
        {
            host.ClearShadowMap();
            return;
        }
        Delete(ref _shadowMapFramebuffer);
        Delete(ref _shadowMapTexture);
        _shadowMapSize = 0;
    }

    private void CreateShadowMap(int quality)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        FramebufferHost gl = Gl;
        if (_shadowMapTexture.Exists && quality == _shadowMapSize)
            return;
        ClearShadowMap();

        int active = gl.ActiveTextureUnit;
        gl.ActivateTexture(0);
        int texture = gl.BoundTexture2D;
        int framebuffer = gl.BoundFramebuffer;
        try
        {
            _shadowMapTexture = Create2DTexture("ShadowMap", Format.R32f, quality, 1024);
            gl.SetTextureSampling(Sampling.Nearest, Wrap.Clamp);
            _shadowMapFramebuffer = CreateFramebuffer("ShadowMapFB", new Attachments(_shadowMapTexture, default));
            _shadowMapSize = quality;
        }
        catch
        {
            ClearShadowMap();
            throw;
        }
        finally
        {
            gl.BindTexture2D(texture);
            gl.ActivateTexture(active);
            gl.BindFramebuffer(framebuffer);
        }
    }

    public void BindSceneFramebuffer(bool sceneData) => host.BindFramebuffer((sceneData ? _sceneDataFramebuffer : _sceneFramebuffer).Id);
    public void BindSceneColorTexture(int unit) => BindSceneTexture(unit, Samples > 1 ? _sceneColor : _pipelineTextures[0]);
    public void BindSceneFogTexture(int unit) => BindSceneTexture(unit, _sceneFog);
    public void BindSceneNormalTexture(int unit) => BindSceneTexture(unit, _sceneNormal);
    public void BindSceneDepthTexture(int unit) => BindSceneTexture(unit, _sceneDepth);

    private void BindSceneTexture(int unit, Resource resource)
    {
        host.ActivateTexture(unit);
        int texture = resource.Kind == ResourceKind.Texture ? resource.Id : 0;
        if (Samples > 1)
            Gl.BindMultisampleTexture(texture);
        else
            host.BindTexture2D(texture);
    }

    public void BindCurrentTexture(int unit, Sampling filter, Wrap wrap)
    {
        FramebufferHost gl = Gl;
        gl.ActivateTexture(unit);
        gl.BindTexture2D(_pipelineTextures[_currentPipelineTexture].Id);
        gl.SetTextureSampling(filter, wrap);
    }

    public void BindCurrentFramebuffer() => host.BindFramebuffer(_pipelineFramebuffers[_currentPipelineTexture].Id);
    public void BindNextFramebuffer() => host.BindFramebuffer(_pipelineFramebuffers[(_currentPipelineTexture + 1) % PipelineCount].Id);
    public void NextTexture() => _currentPipelineTexture = (_currentPipelineTexture + 1) % PipelineCount;
    public void BindOutputFramebuffer() => host.BindFramebuffer(0);
}
