using System.Buffers.Binary;
using System.Numerics;
using static HCDE.Client.VmHardwarePostprocessBloom1554Slice;
using static HCDE.Client.VmHardwarePostprocessLighting1556Slice;

namespace HCDE.Client.Tests;

public class VmHardwarePostprocessLighting1556SliceTests
{
    private static readonly View Scene = new(new Vector2(0.8f), new Vector2(0.1f),
        new Viewport(2, 4, 81, 45), new Viewport(0, 0, 96, 60));
    private static readonly AmbientOptions Ambient = new(AmbientQuality.High, false, 0, 4, 0.25f, 8, 2, 1.5f, 2);

    [Fact]
    public void ColormapSkipsIdentityFlashAndAppliesSpecialRange()
    {
        var host = new Recorder();
        var renderer = new VmHardwarePostprocessLighting1556Slice(host);
        var maps = new VmSpecialColormap1397Slice();
        maps.Add(new Vector3(0.1f, 0.2f, 0.3f), new Vector3(0.5f, 0.6f, 0.7f));
        renderer.RenderColormap(Scene.ScreenViewport, 0, 1, maps.Maps);
        Assert.Empty(host.Passes);
        renderer.RenderColormap(Scene.ScreenViewport, 0, 0.5f, maps.Maps);
        renderer.RenderColormap(Scene.ScreenViewport, 1, 0.75f, maps.Maps);
        Assert.Equal(new ColormapUniforms(new Vector4(0, 0, 0, 0.5f), new Vector4(0, 0, 0, 1)), host.Passes[0].Uniforms);
        Assert.Equal(new ColormapUniforms(new Vector4(maps.Maps[0].Start, 0.75f), new Vector4(maps.Maps[0].End - maps.Maps[0].Start, 0)),
            host.Passes[1].Uniforms);
        Assert.All(host.Passes, pass => Assert.True(pass.Output.Next));
    }

    [Fact]
    public void PaletteLutUsesNativeRgbPackingAndSurvivesLevelOverride()
    {
        var host = new Recorder();
        var renderer = new VmHardwarePostprocessLighting1556Slice(host);
        var palette = new uint[256];
        palette[255] = 0xffffff;
        palette[1] = 0xff0000;
        renderer.RenderTonemap(Scene.ScreenViewport, Tonemap.Reinhard, Tonemap.Palette, palette, false, 2);
        Assert.Equal("#define REINHARD\n", host.Passes[0].Shader.Defines);
        Assert.Null(host.Passes[0].Second);
        renderer.RenderTonemap(Scene.ScreenViewport, Tonemap.None, Tonemap.Palette, [], false, 2);
        var lookup = host.Passes[1].Second!.Value.Texture!;
        Assert.Equal(PixelFormat.Rgba8, lookup.Format);
        Assert.Equal((512, 512), (lookup.Width, lookup.Height));
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, lookup.Data.Span[..4].ToArray());
        int redOffset = (63 * 64 * 64) * 4;
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, lookup.Data.Span.Slice(redOffset, 4).ToArray());
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, lookup.Data.Span[^4..].ToArray());
        renderer.RenderTonemap(Scene.ScreenViewport, Tonemap.None, Tonemap.Palette, [], false, 2);
        Assert.Same(lookup, host.Passes[2].Second?.Texture);
    }

    [Fact]
    public void AmbientOcclusionBindsMultisampleInputsAndBlendsToSceneColor()
    {
        var host = new Recorder();
        var renderer = new VmHardwarePostprocessLighting1556Slice(host);
        renderer.RenderAmbientOcclusion(81, 45, Scene, 2, 4, 100, Ambient);
        Assert.Equal(5, host.Passes.Count);
        var depth = host.Passes[0];
        var occlude = host.Passes[1];
        var last = host.Passes[^1];
        Assert.Equal(new Viewport(0, 0, 41, 23), depth.Viewport);
        Assert.Equal(InputKind.SceneDepth, depth.First.Kind);
        Assert.Equal(InputKind.SceneColor, depth.Second?.Kind);
        Assert.Equal(PixelFormat.R32f, depth.Output.Texture!.Format);
        Assert.Contains("#define MULTISAMPLE", depth.Shader.Defines);
        Assert.Equal(new LinearDepthUniforms(0, 1f / 100 - 1f / 4, 0.25f, 1, 0, Scene.SceneScale, Scene.SceneOffset), depth.Uniforms);
        Assert.Contains("#define NUM_DIRECTIONS 8.0", occlude.Shader.Defines);
        Assert.Same(depth.Output.Texture, occlude.First.Texture);
        Assert.Equal(InputKind.SceneNormal, occlude.Second?.Kind);
        Assert.True(occlude.Third?.Repeat);
        var noise = occlude.Third!.Value.Texture!;
        Assert.Equal(PixelFormat.Rgba16Snorm, noise.Format);
        Assert.Equal(128, noise.Data.Length);
        Assert.InRange(BinaryPrimitives.ReadInt16LittleEndian(noise.Data.Span), 23169, short.MaxValue);
        Assert.Same(host.Passes[2].Output.Texture, host.Passes[3].First.Texture);
        Assert.Equal(Scene.SceneViewport, last.Viewport);
        Assert.Equal(Blend.Alpha, last.Blend);
        Assert.True(last.Output.SceneColor);
        Assert.False(last.Output.Current);
        Assert.Equal(InputKind.SceneFog, last.Second?.Kind);
        Assert.Equal(new[] { "ssao", "pop" }, host.Groups);
    }

    [Fact]
    public void AmbientDebugShowsNormalsWithoutBlurAndReusesTargets()
    {
        var host = new Recorder();
        var renderer = new VmHardwarePostprocessLighting1556Slice(host);
        renderer.RenderAmbientOcclusion(81, 45, Scene, 2, 4, 100, Ambient with { LevelDisabled = true });
        Assert.Empty(host.Passes);
        var options = Ambient with { DebugMode = 4, Samples = 1, Quality = AmbientQuality.Low };
        renderer.RenderAmbientOcclusion(81, 45, Scene, 2, 4, 100, options);
        Assert.Equal(3, host.Passes.Count);
        Assert.Equal(InputKind.SceneNormal, host.Passes[^1].First.Kind);
        Assert.Equal(Blend.Replace, host.Passes[^1].Blend);
        var depth = host.Passes[0].Output.Texture;
        var noise = host.Passes[1].Third!.Value.Texture!;
        host.Passes.Clear();
        renderer.RenderAmbientOcclusion(81, 45, Scene, 2, 4, 100, options with { Quality = AmbientQuality.Medium });
        Assert.Same(depth, host.Passes[0].Output.Texture);
        Assert.NotSame(noise, host.Passes[1].Third?.Texture);
        Assert.Contains("#define NUM_DIRECTIONS 4.0", host.Passes[1].Shader.Defines);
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
