using System.Numerics;
using static HCDE.Client.VmHardwarePostprocessBloom1554Slice;

namespace HCDE.Client.Tests;

public class VmHardwarePostprocessBloom1554SliceTests
{
    private static readonly View RenderView = new(new Vector2(0.9f, 0.8f), new Vector2(0.1f, 0.2f),
        new Viewport(3, 4, 97, 65), new Viewport(0, 0, 120, 80));
    private static readonly BloomOptions Enabled = new(true, true, false, 1.4f);
    private static readonly Texture Exposure = new(1, 1, PixelFormat.Rgba16f);

    [Fact]
    public void BloomExtractsExposureThenBlursFourLevelsAndAddsToScene()
    {
        var host = new Recorder();
        var renderer = new VmHardwarePostprocessBloom1554Slice(host);
        renderer.RenderBloom(97, 65, RenderView, Enabled, Exposure);
        Assert.Equal(22, host.Passes.Count);
        var extract = host.Passes[0];
        Assert.Equal("shaders/pp/bloomextract.fp", extract.Shader.Path);
        Assert.Equal(new Viewport(0, 0, 25, 17), extract.Viewport);
        Assert.Equal(new Input(InputKind.Current, Filter.Linear), extract.First);
        Assert.Equal(new Input(InputKind.Texture, Filter.Nearest, Exposure), extract.Second);
        Assert.Equal(new ExtractUniforms(RenderView.SceneScale, RenderView.SceneOffset), extract.Uniforms);
        Assert.Same(extract.Output.Texture, host.Passes[1].First.Texture);
        Assert.Equal("#define BLUR_HORIZONTAL\n", host.Passes[1].Shader.Defines);
        Assert.Equal("#define BLUR_VERTICAL\n", host.Passes[2].Shader.Defines);
        Assert.NotSame(host.Passes[1].Output.Texture, host.Passes[1].First.Texture);
        Assert.Same(host.Passes[1].Output.Texture, host.Passes[2].First.Texture);
        Assert.Equal(Filter.Nearest, host.Passes[1].First.Filter);
        Assert.Equal(new[] { 13, 7, 4, 7, 13, 25 }, host.Passes.Skip(1).SkipLast(1)
            .Where(p => p.Shader.Path == "shaders/pp/bloomcombine.fp").Select(p => p.Viewport.Width));
        var last = host.Passes[^1];
        Assert.Equal(RenderView.SceneViewport, last.Viewport);
        Assert.Equal(Blend.Add, last.Blend);
        Assert.True(last.Output.Current);
        Assert.Equal(new[] { "bloom", "pop" }, host.Groups);
    }

    [Fact]
    public void MenuBlurUsesThreeLevelsAndGameInfoFallbackWithScreenViewport()
    {
        var host = new Recorder();
        var renderer = new VmHardwarePostprocessBloom1554Slice(host);
        renderer.RenderBlur(97, 65, RenderView, -1, 2);
        Assert.Equal(16, host.Passes.Count);
        Assert.Equal("shaders/pp/bloomcombine.fp", host.Passes[0].Shader.Path);
        Assert.Null(host.Passes[0].Second);
        Assert.Equal(7, host.Passes.Min(p => p.Viewport.Width));
        var weights = Assert.IsType<BlurUniforms>(host.Passes[1].Uniforms).SampleWeights.ToArray();
        var expected = new float[7];
        ComputeBlurSamples(expected, 2);
        Assert.Equal(expected, weights.Take(7));
        Assert.Equal(0, weights[7]);
        Assert.Equal(RenderView.ScreenViewport, host.Passes[^1].Viewport);
        Assert.Equal(Blend.Replace, host.Passes[^1].Blend);
        Assert.True(host.Passes[^1].Output.Current);
        Assert.Equal(new[] { "blur", "pop" }, host.Groups);
    }

    [Fact]
    public void EffectsSkipDisabledViewsAndResizeOnlyWhenSceneDimensionsChange()
    {
        var host = new Recorder();
        var renderer = new VmHardwarePostprocessBloom1554Slice(host);
        renderer.RenderBloom(9, 9, RenderView, Enabled with { SsaoDebug = true }, Exposure);
        renderer.RenderBloom(9, 9, RenderView, Enabled with { DefaultColormap = false }, Exposure);
        renderer.RenderBlur(9, 9, RenderView, 0, 2);
        renderer.RenderBlur(0, 9, RenderView, 2, 2);
        Assert.Empty(host.Passes);
        Assert.Empty(host.Groups);

        renderer.RenderBloom(9, 9, RenderView, Enabled, Exposure);
        Texture first = host.Passes[0].Output.Texture!;
        host.Passes.Clear();
        renderer.RenderBlur(9, 9, RenderView, 2, 0);
        Assert.Same(first, host.Passes[0].Output.Texture);
        host.Passes.Clear();
        renderer.RenderBloom(10, 9, RenderView, Enabled, Exposure);
        Assert.NotSame(first, host.Passes[0].Output.Texture);
        Assert.Equal(PixelFormat.Rgba16f, host.Passes[0].Output.Texture!.Format);
    }

    [Fact]
    public void GaussianSamplesAreNormalizedSymmetricAndOrdered()
    {
        float[] weights = new float[7];
        ComputeBlurSamples(weights, 1);
        Assert.Equal(1, weights.Sum(), 6);
        Assert.Equal(weights[1], weights[2]);
        Assert.Equal(weights[3], weights[4]);
        Assert.Equal(weights[5], weights[6]);
        Assert.True(weights[0] > weights[1] && weights[1] > weights[3] && weights[3] > weights[5]);
        Assert.Equal(MathF.Exp(-0.5f), weights[1] / weights[0], 6);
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
