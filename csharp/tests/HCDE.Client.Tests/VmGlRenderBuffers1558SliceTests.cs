using static HCDE.Client.VmGlRenderBuffers1558Slice;
using Post = HCDE.Client.VmHardwarePostprocessBloom1554Slice;

namespace HCDE.Client.Tests;

public class VmGlRenderBuffers1558SliceTests
{
    [Fact]
    public void SetupClampsSamplesAndReusesPipelineWhenOnlySceneFlagsChange()
    {
        var host = new Recorder();
        using var buffers = new VmGlRenderBuffers1558Slice(host);
        buffers.Setup(320, 240, 300, 200, 32, true);
        Assert.Equal(4, buffers.Samples);
        Assert.Equal(300, buffers.SceneWidth);
        Assert.True(buffers.SceneUsesTextures);
        Assert.Equal(2, buffers.PipelineTextures.Count);
        Assert.All(host.Textures.Where(texture => texture.Name.StartsWith("Scene", StringComparison.Ordinal)), texture =>
        {
            Assert.Equal(4, texture.Samples);
            Assert.Null(texture.Upload);
            Assert.False(texture.FixedSampleLocations);
        });
        var dataFramebuffer = host.Framebuffers.Single(framebuffer => framebuffer.Name == "SceneGBufferFB");
        Assert.Equal(buffers.SceneFog, dataFramebuffer.Attachments.Fog);
        Assert.Equal(buffers.SceneNormal, dataFramebuffer.Attachments.Normal);
        Assert.True(dataFramebuffer.Attachments.MultisampleTextures);
        Resource pipeline = buffers.PipelineTextures[0];
        Resource previousColor = buffers.SceneColor;
        int allocationCount = host.Allocated.Count;
        buffers.Setup(320, 240, 280, 190, 32, true);
        Assert.Equal(allocationCount, host.Allocated.Count);
        buffers.Setup(320, 240, 280, 190, 1, false);
        Assert.Equal(pipeline, buffers.PipelineTextures[0]);
        Assert.Equal(pipeline, buffers.SceneColor);
        Assert.Equal(ResourceKind.Renderbuffer, buffers.SceneDepth.Kind);
        Assert.Contains(previousColor, host.Deleted);
        Assert.Equal((3, 77, 0, 0), (host.ActiveTextureUnit, host.UnitZeroTexture, host.BoundFramebuffer, host.Renderbuffer));
    }

    [Fact]
    public void EyeBuffersGrowLazilyAndResizeDeletesOldTargets()
    {
        var host = new Recorder();
        var buffers = new VmGlRenderBuffers1558Slice(host);
        buffers.Setup(320, 240, 320, 240, 1, false);
        host.BindFramebuffer(104);
        buffers.CreateEyeBuffers(1);
        Assert.Equal(2, buffers.EyeTextures.Count);
        Assert.Equal(104, host.BoundFramebuffer);
        Resource[] eyes = buffers.EyeTextures.ToArray();
        buffers.CreateEyeBuffers(0);
        Assert.Equal(eyes, buffers.EyeTextures);
        buffers.Setup(640, 480, 600, 440, 1, false);
        Assert.Empty(buffers.EyeTextures);
        Assert.All(eyes, eye => Assert.Contains(eye, host.Deleted));

        buffers.Dispose();
        int deletes = host.Deleted.Count;
        buffers.Dispose();
        Assert.Equal(deletes, host.Deleted.Count);
        Assert.Equal(1, host.ShadowClears);
        Assert.Empty(host.Allocated.Except(host.Deleted));
        Assert.Equal(host.Deleted.Count, host.Deleted.Distinct().Count());
    }

    [Fact]
    public void FailedFramebufferCreationCleansPartialStateAndAllowsRetry()
    {
        var host = new Recorder { ThrowOnFramebuffer = "SceneGBufferFB" };
        using var buffers = new VmGlRenderBuffers1558Slice(host);
        Assert.Throws<InvalidOperationException>(() => buffers.Setup(320, 240, 320, 240, 1, true));
        Assert.Equal(0, buffers.Width);
        Assert.Empty(host.Allocated.Except(host.Deleted));
        Assert.Equal(0, host.BoundFramebuffer);
        host.ThrowOnFramebuffer = null;
        buffers.Setup(320, 240, 320, 240, 1, true);
        Assert.True(buffers.SceneFramebuffer.Exists);
        Assert.True(buffers.SceneDataFramebuffer.Exists);
    }

    [Fact]
    public void DitherUploadsFloatPixelsAndReusesTheTexture()
    {
        var host = new Recorder();
        using var buffers = new VmGlRenderBuffers1558Slice(host);
        var texture = new Post.Texture(8, 8, Post.PixelFormat.R32f, new byte[64 * sizeof(float)]);
        buffers.BindDitherTexture(4, texture);
        buffers.BindDitherTexture(2, texture);
        var request = Assert.Single(host.Textures);
        Assert.Equal(new Upload(PixelChannels.Red, PixelType.Float), request.Upload);
        Assert.Equal(texture.Data, request.Data);
        Assert.True(request.LinearClamp);
        Assert.All(host.DitherBinds, bind => Assert.Equal(1, bind.Unit));
        Assert.Equal(host.DitherBinds[0].Handle, host.DitherBinds[1].Handle);
    }

    private sealed class Recorder : Host
    {
        private int _next = 1;
        public int MaxSamples => 4;
        public int ActiveTextureUnit { get; private set; } = 3;
        public int UnitZeroTexture { get; private set; } = 77;
        public int BoundTexture2D => ActiveTextureUnit == 0 ? UnitZeroTexture : 99;
        public int BoundFramebuffer { get; private set; } = 105;
        public int Renderbuffer { get; private set; } = 106;
        public bool FailedCreate => false;
        public int ShadowClears { get; private set; }
        public string? ThrowOnFramebuffer { get; set; }
        public List<TextureRequest> Textures { get; } = [];
        public List<(string Name, Attachments Attachments)> Framebuffers { get; } = [];
        public List<Resource> Allocated { get; } = [];
        public List<Resource> Deleted { get; } = [];
        public List<(int Handle, int Unit)> DitherBinds { get; } = [];
        public void ActivateTexture(int unit) => ActiveTextureUnit = unit;
        public void BindTexture2D(int handle)
        {
            if (ActiveTextureUnit == 0)
                UnitZeroTexture = handle;
        }
        public void BindDither(int handle, int unit) => DitherBinds.Add((handle, unit));
        public void BindRenderbuffer(int handle) => Renderbuffer = handle;
        public void BindFramebuffer(int handle) => BoundFramebuffer = handle;
        public int CreateTexture(TextureRequest request)
        {
            Textures.Add(request);
            int handle = Allocate(ResourceKind.Texture);
            if (request.Samples == 1)
                BindTexture2D(handle);
            return handle;
        }
        public int CreateRenderbuffer(RenderbufferRequest request)
        {
            int handle = Allocate(ResourceKind.Renderbuffer);
            BindRenderbuffer(handle);
            return handle;
        }
        public int CreateFramebuffer(string name, Attachments attachments)
        {
            if (name == ThrowOnFramebuffer)
                throw new InvalidOperationException("Test framebuffer allocation failed.");
            Framebuffers.Add((name, attachments));
            int handle = Allocate(ResourceKind.Framebuffer);
            BindFramebuffer(handle);
            return handle;
        }
        public void Delete(Resource resource) => Deleted.Add(resource);
        public void ClearShadowMap() => ShadowClears++;
        private int Allocate(ResourceKind kind)
        {
            int handle = _next++;
            Allocated.Add(new Resource(handle, kind));
            return handle;
        }
    }
}
