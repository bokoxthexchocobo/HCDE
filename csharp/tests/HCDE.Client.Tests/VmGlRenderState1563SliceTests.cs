using System.Numerics;
using State = HCDE.Client.VmGlRenderState1563Slice;
using Xunit;

namespace HCDE.Client.Tests;

public class VmGlRenderState1563SliceTests
{
    [Fact]
    public void ShaderSelectsFogAndRemapsFallbackBuffers()
    {
        var host = new RenderHost();
        var state = new State(host)
        {
            TextureEnabled = false, AlphaThreshold = -1, PassType = 1, LightIndex = 130,
            BoneIndexBase = 66, FrameTime = 2000, FirstFrame = 500, ShaderTimer = 2,
            FogEnabled = 1, PackedFogColor = 0xff000000
        };
        Assert.True(state.ApplyShader());
        Assert.Equal((State.NoTextureShader, false, 1), host.Selection);
        Assert.Equal(3, host.Current.Values[State.Uniform.FogEnabled]);
        Assert.Equal(3f, host.Current.Values[State.Uniform.Timer]);
        Assert.Equal(2, host.Current.Values[State.Uniform.LightIndex]);
        Assert.Equal(2, host.Current.Values[State.Uniform.BoneIndexBase]);
        Assert.Equal(new[] { ((nuint)128, (nuint)64) }, host.LightBuffer.Bindings);

        state.SpecialEffect = 0;
        state.FogEnabled = 2;
        state.ApplyShader();
        Assert.Equal((0, 1), host.Effect);
        Assert.Equal(-3, host.Current.Values[State.Uniform.FogEnabled]);
        Assert.Single(host.LightBuffer.Bindings);

        host.PipelineCount = 2;
        host.BoneBuffer.UsesStorage = true;
        state.FogEnabled = 1;
        state.PackedFogColor = 0xff102030;
        state.ApplyShader();
        Assert.Equal(-3, host.Current.Values[State.Uniform.FogEnabled]);
        Assert.Equal(2, host.LightBuffer.Bindings.Count);
        Assert.Single(host.BoneBuffer.Bindings);
        Assert.Equal(66, host.Current.Values[State.Uniform.BoneIndexBase]);
    }

    [Fact]
    public void ShaderClearsCachedFeaturesAndMatricesOnce()
    {
        var host = new RenderHost();
        var state = new State(host)
        {
            GlowEnabled = true, GradientEnabled = true, SplitEnabled = true,
            ModelMatrixEnabled = true, TextureMatrixEnabled = true,
            ModelMatrix = Matrix4x4.CreateScale(2, 4, 8),
            TextureMatrix = Matrix4x4.CreateTranslation(3, 4, 5)
        };
        state.Data.GlowTopColor = Vector4.One;
        state.ApplyShader();
        Assert.Equal((State.MatrixUniform.Texture, state.TextureMatrix, false), host.Current.Matrices[0]);
        Assert.Equal((State.MatrixUniform.NormalModel, Matrix4x4.CreateScale(0.5f, 0.25f, 0.125f), false), host.Current.Matrices[2]);
        Assert.True(host.Current.Glow && host.Current.Gradient && host.Current.Split);
        Assert.Equal(Vector4.One, host.Current.Values[State.Uniform.GlowTopColor]);

        state.Reset();
        Assert.Null(state.ActiveShader);
        Assert.Equal(new Vector2(-1_000_000, 1_000_000), state.ClipSplit);
        state.ApplyShader();
        Assert.False(host.Current.Glow || host.Current.Gradient || host.Current.Split);
        Assert.Equal(Vector4.Zero, host.Current.Values[State.Uniform.GlowTopColor]);
        Assert.All(host.Current.Matrices.Skip(3), upload => Assert.Equal(Matrix4x4.Identity, upload.Item2));
        Assert.Equal(6, host.Current.Matrices.Count);

        host.Current.Values.Clear();
        state.ApplyShader();
        Assert.Equal(6, host.Current.Matrices.Count);
        Assert.False(host.Current.Values.ContainsKey(State.Uniform.GlowTopColor));
        Assert.False(host.Current.Values.ContainsKey(State.Uniform.GradientTopPlane));
        Assert.False(host.Current.Values.ContainsKey(State.Uniform.SplitTopPlane));
    }

    [Fact]
    public void ApplyFlushesDirtyStateThenBuffersBeforeShader()
    {
        var host = new RenderHost();
        var state = new State(host)
        {
            RenderStyle = 9, SplitEnabled = true, Vertices = host, Indices = host,
            FirstVertexOffset = 1, SecondVertexOffset = 2
        };
        state.SetMaterial(new State.MaterialBinding(new object(), 1, 2, 3));
        state.SetDepthBias(3, 4);
        state.Apply();
        Assert.Equal(new[] { "blend:9", "ClipDistance3:True", "ClipDistance4:True", "material:3",
            "PolygonOffsetFill:True", "offset:3,4", "vertex:1,2", "index", "shader" }, host.Events);

        host.Events.Clear();
        state.Apply();
        Assert.Equal(new[] { "shader" }, host.Events);

        host.Events.Clear();
        state.SplitEnabled = false;
        state.SetDepthBias(0, 0);
        state.Indices = null;
        state.SecondVertexOffset = 3;
        state.Apply();
        Assert.Equal(new[] { "ClipDistance3:False", "ClipDistance4:False", "PolygonOffsetFill:False",
            "offset:0,0", "vertex:1,3", "shader" }, host.Events);
    }

    private sealed class RenderHost : State.Host, State.VertexBuffer, State.IndexBuffer
    {
        public readonly List<string> Events = [];
        public readonly DataBuffer LightBuffer = new();
        public readonly DataBuffer BoneBuffer = new();
        public readonly Shader Current = new();
        public (int, bool, int) Selection;
        public (int, int) Effect;
        public uint DefaultRenderStyle => 0;
        public int FogMode => 3;
        public int PipelineCount { get; set; } = 1;
        public State.DataBuffer Lights => LightBuffer;
        public State.DataBuffer Bones => BoneBuffer;

        public State.Shader BindEffect(int effect, int pass)
        {
            Effect = (effect, pass);
            Events.Add("effect");
            return Current;
        }

        public State.Shader GetShader(int effect, bool alphaTest, int pass)
        {
            Selection = (effect, alphaTest, pass);
            Events.Add("shader");
            return Current;
        }

        public int GetTextureModeAndFlags(int temporaryMode) => temporaryMode;
        public void SetAttribute(State.Attribute attribute, Vector4 value) { }
        public void ApplyBlendMode(uint style) => Events.Add($"blend:{style}");
        public void SetCapability(State.Capability capability, bool enabled) => Events.Add($"{capability}:{enabled}");
        public void ApplyMaterial(State.MaterialBinding binding) => Events.Add($"material:{binding.OverrideShader}");
        public void PolygonOffset(float factor, float units) => Events.Add($"offset:{factor},{units}");
        public void Bind(int firstOffset, int secondOffset) => Events.Add($"vertex:{firstOffset},{secondOffset}");
        public void Bind() => Events.Add("index");
    }

    private sealed class DataBuffer : State.DataBuffer
    {
        public List<(nuint, nuint)> Bindings { get; } = [];
        public bool UsesStorage { get; set; }
        public (int, nuint, nuint) GetBinding(int index) => (index % 64, (nuint)(index / 64 * 64), 64);
        public void BindRange(nuint start, nuint size) => Bindings.Add((start, size));
    }

    private sealed class Shader : State.Shader
    {
        public bool Glow { get; set; }
        public bool Gradient { get; set; }
        public bool Split { get; set; }
        public bool TextureMatrix { get; set; }
        public bool ModelMatrix { get; set; }
        public Dictionary<State.Uniform, object> Values { get; } = [];
        public List<(State.MatrixUniform, Matrix4x4, bool)> Matrices { get; } = [];
        public void Bind() { }
        public void Set(State.Uniform uniform, int value) => Values[uniform] = value;
        public void Set(State.Uniform uniform, float value) => Values[uniform] = value;
        public void Set(State.Uniform uniform, Vector2 value) => Values[uniform] = value;
        public void Set(State.Uniform uniform, Vector4 value) => Values[uniform] = value;
        public void UploadMatrix(State.MatrixUniform uniform, Matrix4x4 values, bool transpose)
            => Matrices.Add((uniform, values, transpose));
    }
}
