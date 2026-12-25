using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using static HCDE.Client.VmHardwarePostprocessBloom1554Slice;
using Buffers = HCDE.Client.VmGlRenderBuffers1558Slice;
using Camera = HCDE.Client.VmHardwarePostprocessCamera1555Slice;
using Lighting = HCDE.Client.VmHardwarePostprocessLighting1556Slice;
using Pipeline = HCDE.Client.VmHardwarePostprocessPipeline1557Slice;

namespace HCDE.Client;

/// <summary>Executes managed post-processing passes on the OpenGL render-buffer pipeline.</summary>
public sealed class VmGlPostprocess1560Slice(Buffers buffers, VmGlPostprocess1560Slice.Host host) : Pipeline.PipelineHost, IDisposable
{
    public interface SavedState : IDisposable
    {
        void SaveTextureBindings(int units);
    }

    public interface Host : Buffers.FramebufferHost
    {
        float GlslVersion { get; }
        Viewport ScreenViewport { get; }
        Pipeline.TextureSource? FindTexture(string name);
        SavedState SavePostProcessState();
        int CompileAndLink(string vertex, string fragment, string fragmentProlog, int version);
        void SetUniformBlockBinding(int program, string name, int binding);
        int CreateUniformBuffer(int binding);
        void UploadAndBindUniformBuffer(int buffer, ReadOnlySpan<byte> data);
        void DeleteUniformBuffer(int buffer);
        void DeleteProgram(int program);
        void UseProgram(int program);
        int GetUniformLocation(int program, string name);
        void SetUniformFloat(int location, float value);
        void SetPostProcessBlend(Blend blend);
        void SetViewport(Viewport viewport);
        void RenderScreenQuad();
        void CopyFramebufferToTexture2D(int width, int height);
        void PushGroup(string name);
        void PopGroup();
    }

    private const int BindingPoint = 2;
    private sealed class TextureBackend(Texture description, Buffers.Resource resource)
    {
        public WeakReference<Texture> Description { get; } = new(description);
        public Buffers.Resource Resource { get; } = resource;
        public Buffers.Resource Framebuffer { get; set; }
    }
    private sealed class Program(int handle)
    {
        public int Handle { get; } = handle;
        public int UniformBuffer { get; set; }
    }

    private readonly ConditionalWeakTable<Texture, TextureBackend> _textureLookup = new();
    private readonly List<TextureBackend> _textures = [];
    private readonly Dictionary<(Shader Shader, string Block), Program> _programs = [];
    public int CurrentEye { get; internal set; }
    private bool _disposed;
    public bool Vulkan => false;
    public Viewport CurrentViewport { get; private set; }
    public Pipeline.Clock Time { get; set; }

    public Pipeline.TextureSource? FindTexture(string name) => host.FindTexture(name);
    public bool HasTextureBackend(Texture texture) => _textureLookup.TryGetValue(texture, out _);

    private TextureBackend GetGLTexture(Texture texture)
    {
        if (_textureLookup.TryGetValue(texture, out TextureBackend? backend))
            return backend;
        using var saved = host.SavePostProcessState();
        var format = texture.Format switch
        {
            PixelFormat.Rgba16f => Buffers.Format.Rgba16f,
            PixelFormat.R32f => Buffers.Format.R32f,
            PixelFormat.Rg16f => Buffers.Format.Rg16f,
            PixelFormat.Rgba16Snorm => Buffers.Format.Rgba16Snorm,
            _ => Buffers.Format.Rgba8
        };
        var resource = buffers.Create2DTexture("PPTexture", format, texture.Width, texture.Height, texture.Data);
        backend = new TextureBackend(texture, resource);
        _textureLookup.Add(texture, backend);
        _textures.Add(backend);
        return backend;
    }

    private Program GetGLShader(Shader shader, IReadOnlyList<Pipeline.UniformField> fields)
    {
        string block = MakeUniformBlock(fields, host.GlslVersion);
        if (_programs.TryGetValue((shader, block), out Program? program))
            return program;
        string prolog = block + shader.Defines + "uniform float InputTimeDelta;\nuniform float InputTime;\nuniform float InputTimeGame;\n";
        int handle = host.CompileAndLink("shaders/pp/screenquad.vp", shader.Path, prolog, shader.Version);
        try
        {
            if (fields.Count > 0)
                host.SetUniformBlockBinding(handle, "Uniforms", BindingPoint);
        }
        catch
        {
            host.DeleteProgram(handle);
            throw;
        }
        program = new Program(handle);
        _programs.Add((shader, block), program);
        return program;
    }

    public void Draw(Pass pass)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var saved = host.SavePostProcessState();
        int count = pass.Third.HasValue ? 3 : pass.Second.HasValue ? 2 : pass.First.Kind != InputKind.None ? 1 : 0;
        if (pass.AdditionalInputs is { Count: > 0 } inputs)
            count = Math.Max(count, inputs.Keys.Max() + 1);
        for (int unit = 0; unit < count; unit++)
        {
            var input = unit switch { 0 => pass.First, 1 => pass.Second, 2 => pass.Third, _ => null };
            if (pass.AdditionalInputs is not null && pass.AdditionalInputs.TryGetValue(unit, out Input supplied))
                input = supplied;
            saved.SaveTextureBindings(unit + 1);
            BindInput(unit, input ?? new Input(InputKind.Current, Filter.Nearest));
        }

        BindOutput(pass.Output);
        host.SetPostProcessBlend(pass.Blend);
        host.SetViewport(pass.Viewport);
        try
        {
            Pipeline.PackedUniforms uniforms = PackUniforms(pass.Uniforms);
            Program program = GetGLShader(pass.Shader, uniforms.Fields);
            if (!uniforms.Data.IsEmpty)
            {
                if (program.UniformBuffer == 0)
                    program.UniformBuffer = host.CreateUniformBuffer(BindingPoint);
                host.UploadAndBindUniformBuffer(program.UniformBuffer, uniforms.Data.Span);
            }
            host.UseProgram(program.Handle);
            SetTime(program.Handle, "InputTimeDelta", Time.Delta);
            SetTime(program.Handle, "InputTime", Time.Real);
            SetTime(program.Handle, "InputTimeGame", Time.Game);
            host.RenderScreenQuad();
            if (pass.Output.Next)
                buffers.NextTexture();
            CurrentViewport = pass.Viewport;
        }
        finally
        {
            host.SetViewport(host.ScreenViewport);
        }
    }

    private void BindInput(int unit, Input input)
    {
        var filter = input.Filter == Filter.Nearest ? Buffers.Sampling.Nearest : Buffers.Sampling.Linear;
        var wrap = input.Repeat ? Buffers.Wrap.Repeat : Buffers.Wrap.Clamp;
        switch (input.Kind)
        {
            case InputKind.Current: buffers.BindCurrentTexture(unit, filter, wrap); break;
            case InputKind.Texture:
                var texture = GetGLTexture(input.Texture ?? throw new InvalidOperationException("Post-process texture input is missing."));
                host.ActivateTexture(unit);
                host.BindTexture2D(texture.Resource.Id);
                host.SetTextureSampling(filter, wrap);
                break;
            case InputKind.SceneColor: buffers.BindSceneColorTexture(unit); break;
            case InputKind.SceneFog: buffers.BindSceneFogTexture(unit); break;
            case InputKind.SceneNormal: buffers.BindSceneNormalTexture(unit); break;
            case InputKind.SceneDepth: buffers.BindSceneDepthTexture(unit); break;
            case InputKind.None: break;
            default: throw new InvalidOperationException("Unsupported post-process input.");
        }
    }

    private void BindOutput(Output output)
    {
        if (output.ShadowMap)
            throw new InvalidOperationException("The OpenGL shadow-map renderer uses a separate draw path.");
        if (output.SceneColor)
            buffers.BindSceneFramebuffer(sceneData: false);
        else if (output.Next)
            buffers.BindNextFramebuffer();
        else if (output.Texture is { } descriptor)
        {
            TextureBackend texture = GetGLTexture(descriptor);
            if (texture.Framebuffer.Exists)
                host.BindFramebuffer(texture.Framebuffer.Id);
            else
                texture.Framebuffer = buffers.CreateFramebuffer("PPTextureFB", new Buffers.Attachments(texture.Resource, default));
        }
        else
            buffers.BindCurrentFramebuffer();
    }

    public void CopyToTexture(Texture destination)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var texture = GetGLTexture(destination);
        int source = buffers.PipelineFramebuffers[buffers.CurrentPipelineTexture].Id;
        host.BindFramebuffer(Buffers.FramebufferTarget.Read, source);
        host.BindTexture2D(texture.Resource.Id);
        try
        {
            host.CopyFramebufferToTexture2D(destination.Width, destination.Height);
        }
        finally
        {
            host.BindTexture2D(0);
        }
    }

    private void SetTime(int program, string name, float value)
    {
        int location = host.GetUniformLocation(program, name);
        if (location != -1)
            host.SetUniformFloat(location, value);
    }

    public void PushGroup(string name)
    {
        for (int i = _textures.Count - 1; i >= 0; i--)
        {
            if (!_textures[i].Description.TryGetTarget(out _))
            {
                DeleteTexture(_textures[i]);
                _textures.RemoveAt(i);
            }
        }
        host.PushGroup(name);
    }

    public void PopGroup() => host.PopGroup();

    public int NextEye(int eyeCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(eyeCount);
        int next = (CurrentEye + 1) % eyeCount;
        if (next == CurrentEye)
            return CurrentEye;
        buffers.BlitToEyeTexture(CurrentEye, allowInvalidate: true);
        CurrentEye = next;
        buffers.BlitFromEyeTexture(CurrentEye);
        return CurrentEye;
    }

    private void DeleteTexture(TextureBackend texture)
    {
        if (texture.Resource.Exists)
            host.Delete(texture.Resource);
        if (texture.Framebuffer.Exists)
            host.Delete(texture.Framebuffer);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        foreach (var texture in _textures)
            DeleteTexture(texture);
        foreach (var program in _programs.Values)
        {
            if (program.UniformBuffer != 0)
                host.DeleteUniformBuffer(program.UniformBuffer);
            host.DeleteProgram(program.Handle);
        }
        _textures.Clear();
        _textureLookup.Clear();
        _programs.Clear();
    }

    private static string MakeUniformBlock(IReadOnlyList<Pipeline.UniformField> fields, float glslVersion)
    {
        if (fields.Count == 0)
            return "";
        string layout = glslVersion < 4.2f ? "std140" : "std140, binding = 2";
        var declaration = new StringBuilder($"layout({layout}) uniform Uniforms\n{{\n");
        foreach (var field in fields)
        {
            string type = field.Kind switch
            {
                Pipeline.UniformKind.Int => "int",
                Pipeline.UniformKind.Vec2 => "vec2",
                Pipeline.UniformKind.Vec3 => "vec3",
                Pipeline.UniformKind.Vec4 => "vec4",
                _ => "float"
            };
            declaration.Append('\t').Append(type).Append(' ').Append(field.Name).Append(";\n");
        }
        return declaration.Append("};\n").ToString();
    }

    private static Pipeline.PackedUniforms PackUniforms(Uniforms? uniforms)
    {
        if (uniforms is Pipeline.PackedUniforms packed)
            return packed;
        var block = new UniformBlock();
        switch (uniforms)
        {
            case null: break;
            case ExtractUniforms v:
                block.Add("Scale", v.Scale).Add("Offset", v.Offset);
                break;
            case BlurUniforms v:
                for (int i = 0; i < v.SampleWeights.Length; i++)
                    block.Add($"SampleWeights{i}", v.SampleWeights.Span[i]);
                break;
            case Camera.LensUniforms v:
                block.Add("Aspect", v.Aspect).Add("Scale", v.Scale).Add("Padding0", 0f).Add("Padding1", 0f)
                    .Add("k", v.Quadratic).Add("kcube", v.Cubic);
                break;
            case Camera.FxaaUniforms v:
                block.Add("ReciprocalResolution", v.ReciprocalResolution).Add("Padding0", 0f).Add("Padding1", 0f);
                break;
            case Camera.ExposureCombineUniforms v:
                block.Add("ExposureBase", v.Base).Add("ExposureMin", v.Minimum).Add("ExposureScale", v.Scale).Add("ExposureSpeed", v.Speed);
                break;
            case Lighting.ColormapUniforms v:
                block.Add("uFixedColormapStart", v.MapStart).Add("uFixedColormapRange", v.MapRange);
                break;
            case Lighting.LinearDepthUniforms v:
                block.Add("SampleIndex", v.SampleIndex).Add("LinearizeDepthA", v.LinearizeDepthA).Add("LinearizeDepthB", v.LinearizeDepthB)
                    .Add("InverseDepthRangeA", v.InverseDepthRangeA).Add("InverseDepthRangeB", v.InverseDepthRangeB)
                    .Add("Padding0", 0f).Add("Padding1", 0f).Add("Padding2", 0f).Add("Scale", v.Scale).Add("Offset", v.Offset);
                break;
            case Lighting.AmbientUniforms v:
                block.Add("UVToViewA", v.UvToViewA).Add("UVToViewB", v.UvToViewB).Add("InvFullResolution", v.InverseResolution)
                    .Add("NDotVBias", v.NDotVBias).Add("NegInvR2", v.NegativeInverseRadiusSquared).Add("RadiusToScreen", v.RadiusToScreen)
                    .Add("AOMultiplier", v.Multiplier).Add("AOStrength", v.Strength).Add("SampleIndex", v.SampleIndex)
                    .Add("Padding0", 0f).Add("Padding1", 0f).Add("Scale", v.Scale).Add("Offset", v.Offset);
                break;
            case Lighting.DepthBlurUniforms v:
                block.Add("BlurSharpness", v.Sharpness).Add("PowExponent", v.Exponent).Add("Padding0", 0f).Add("Padding1", 0f);
                break;
            case Lighting.AmbientCombineUniforms v:
                block.Add("SampleCount", v.SampleCount).Add("DebugMode", v.DebugMode).Add("Padding1", 0).Add("Padding2", 0)
                    .Add("Scale", v.Scale).Add("Offset", v.Offset);
                break;
            default: throw new InvalidOperationException($"Unsupported OpenGL post-process uniforms: {uniforms.GetType().Name}.");
        }
        return block.Build();
    }

    private sealed class UniformBlock
    {
        private readonly List<Pipeline.UniformField> _fields = [];
        private readonly List<int> _words = [];

        public UniformBlock Add(string name, int value) => AddField(name, Pipeline.UniformKind.Int, [value]);
        public UniformBlock Add(string name, float value) => AddField(name, Pipeline.UniformKind.Float, [Bits(value)]);
        public UniformBlock Add(string name, Vector2 value) => AddField(name, Pipeline.UniformKind.Vec2, [Bits(value.X), Bits(value.Y)]);
        public UniformBlock Add(string name, Vector4 value) => AddField(name, Pipeline.UniformKind.Vec4, [Bits(value.X), Bits(value.Y), Bits(value.Z), Bits(value.W)]);
        private static int Bits(float value) => BitConverter.SingleToInt32Bits(value);

        private UniformBlock AddField(string name, Pipeline.UniformKind kind, ReadOnlySpan<int> words)
        {
            while (_words.Count % words.Length != 0)
                _words.Add(0);
            _fields.Add(new Pipeline.UniformField(name, kind, _words.Count * sizeof(int)));
            foreach (int word in words)
                _words.Add(word);
            return this;
        }

        public Pipeline.PackedUniforms Build()
        {
            var bytes = new byte[((_words.Count + 3) / 4) * 16];
            for (int i = 0; i < _words.Count; i++)
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * sizeof(int)), _words[i]);
            return new Pipeline.PackedUniforms(_fields.ToArray(), bytes);
        }
    }
}
