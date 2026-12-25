using System.Numerics;

namespace HCDE.Client;

public sealed class VmGlRenderState1563Slice(VmGlRenderState1563Slice.Host host)
{
    public const int NoTextureShader = 6;
    public enum Capability { ClipDistance3, ClipDistance4, PolygonOffsetFill }
    public enum Attribute { Color, Normal }
    public enum MatrixUniform { Texture, Model, NormalModel }
    public enum Uniform
    {
        Desaturation, FogEnabled, TextureMode, LightParameters, FogColor, ObjectColor,
        DynamicLightColor, InterpolationFactor, Timer, AlphaThreshold, LightIndex, BoneIndexBase,
        ClipSplit, SpecularMaterial, AddColor, TextureAddColor, TextureModulateColor,
        TextureBlendColor, DetailParameters, NpotEmulation, GlowTopColor, GlowBottomColor,
        GlowTopPlane, GlowBottomPlane, ObjectColor2, GradientTopPlane, GradientBottomPlane,
        SplitTopPlane, SplitBottomPlane
    }

    public interface Shader
    {
        bool Glow { get; set; }
        bool Gradient { get; set; }
        bool Split { get; set; }
        bool TextureMatrix { get; set; }
        bool ModelMatrix { get; set; }
        void Bind();
        void Set(Uniform uniform, int value);
        void Set(Uniform uniform, float value);
        void Set(Uniform uniform, Vector2 value);
        void Set(Uniform uniform, Vector4 value);
        void UploadMatrix(MatrixUniform uniform, Matrix4x4 values, bool transpose);
    }

    public interface VertexBuffer { void Bind(int firstOffset, int secondOffset); }
    public interface IndexBuffer { void Bind(); }
    public interface DataBuffer
    {
        bool UsesStorage { get; }
        (int Index, nuint Start, nuint Size) GetBinding(int index);
        void BindRange(nuint start, nuint size);
    }

    public interface Host
    {
        uint DefaultRenderStyle { get; }
        int FogMode { get; }
        int PipelineCount { get; }
        DataBuffer Lights { get; }
        DataBuffer Bones { get; }
        Shader BindEffect(int effect, int pass);
        Shader GetShader(int effect, bool alphaTest, int pass);
        int GetTextureModeAndFlags(int temporaryMode);
        void SetAttribute(Attribute attribute, Vector4 value);
        void ApplyBlendMode(uint style);
        void SetCapability(Capability capability, bool enabled);
        void ApplyMaterial(MaterialBinding binding);
        void PolygonOffset(float factor, float units);
    }

    public readonly record struct MaterialBinding(object? Material, int ClampMode, int Translation, int OverrideShader);

    public sealed class Stream
    {
        public Vector4 VertexColor = Vector4.One;
        public Vector4 VertexNormal;
        public float Desaturation, Interpolation;
        public Vector4 FogColor = Vector4.One, ObjectColor = Vector4.One;
        public Vector4 ObjectColor2, AddColor, TextureAddColor, TextureModulateColor, TextureBlendColor;
        public Vector4 DynamicLightColor = new(0, 0, 0, 1);
        public Vector4 Detail, GlowTopColor, GlowBottomColor, GlowTopPlane, GlowBottomPlane;
        public Vector4 GradientTopPlane, GradientBottomPlane, SplitTopPlane, SplitBottomPlane;
        public Vector2? NpotEmulation;
    }

    public Stream Data { get; private set; } = new();
    public Shader? ActiveShader { get; private set; }
    public bool TextureEnabled = true;
    public bool GlowEnabled, GradientEnabled, SplitEnabled, TextureMatrixEnabled, ModelMatrixEnabled;
    public int SpecialEffect = -1;
    public int EffectState, PassType, FogEnabled, TemporaryTextureMode;
    public uint PackedFogColor = uint.MaxValue;
    public int LightIndex = -1, BoneIndexBase = -1;
    public float AlphaThreshold = 0.5f;
    public float Glossiness, SpecularLevel, ShaderTimer;
    public ulong FrameTime, FirstFrame;
    public Vector4 LightParameters = new(0, 0, 0, -1);
    public Vector2 ClipSplit = new(-1_000_000, 1_000_000);
    public Matrix4x4 TextureMatrix = Matrix4x4.Identity, ModelMatrix = Matrix4x4.Identity;
    public uint RenderStyle = host.DefaultRenderStyle;
    public int SourceBlend = -1, DestinationBlend = -1, BlendEquation = -1;
    public bool AlphaTest, LastDepthClamp = true;
    public VertexBuffer? Vertices;
    public IndexBuffer? Indices;
    public int FirstVertexOffset, SecondVertexOffset;

    private uint appliedStyle = host.DefaultRenderStyle;
    private bool appliedSplit;
    private MaterialBinding material;
    private bool materialChanged;
    private float biasFactor, biasUnits;
    private bool biasChanged;
    private VertexBuffer? currentVertices;
    private IndexBuffer? currentIndices;
    private int currentFirstOffset, currentSecondOffset;
    private nuint lastLightStart = nuint.MaxValue, lastBoneStart = nuint.MaxValue;

    public void Reset()
    {
        TextureEnabled = true;
        GradientEnabled = GlowEnabled = SplitEnabled = ModelMatrixEnabled = TextureMatrixEnabled = false;
        FogEnabled = EffectState = PassType = 0;
        SpecialEffect = -1;
        PackedFogColor = uint.MaxValue;
        Data = new Stream { VertexNormal = Data.VertexNormal, NpotEmulation = Data.NpotEmulation.HasValue ? Vector2.Zero : null };
        AlphaThreshold = 0.5f;
        LightParameters = new(0, 0, 0, -1);
        LightIndex = BoneIndexBase = -1;
        RenderStyle = appliedStyle = host.DefaultRenderStyle;
        material = new(null, 0, 0, -1);
        biasFactor = biasUnits = 0;
        materialChanged = biasChanged = false;
        Vertices = currentVertices = null;
        Indices = currentIndices = null;
        FirstVertexOffset = SecondVertexOffset = currentFirstOffset = 0;
        Glossiness = SpecularLevel = ShaderTimer = 0;
        SourceBlend = DestinationBlend = BlendEquation = -1;
        AlphaTest = false;
        LastDepthClamp = true;
        TextureMatrix = ModelMatrix = Matrix4x4.Identity;
        ClipSplit = new(-1_000_000, 1_000_000);
        ActiveShader = null;
    }

    public void SetMaterial(MaterialBinding binding)
    {
        material = binding;
        materialChanged = true;
    }

    public void SetDepthBias(float factor, float units)
    {
        biasFactor = factor;
        biasUnits = units;
        biasChanged = true;
    }

    public bool ApplyShader()
    {
        Shader shader;
        if (SpecialEffect > -1)
        {
            shader = host.BindEffect(SpecialEffect, PassType);
            ActiveShader = shader;
        }
        else
        {
            shader = host.GetShader(TextureEnabled ? EffectState : NoTextureShader, AlphaThreshold >= 0, PassType);
            ActiveShader = shader;
            shader.Bind();
        }

        int fog = FogEnabled switch
        {
            0 => 0,
            2 => -3,
            _ => (PackedFogColor & 0xffffff) == 0 ? host.FogMode : -host.FogMode
        };

        host.SetAttribute(Attribute.Color, Data.VertexColor);
        host.SetAttribute(Attribute.Normal, Data.VertexNormal);
        shader.Set(Uniform.Desaturation, Data.Desaturation);
        shader.Set(Uniform.FogEnabled, fog);
        shader.Set(Uniform.TextureMode, host.GetTextureModeAndFlags(TemporaryTextureMode));
        shader.Set(Uniform.LightParameters, LightParameters);
        shader.Set(Uniform.FogColor, Data.FogColor);
        shader.Set(Uniform.ObjectColor, Data.ObjectColor);
        shader.Set(Uniform.DynamicLightColor, Data.DynamicLightColor);
        shader.Set(Uniform.InterpolationFactor, Data.Interpolation);
        shader.Set(Uniform.Timer, (float)((double)unchecked(FrameTime - FirstFrame) * ShaderTimer / 1000));
        shader.Set(Uniform.AlphaThreshold, AlphaThreshold);
        shader.Set(Uniform.LightIndex, -1);
        shader.Set(Uniform.BoneIndexBase, -1);
        shader.Set(Uniform.ClipSplit, ClipSplit);
        shader.Set(Uniform.SpecularMaterial, new Vector2(Glossiness, SpecularLevel));
        shader.Set(Uniform.AddColor, Data.AddColor);
        shader.Set(Uniform.TextureAddColor, Data.TextureAddColor);
        shader.Set(Uniform.TextureModulateColor, Data.TextureModulateColor);
        shader.Set(Uniform.TextureBlendColor, Data.TextureBlendColor);
        shader.Set(Uniform.DetailParameters, Data.Detail);
        if (Data.NpotEmulation is Vector2 npot)
            shader.Set(Uniform.NpotEmulation, npot);

        if (GlowEnabled || shader.Glow)
        {
            shader.Set(Uniform.GlowTopColor, Data.GlowTopColor);
            shader.Set(Uniform.GlowBottomColor, Data.GlowBottomColor);
            shader.Set(Uniform.GlowTopPlane, Data.GlowTopPlane);
            shader.Set(Uniform.GlowBottomPlane, Data.GlowBottomPlane);
            shader.Glow = GlowEnabled;
        }

        if (GradientEnabled || shader.Gradient)
        {
            shader.Set(Uniform.ObjectColor2, Data.ObjectColor2);
            shader.Set(Uniform.GradientTopPlane, Data.GradientTopPlane);
            shader.Set(Uniform.GradientBottomPlane, Data.GradientBottomPlane);
            shader.Gradient = GradientEnabled;
        }

        if (SplitEnabled || shader.Split)
        {
            shader.Set(Uniform.SplitTopPlane, Data.SplitTopPlane);
            shader.Set(Uniform.SplitBottomPlane, Data.SplitBottomPlane);
            shader.Split = SplitEnabled;
        }

        if (TextureMatrixEnabled)
        {
            MatrixToGl(shader, MatrixUniform.Texture, TextureMatrix);
            shader.TextureMatrix = true;
        }
        else if (shader.TextureMatrix)
        {
            shader.TextureMatrix = false;
            MatrixToGl(shader, MatrixUniform.Texture, Matrix4x4.Identity);
        }

        if (ModelMatrixEnabled)
        {
            MatrixToGl(shader, MatrixUniform.Model, ModelMatrix);
            MatrixToGl(shader, MatrixUniform.NormalModel, NormalMatrix(ModelMatrix));
            shader.ModelMatrix = true;
        }
        else if (shader.ModelMatrix)
        {
            shader.ModelMatrix = false;
            MatrixToGl(shader, MatrixUniform.Model, Matrix4x4.Identity);
            MatrixToGl(shader, MatrixUniform.NormalModel, Matrix4x4.Identity);
        }

        shader.Set(Uniform.LightIndex, ApplyDataBuffer(host.Lights, LightIndex, ref lastLightStart));
        shader.Set(Uniform.BoneIndexBase, ApplyDataBuffer(host.Bones, BoneIndexBase, ref lastBoneStart));
        return true;
    }

    private int ApplyDataBuffer(DataBuffer buffer, int index, ref nuint lastStart)
    {
        if (!buffer.UsesStorage && index >= 0)
        {
            var binding = buffer.GetBinding(index);
            if (binding.Start != lastStart || host.PipelineCount > 1)
            {
                lastStart = binding.Start;
                buffer.BindRange(binding.Start, binding.Size);
            }
            return binding.Index;
        }
        return index;
    }

    private static void MatrixToGl(Shader shader, MatrixUniform uniform, Matrix4x4 matrix)
        => shader.UploadMatrix(uniform, matrix, transpose: false);

    private static Matrix4x4 NormalMatrix(Matrix4x4 matrix)
    {
        // The rows of Matrix4x4 carry the columns of the native OpenGL matrix.
        double a = matrix.M11, b = matrix.M12, c = matrix.M13;
        double d = matrix.M21, e = matrix.M22, f = matrix.M23;
        double g = matrix.M31, h = matrix.M32, i = matrix.M33;
        double first = e * i - f * h;
        double second = f * g - i * d;
        double third = d * h - e * g;
        double scale = 1 / (a * first + b * second + c * third);
        return new Matrix4x4(
            (float)(first * scale), (float)(second * scale), (float)(third * scale), 0,
            (float)((c * h - b * i) * scale), (float)((a * i - c * g) * scale), (float)((b * g - h * a) * scale), 0,
            (float)((b * f - e * c) * scale), (float)((c * d - a * f) * scale), (float)((a * e - d * b) * scale), 0,
            0, 0, 0, 1);
    }

    public void ApplyState()
    {
        if (RenderStyle != appliedStyle)
        {
            host.ApplyBlendMode(RenderStyle);
            appliedStyle = RenderStyle;
        }

        if (SplitEnabled != appliedSplit)
        {
            host.SetCapability(Capability.ClipDistance3, SplitEnabled);
            host.SetCapability(Capability.ClipDistance4, SplitEnabled);
            appliedSplit = SplitEnabled;
        }

        if (materialChanged)
        {
            host.ApplyMaterial(material);
            materialChanged = false;
        }

        if (biasChanged)
        {
            host.SetCapability(Capability.PolygonOffsetFill, biasFactor != 0 || biasUnits != 0);
            host.PolygonOffset(biasFactor, biasUnits);
            biasChanged = false;
        }
    }

    public void ApplyBuffers()
    {
        if (!ReferenceEquals(Vertices, currentVertices) || FirstVertexOffset != currentFirstOffset ||
            SecondVertexOffset != currentSecondOffset)
        {
            var vertices = Vertices ?? throw new InvalidOperationException("A vertex buffer is required to apply new vertex bindings.");
            vertices.Bind(FirstVertexOffset, SecondVertexOffset);
            currentVertices = vertices;
            currentFirstOffset = FirstVertexOffset;
            currentSecondOffset = SecondVertexOffset;
        }
        if (!ReferenceEquals(Indices, currentIndices))
        {
            Indices?.Bind();
            currentIndices = Indices;
        }
    }

    public void Apply()
    {
        ApplyState();
        ApplyBuffers();
        ApplyShader();
    }
}
