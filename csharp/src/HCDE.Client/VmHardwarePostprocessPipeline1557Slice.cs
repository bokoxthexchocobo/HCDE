using System.Buffers.Binary;
using System.Text;
using HCDE.Playsim;
using static HCDE.Client.VmHardwarePostprocessBloom1554Slice;
using Camera = HCDE.Client.VmHardwarePostprocessCamera1555Slice;
using Lighting = HCDE.Client.VmHardwarePostprocessLighting1556Slice;
using SpecialMap = HCDE.Client.VmSpecialColormap1397Slice.SpecialMap;

namespace HCDE.Client;

/// <summary>Runs the post-processing pipeline and binds custom shader resources.</summary>
public sealed class VmHardwarePostprocessPipeline1557Slice(VmHardwarePostprocessPipeline1557Slice.PipelineHost host)
{
    public enum UniformKind { Undefined, Int, Float, Vec2, Vec3, Vec4 }
    public readonly record struct UniformField(string Name, UniformKind Kind, int Offset);
    public sealed record PackedUniforms(IReadOnlyList<UniformField> Fields, ReadOnlyMemory<byte> Data) : Uniforms;
    public sealed record ShadowUniforms(float Quality, int NodesCount) : Uniforms;
    public sealed record TextureSource(object Identity, int Width, int Height, ReadOnlyMemory<byte> Bgra);
    public readonly record struct Clock(float Delta, float Real, float Game);
    public sealed record CustomShader(VmPostShader1254.Shader State, string Path, string Target,
        IReadOnlyDictionary<string, string> Textures);
    public sealed record Frame(View View, int Width, int Height, BloomOptions Bloom, Camera.ExposureOptions Exposure,
        Lighting.Tonemap LevelTonemap, Lighting.Tonemap GlobalTonemap, int FixedColormap, float Flash, Camera.LensOptions Lens,
        Camera.FxaaQuality Fxaa, float GlslVersion, bool CustomEnabled, IReadOnlyList<CustomShader> CustomShaders);

    public interface PipelineHost : Host
    {
        bool Vulkan { get; }
        Viewport CurrentViewport { get; }
        Clock Time { get; }
        TextureSource? FindTexture(string name);
        bool HasTextureBackend(Texture texture);
        void CopyToTexture(Texture texture);
    }

    private static readonly Shader ShadowShader = new("shaders/pp/shadowmap.fp");
    private static readonly Input CurrentLinear = new(InputKind.Current, Filter.Linear);
    private static readonly Output Next = new(null, Next: true);
    private readonly VmHardwarePostprocessBloom1554Slice _bloom = new(host);
    private readonly Camera _camera = new(host);
    private readonly Lighting _lighting = new(host);
    private ShaderInstance[] _shaders = [];
    private Texture? _lastInput;
    private Texture? _historyWrite;
    public Texture Dither { get; } = CreateDitherTexture();
    public (int Width, int Height) LastValidSize { get; private set; }
    public Texture? LastInput => _lastInput;

    public void Pass1(Frame frame)
    {
        _camera.RenderExposure(frame.Width, frame.Height, frame.View, frame.Exposure);
        RunCustom(frame.CustomShaders, "beforebloom", frame.CustomEnabled, frame.View.ScreenViewport);
        _bloom.RenderBloom(frame.Width, frame.Height, frame.View, frame.Bloom, _camera.CameraTexture);
    }

    public void Pass2(Frame frame, ReadOnlySpan<uint> palette, bool reverseLookup, float exponent, IReadOnlyList<SpecialMap> specialMaps)
    {
        _lighting.RenderTonemap(frame.View.ScreenViewport, frame.LevelTonemap, frame.GlobalTonemap, palette, reverseLookup, exponent);
        _lighting.RenderColormap(frame.View.ScreenViewport, frame.FixedColormap, frame.Flash, specialMaps);
        _camera.RenderLens(frame.View, frame.Lens);
        _camera.RenderFxaa(frame.View.ScreenViewport, frame.Fxaa, frame.GlslVersion);
        RunCustom(frame.CustomShaders, "scene", frame.CustomEnabled, frame.View.ScreenViewport);
        UpdateLastInputTexture();
    }

    public void UpdateShadowMap(int quality, int nodeCount, int activeLightRows)
    {
        host.PushGroup("shadowmap");
        try
        {
            host.Draw(new Pass(ShadowShader, new Viewport(0, 0, quality, activeLightRows), new Input(InputKind.None, Filter.Nearest),
                new Output(null, ShadowMap: true), Uniforms: new ShadowUniforms(quality, nodeCount), ShadowMapBuffers: true));
        }
        finally
        {
            host.PopGroup();
        }
    }

    public void RunCustom(IReadOnlyList<CustomShader> descriptions, string target, bool enabled, Viewport screenViewport)
    {
        if (!enabled)
            return;
        CreateShaders(descriptions);
        Viewport viewport = host.CurrentViewport;
        if (ValidSize(viewport))
            LastValidSize = (viewport.Width, viewport.Height);

        foreach (ShaderInstance shader in _shaders)
        {
            if (shader.Description.State.Enabled && shader.Description.Target == target)
                shader.Run(host, screenViewport, _lastInput);
        }
    }

    private void CreateShaders(IReadOnlyList<CustomShader> descriptions)
    {
        if (_shaders.Length == descriptions.Count)
            return;
        var shaders = new ShaderInstance[descriptions.Count];
        for (int i = 0; i < shaders.Length; i++)
            shaders[i] = new ShaderInstance(descriptions[i], host.Vulkan);
        _shaders = shaders;
    }

    public void UpdateLastInputTexture()
    {
        Viewport viewport = host.CurrentViewport;
        if (!ValidSize(viewport))
            return;
        if (_lastInput is null || _lastInput.Width != viewport.Width || _lastInput.Height != viewport.Height)
        {
            _lastInput = new Texture(viewport.Width, viewport.Height, PixelFormat.Rgba16f);
            _historyWrite = new Texture(viewport.Width, viewport.Height, PixelFormat.Rgba16f);
        }
        host.CopyToTexture(_historyWrite!);
        (_lastInput, _historyWrite) = (_historyWrite, _lastInput);
    }

    private static bool ValidSize(Viewport viewport) =>
        viewport.Width is > 0 and <= 16384 && viewport.Height is > 0 and <= 16384;

    private static Texture CreateDitherTexture()
    {
        ReadOnlySpan<byte> ranks =
        [
            0,16,8,24,1,17,9,25, 48,32,56,40,49,33,57,41,
            4,20,12,28,5,21,13,29, 52,36,60,44,53,37,61,45,
            2,18,10,26,3,19,11,27, 50,34,58,42,51,35,59,43,
            6,22,14,30,7,23,15,31, 54,38,62,46,55,39,63,47
        ];
        var data = new byte[ranks.Length * sizeof(float)];
        for (int i = 0; i < ranks.Length; i++)
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(i * sizeof(float)), (ranks[i] + 0.5f) / 64);
        return new Texture(8, 8, PixelFormat.R32f, data);
    }

    private sealed class ShaderInstance
    {
        private readonly Shader _shader;
        private readonly int _lastBinding;
        private readonly UniformField[] _fields;
        private readonly int _uniformSize;
        private readonly Dictionary<string, int> _fieldOffsets = new(StringComparer.Ordinal);
        private readonly Dictionary<object, Texture> _textures = new(ReferenceEqualityComparer.Instance);
        public CustomShader Description { get; }

        public ShaderInstance(CustomShader description, bool vulkan)
        {
            Description = description;
            var fields = new List<UniformField>();
            int offset = 0;
            foreach (var (name, uniform) in description.State.Uniforms)
            {
                UniformKind kind = (UniformKind)uniform.Type;
                switch (kind)
                {
                    case UniformKind.Float:
                    case UniformKind.Int: AddField(fields, ref offset, name, kind, 4, 4); break;
                    case UniformKind.Vec2: AddField(fields, ref offset, name, kind, 8, 8); break;
                    case UniformKind.Vec3: AddField(fields, ref offset, name, kind, 12, 16); break;
                    case UniformKind.Vec4: AddField(fields, ref offset, name, kind, 16, 16); break;
                }
            }
            _fields = fields.ToArray();
            _uniformSize = Align(offset, 16);

            var prolog = new StringBuilder("layout(binding=0) uniform sampler2D InputTexture;\n");
            int binding = 1;
            foreach (string name in description.Textures.Keys)
                prolog.Append(FormattableString.Invariant($"layout(binding={binding++}) uniform sampler2D {name};\n"));
            _lastBinding = binding;
            prolog.Append(FormattableString.Invariant($"layout(binding={binding}) uniform sampler2D LastInputTexture;\n"));
            prolog.Append(vulkan ? "layout(location=0) in vec2 TexCoord;\nlayout(location=0) out vec4 FragColor;\n"
                : "in vec2 TexCoord;\nout vec4 FragColor;\n");
            _shader = new Shader(description.Path, prolog.ToString());
        }

        public void Run(PipelineHost host, Viewport viewport, Texture? previous)
        {
            host.PushGroup(Description.State.Name);
            try
            {
                var inputs = SetTextures(host, previous);
                var uniforms = SetUniforms(host.Time);
                host.Draw(new Pass(_shader, viewport, CurrentLinear, Next, Uniforms: uniforms, AdditionalInputs: inputs));
            }
            finally
            {
                host.PopGroup();
            }
        }

        private Dictionary<int, Input> SetTextures(PipelineHost host, Texture? previous)
        {
            var inputs = new Dictionary<int, Input>();
            int binding = 1;
            foreach (string name in Description.Textures.Values)
            {
                if (host.FindTexture(name) is not TextureSource source)
                    continue;
                if (!_textures.TryGetValue(source.Identity, out Texture? texture))
                {
                    int length = checked(source.Width * source.Height * 4);
                    var rgba = new byte[length];
                    ReadOnlySpan<byte> bgra = source.Bgra.Span;
                    for (int i = 0; i < length; i += 4)
                    {
                        rgba[i] = bgra[i + 2];
                        rgba[i + 1] = bgra[i + 1];
                        rgba[i + 2] = bgra[i];
                        rgba[i + 3] = bgra[i + 3];
                    }
                    texture = new Texture(source.Width, source.Height, PixelFormat.Rgba8, rgba);
                    _textures.Add(source.Identity, texture);
                }
                inputs.Add(binding++, new Input(InputKind.Texture, Filter.Linear, texture, Repeat: true));
            }
            if (previous is not null && host.HasTextureBackend(previous))
                inputs[_lastBinding] = new Input(InputKind.Texture, Filter.Linear, previous);
            return inputs;
        }

        private PackedUniforms SetUniforms(Clock clock)
        {
            var data = new byte[_uniformSize];
            foreach (var (name, uniform) in Description.State.Uniforms)
            {
                if (!_fieldOffsets.TryGetValue(name, out int offset))
                    continue;
                Span<byte> destination = data.AsSpan(offset);
                UniformKind kind = (UniformKind)uniform.Type;
                if (kind == UniformKind.Int)
                {
                    BinaryPrimitives.WriteInt32LittleEndian(destination, (int)uniform.Values[0]);
                    continue;
                }
                if (kind is UniformKind.Float or UniformKind.Vec2 or UniformKind.Vec3 or UniformKind.Vec4)
                    BinaryPrimitives.WriteSingleLittleEndian(destination, (float)uniform.Values[0]);
                if (kind is UniformKind.Vec2 or UniformKind.Vec3 or UniformKind.Vec4)
                    BinaryPrimitives.WriteSingleLittleEndian(destination[4..], (float)uniform.Values[1]);
                if (kind is UniformKind.Vec3 or UniformKind.Vec4)
                    BinaryPrimitives.WriteSingleLittleEndian(destination[8..], (float)uniform.Values[2]);
                if (kind == UniformKind.Vec4)
                    BinaryPrimitives.WriteSingleLittleEndian(destination[12..], (float)uniform.Values[3]);
            }
            WriteTime("InputTimeDelta", clock.Delta);
            WriteTime("InputTime", clock.Real);
            WriteTime("InputTimeGame", clock.Game);
            return new PackedUniforms(_fields, data);

            void WriteTime(string name, float value)
            {
                if (_fieldOffsets.TryGetValue(name, out int offset))
                    BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset), value);
            }
        }

        private void AddField(List<UniformField> fields, ref int offset, string name, UniformKind kind, int size, int alignment)
        {
            offset = Align(offset, alignment);
            _fieldOffsets.Add(name, offset);
            fields.Add(new UniformField(name, kind, offset));
            offset += size;
            if (size != alignment)
            {
                fields.Add(new UniformField(name + "_F39350FF12DE_padding", UniformKind.Float, offset));
                offset += alignment - size;
            }
        }

        private static int Align(int offset, int alignment) => (offset + alignment - 1) / alignment * alignment;
    }
}
