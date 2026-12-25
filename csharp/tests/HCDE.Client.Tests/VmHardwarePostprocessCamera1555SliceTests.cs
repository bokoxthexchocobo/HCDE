using System.Numerics;
using static HCDE.Client.VmHardwarePostprocessBloom1554Slice;

namespace HCDE.Client.Tests;

public class VmHardwarePostprocessCamera1555SliceTests
{
    private static readonly View RenderView = new(new Vector2(0.8f), new Vector2(0.1f),
        new Viewport(0, 0, 120, 60), new Viewport(2, 3, 160, 100));

    [Fact]
    public void LensUsesSceneAspectAndCompositesToNextScreenTarget()
    {
        var host = new Recorder();
        var camera = new VmHardwarePostprocessCamera1555Slice(host);
        camera.RenderLens(RenderView, new(false, 1, 0, 2));
        Assert.Empty(host.Passes);
        camera.RenderLens(RenderView, new(true, 1, 0, 2));
        var pass = Assert.Single(host.Passes);
        Assert.Equal("shaders/pp/lensdistortion.fp", pass.Shader.Path);
        Assert.Equal(RenderView.ScreenViewport, pass.Viewport);
        Assert.Equal(new Input(InputKind.Current, Filter.Linear), pass.First);
        Assert.True(pass.Output.Next);
        Assert.False(pass.Output.Current);
        Assert.Equal(new VmHardwarePostprocessCamera1555Slice.LensUniforms(2, 1f / 6, new Vector4(1, 2, 4, 0), Vector4.Zero),
            pass.Uniforms);
        Assert.Equal(new[] { "lens", "pop" }, host.Groups);
    }

    [Fact]
    public void FxaaUsesLumaThenAntialiasingAndSelectsVersionByQualityChange()
    {
        var host = new Recorder();
        var camera = new VmHardwarePostprocessCamera1555Slice(host);
        camera.RenderFxaa(RenderView.ScreenViewport, VmHardwarePostprocessCamera1555Slice.FxaaQuality.None, 4);
        Assert.Empty(host.Passes);
        camera.RenderFxaa(RenderView.ScreenViewport, VmHardwarePostprocessCamera1555Slice.FxaaQuality.Low, 3.3f);
        Assert.Equal(2, host.Passes.Count);
        Assert.Equal("#define FXAA_LUMA_PASS\n", host.Passes[0].Shader.Defines);
        Assert.Equal(Filter.Nearest, host.Passes[0].First.Filter);
        Assert.Equal(Filter.Linear, host.Passes[1].First.Filter);
        Assert.All(host.Passes, pass => Assert.True(pass.Output.Next));
        Assert.Equal(new VmHardwarePostprocessCamera1555Slice.FxaaUniforms(new Vector2(1f / 160, 1f / 100)), host.Passes[1].Uniforms);
        Assert.Equal(330, host.Passes[1].Shader.Version);
        Assert.Equal("#define FXAA_QUALITY__PRESET 10\n#define FXAA_GATHER4_ALPHA 0\n", host.Passes[1].Shader.Defines);
        camera.RenderFxaa(RenderView.ScreenViewport, VmHardwarePostprocessCamera1555Slice.FxaaQuality.Extreme, 4);
        Assert.Equal(400, host.Passes[^1].Shader.Version);
        Assert.Equal("#define FXAA_QUALITY__PRESET 39\n#define FXAA_GATHER4_ALPHA 1\n", host.Passes[^1].Shader.Defines);
    }

    [Fact]
    public void CameraExposureBuildsFloorHalvedPyramidAndAdaptsAfterFirstFrame()
    {
        var host = new Recorder();
        var camera = new VmHardwarePostprocessCamera1555Slice(host);
        var options = new VmHardwarePostprocessCamera1555Slice.ExposureOptions(true, 0.35f, 0.4f, 1.3f, 0.05f);
        camera.RenderExposure(97, 65, RenderView, options with { BloomEnabled = false });
        Assert.Empty(host.Passes);
        camera.RenderExposure(97, 65, RenderView, options);
        Assert.Equal(new[] { 48, 24, 12, 6, 3, 1, 1 }, host.Passes.Select(pass => pass.Viewport.Width));
        Assert.Equal(new[] { 32, 16, 8, 4, 2, 1, 1 }, host.Passes.Select(pass => pass.Viewport.Height));
        Assert.Equal(new ExtractUniforms(RenderView.SceneScale, RenderView.SceneOffset), host.Passes[0].Uniforms);
        Assert.Equal(400, host.Passes[1].Shader.Version);
        Assert.Same(host.Passes[0].Output.Texture, host.Passes[1].First.Texture);
        var firstTarget = host.Passes[0].Output.Texture;
        Assert.Equal(PixelFormat.R32f, firstTarget!.Format);
        var final = host.Passes[^1];
        Assert.Equal(Blend.Replace, final.Blend);
        Assert.Equal(new VmHardwarePostprocessCamera1555Slice.ExposureCombineUniforms(0.35f, 0.4f, 1.3f, 0.05f), final.Uniforms);
        Assert.Same(camera.CameraTexture, final.Output.Texture);

        host.Passes.Clear();
        camera.RenderExposure(96, 64, RenderView, options);
        Assert.Same(firstTarget, host.Passes[0].Output.Texture);
        Assert.Equal(Blend.Alpha, host.Passes[^1].Blend);
        host.Passes.Clear();
        camera.RenderExposure(2, 2, RenderView, options);
        Assert.Equal(2, host.Passes.Count);
        Assert.Equal(Blend.Replace, host.Passes[^1].Blend);
        Assert.Same(camera.CameraTexture, host.Passes[^1].Output.Texture);
    }

    [Fact]
    public void ExposureTargetFeedsBloomWithoutReplacingTheCameraTexture()
    {
        var host = new Recorder();
        var camera = new VmHardwarePostprocessCamera1555Slice(host);
        camera.RenderExposure(20, 20, RenderView, new(true, 0.3f, 0.3f, 1, 0.1f));
        var cameraTexture = host.Passes[^1].Output.Texture;
        host.Passes.Clear();
        var bloom = new VmHardwarePostprocessBloom1554Slice(host);
        bloom.RenderBloom(20, 20, RenderView, new(true, true, false, 1), camera.CameraTexture);
        Assert.Same(cameraTexture, host.Passes[0].Second?.Texture);
    }

    private sealed class Recorder : Host
    {
        public List<Pass> Passes { get; } = [];
        public List<string> Groups { get; } = [];
        public void PushGroup(string name) => Groups.Add(name);
        public void PopGroup() => Groups.Add("pop");
        public void Draw(Pass pass) => Passes.Add(pass);
    }
}
