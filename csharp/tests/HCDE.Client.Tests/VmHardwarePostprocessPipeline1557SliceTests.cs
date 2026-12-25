using System.Buffers.Binary;
using System.Numerics;
using HCDE.Playsim;
using static HCDE.Client.VmHardwarePostprocessBloom1554Slice;
using static HCDE.Client.VmHardwarePostprocessPipeline1557Slice;
using Camera = HCDE.Client.VmHardwarePostprocessCamera1555Slice;
using Lighting = HCDE.Client.VmHardwarePostprocessLighting1556Slice;

namespace HCDE.Client.Tests;

public class VmHardwarePostprocessPipeline1557SliceTests
{
    private static readonly Viewport Screen = new(0, 0, 80, 60);

    [Fact]
    public void DitherRanksAndShadowMapTargetMatchTheNativePass()
    {
        var host = new Recorder();
        var pipeline = new VmHardwarePostprocessPipeline1557Slice(host);
        Assert.Equal((8, 8, PixelFormat.R32f), (pipeline.Dither.Width, pipeline.Dither.Height, pipeline.Dither.Format));
        Assert.Equal(1f / 128, BinaryPrimitives.ReadSingleLittleEndian(pipeline.Dither.Data.Span));
        Assert.Equal(0.2578125f, BinaryPrimitives.ReadSingleLittleEndian(pipeline.Dither.Data.Span[4..]));
        Assert.Equal(0.7421875f, BinaryPrimitives.ReadSingleLittleEndian(pipeline.Dither.Data.Span[^4..]));
        pipeline.UpdateShadowMap(512, 9, 15);
        var pass = Assert.Single(host.Passes);
        Assert.True(pass.ShadowMapBuffers);
        Assert.True(pass.Output.ShadowMap);
        Assert.Equal(InputKind.None, pass.First.Kind);
        Assert.Equal(new Viewport(0, 0, 512, 15), pass.Viewport);
        Assert.Equal(new ShadowUniforms(512, 9), pass.Uniforms);
        Assert.Equal(new[] { "shadowmap", "pop" }, host.Groups);
    }

    [Fact]
    public void CustomShaderPacksAlignedUniformsAndConvertsBgraTextureOnce()
    {
        var host = new Recorder { Vulkan = true };
        var pipeline = new VmHardwarePostprocessPipeline1557Slice(host);
        var values = new Dictionary<string, VmPostShader1254.Uniform>
        {
            ["gain"] = Uniform(UniformKind.Float, 1.5),
            ["tint"] = Uniform(UniformKind.Vec3, 2, 3, 4),
            ["mode"] = Uniform(UniformKind.Int, 15),
            ["InputTime"] = Uniform(UniformKind.Float, 0)
        };
        var state = new VmPostShader1254.Shader { Name = "custom", Enabled = true, Uniforms = values };
        var shader = new CustomShader(state, "shaders/custom.fp", "scene", new Dictionary<string, string> { ["Noise"] = "sample" });
        pipeline.RunCustom([shader], "other", true, Screen);
        Assert.Empty(host.Passes);
        pipeline.RunCustom([shader], "scene", true, Screen);
        var pass = Assert.Single(host.Passes);
        Assert.Contains("layout(binding=1) uniform sampler2D Noise;", pass.Shader.Defines);
        Assert.Contains("layout(binding=2) uniform sampler2D LastInputTexture;", pass.Shader.Defines);
        Assert.Contains("layout(location=0) out vec4 FragColor;", pass.Shader.Defines);
        var uniforms = Assert.IsType<PackedUniforms>(pass.Uniforms);
        Assert.Equal(new[] { 0, 16, 28, 32, 36 }, uniforms.Fields.Select(field => field.Offset));
        Assert.Equal(48, uniforms.Data.Length);
        Assert.Equal(4f, BinaryPrimitives.ReadSingleLittleEndian(uniforms.Data.Span[24..]));
        Assert.Equal(15, BinaryPrimitives.ReadInt32LittleEndian(uniforms.Data.Span[32..]));
        Assert.Equal(3f, BinaryPrimitives.ReadSingleLittleEndian(uniforms.Data.Span[36..]));
        var texture = pass.AdditionalInputs![1].Texture!;
        Assert.Equal(new byte[] { 3, 2, 1, 4 }, texture.Data.ToArray());
        Assert.True(pass.AdditionalInputs[1].Repeat);
        var scripted = new VmPostShader1254();
        scripted.Shaders.Add(state);
        scripted.SetUniform1i("custom", "mode", 22);
        pipeline.RunCustom([shader], "scene", true, Screen);
        Assert.Same(texture, host.Passes[1].AdditionalInputs![1].Texture);
        Assert.Equal(22, BinaryPrimitives.ReadInt32LittleEndian(Assert.IsType<PackedUniforms>(host.Passes[1].Uniforms).Data.Span[32..]));
    }

    [Fact]
    public void CustomHistoryUsesPreviousCopySwapsAndResizesOnlyForValidViewport()
    {
        var host = new Recorder();
        var pipeline = new VmHardwarePostprocessPipeline1557Slice(host);
        var shader = MakeShader("scene");
        pipeline.UpdateLastInputTexture();
        Texture first = Assert.Single(host.Copies);
        Assert.Same(first, pipeline.LastInput);
        pipeline.RunCustom([shader], "scene", true, Screen);
        Assert.Same(first, host.Passes[^1].AdditionalInputs![1].Texture);
        Assert.Equal((80, 60), pipeline.LastValidSize);
        pipeline.UpdateLastInputTexture();
        Assert.NotSame(first, pipeline.LastInput);
        pipeline.UpdateLastInputTexture();
        Assert.Same(first, pipeline.LastInput);
        host.CurrentViewport = new Viewport(0, 0, 0, 0);
        pipeline.UpdateLastInputTexture();
        Assert.Equal(3, host.Copies.Count);
        host.CurrentViewport = new Viewport(0, 0, 40, 30);
        pipeline.UpdateLastInputTexture();
        Assert.NotSame(first, pipeline.LastInput);
        Assert.Equal(40, pipeline.LastInput!.Width);
    }

    [Fact]
    public void PipelineOrdersExposureCustomBloomAndFinalSceneHistory()
    {
        var host = new Recorder();
        var pipeline = new VmHardwarePostprocessPipeline1557Slice(host);
        var frame = new Frame(new View(Vector2.One, Vector2.Zero, Screen, Screen), 80, 60, new(true, true, false, 1),
            new Camera.ExposureOptions(true, 0.35f, 0.35f, 1.3f, 0.05f), Lighting.Tonemap.None, Lighting.Tonemap.Linear,
            0, 0.5f, new Camera.LensOptions(true, 0.1f, 0.1f, 1.1f), Camera.FxaaQuality.Low, 4, true,
            [MakeShader("beforebloom"), MakeShader("scene")]);
        pipeline.Pass1(frame);
        pipeline.Pass2(frame, [], false, 2, []);
        Assert.Equal(new[] { "exposure", "beforebloom", "bloom", "tonemap", "colormap", "lens", "fxaa", "scene" },
            host.Groups.Where(group => group != "pop"));
        Assert.Equal("scene.fp", host.Passes[^1].Shader.Path);
        Assert.Same(pipeline.LastInput, Assert.Single(host.Copies));
    }

    private static CustomShader MakeShader(string target) =>
        new(new VmPostShader1254.Shader { Name = target, Enabled = true }, target + ".fp", target, new Dictionary<string, string>());

    private static VmPostShader1254.Uniform Uniform(UniformKind kind, double x, double y = 0, double z = 0, double w = 0) =>
        new() { Type = (int)kind, Values = [x, y, z, w] };

    private sealed class Recorder : PipelineHost
    {
        private readonly object _textureIdentity = new();
        public bool Vulkan { get; init; }
        public Viewport CurrentViewport { get; set; } = Screen;
        public Clock Time => new(0.1f, 3, 2);
        public List<Pass> Passes { get; } = [];
        public List<string> Groups { get; } = [];
        public List<Texture> Copies { get; } = [];
        public void PushGroup(string name) => Groups.Add(name);
        public void PopGroup() => Groups.Add("pop");
        public void Draw(Pass pass)
        {
            Passes.Add(pass);
            CurrentViewport = pass.Viewport;
        }
        public TextureSource? FindTexture(string name) => name == "sample" ? new(_textureIdentity, 1, 1, new byte[] { 1, 2, 3, 4 }) : null;
        public bool HasTextureBackend(Texture texture) => Copies.Contains(texture);
        public void CopyToTexture(Texture texture) => Copies.Add(texture);
    }
}
