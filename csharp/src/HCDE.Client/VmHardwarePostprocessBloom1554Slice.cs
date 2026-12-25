using System.Numerics;

namespace HCDE.Client;

/// <summary>Schedules the hardware bloom and menu blur passes.</summary>
public sealed class VmHardwarePostprocessBloom1554Slice(VmHardwarePostprocessBloom1554Slice.Host host)
{
    public readonly record struct Viewport(int Left, int Top, int Width, int Height);
    public enum Filter { Nearest, Linear }
    public enum Blend { Replace, Add, Alpha }
    public enum PixelFormat { Rgba16f, R32f, Rgba8, Rgba16Snorm, Rg16f }
    public enum InputKind { Current, Texture, SceneDepth, SceneColor, SceneNormal, SceneFog, None }

    public sealed class Texture(int width, int height, PixelFormat format, ReadOnlyMemory<byte> data = default)
    {
        public int Width { get; } = width;
        public int Height { get; } = height;
        public PixelFormat Format { get; } = format;
        public ReadOnlyMemory<byte> Data { get; } = data;
    }

    public readonly record struct Shader(string Path, string Defines = "", int Version = 330);
    public readonly record struct Input(InputKind Kind, Filter Filter, Texture? Texture = null, bool Repeat = false);
    public readonly record struct Output(Texture? Texture, bool Next = false, bool SceneColor = false, bool ShadowMap = false)
    {
        public bool Current => Texture is null && !Next && !SceneColor && !ShadowMap;
    }

    public abstract record Uniforms;
    public sealed record ExtractUniforms(Vector2 Scale, Vector2 Offset) : Uniforms;
    public sealed record BlurUniforms(ReadOnlyMemory<float> SampleWeights) : Uniforms;
    public sealed record Pass(Shader Shader, Viewport Viewport, Input First, Output Output,
        Blend Blend = Blend.Replace, Uniforms? Uniforms = null, Input? Second = null, Input? Third = null,
        IReadOnlyDictionary<int, Input>? AdditionalInputs = null, bool ShadowMapBuffers = false);
    public readonly record struct View(Vector2 SceneScale, Vector2 SceneOffset, Viewport SceneViewport, Viewport ScreenViewport);
    public readonly record struct BloomOptions(bool Enabled, bool DefaultColormap, bool SsaoDebug, float BlurAmount);

    public interface Host
    {
        void PushGroup(string name);
        void PopGroup();
        void Draw(Pass pass);
    }

    private sealed record Level(Viewport Viewport, Texture Vertical, Texture Horizontal);
    private static readonly Shader Combine = new("shaders/pp/bloomcombine.fp");
    private static readonly Shader Extract = new("shaders/pp/bloomextract.fp");
    private static readonly Shader BlurVertical = new("shaders/pp/blur.fp", "#define BLUR_VERTICAL\n");
    private static readonly Shader BlurHorizontal = new("shaders/pp/blur.fp", "#define BLUR_HORIZONTAL\n");
    private const int BloomLevels = 4;
    private const int MenuBlurLevels = 3;
    private const int Taps = 7;
    private static readonly Input CurrentLinear = new(InputKind.Current, Filter.Linear);
    private Level[] _levels = [];
    private int _lastWidth;
    private int _lastHeight;

    public void RenderBloom(int width, int height, View view, BloomOptions options, Texture exposure)
    {
        if (!options.Enabled || !options.DefaultColormap || options.SsaoDebug || width <= 0 || height <= 0)
            return;

        host.PushGroup("bloom");
        try
        {
            UpdateTextures(width, height);
            Level first = _levels[0];
            host.Draw(new Pass(Extract, first.Viewport, CurrentLinear, new Output(first.Vertical),
                Uniforms: new ExtractUniforms(view.SceneScale, view.SceneOffset),
                Second: new Input(InputKind.Texture, Filter.Nearest, exposure)));
            BlurPyramid(BloomLevels, MakeBlurUniforms(options.BlurAmount));
            CombineTexture(first.Vertical, view.SceneViewport, output: null, Blend.Add);
        }
        finally
        {
            host.PopGroup();
        }
    }

    public void RenderBlur(int width, int height, View view, float menuBlur, float gameInfoBlur)
    {
        if (width <= 0 || height <= 0)
            return;
        UpdateTextures(width, height);
        float blur = menuBlur < 0 ? gameInfoBlur : menuBlur;
        if (blur <= 0)
            return;

        host.PushGroup("blur");
        try
        {
            Level first = _levels[0];
            host.Draw(new Pass(Combine, first.Viewport, CurrentLinear, new Output(first.Vertical)));
            BlurPyramid(MenuBlurLevels, MakeBlurUniforms(blur));
            CombineTexture(first.Vertical, view.ScreenViewport, output: null, Blend.Replace);
        }
        finally
        {
            host.PopGroup();
        }
    }

    private void UpdateTextures(int width, int height)
    {
        if (width == _lastWidth && height == _lastHeight)
            return;
        int bloomWidth = HalfRoundedUp(width);
        int bloomHeight = HalfRoundedUp(height);
        var levels = new Level[BloomLevels];
        for (int index = 0; index < levels.Length; index++)
        {
            bloomWidth = HalfRoundedUp(bloomWidth);
            bloomHeight = HalfRoundedUp(bloomHeight);
            var viewport = new Viewport(0, 0, bloomWidth, bloomHeight);
            levels[index] = new Level(viewport,
                new Texture(bloomWidth, bloomHeight, PixelFormat.Rgba16f),
                new Texture(bloomWidth, bloomHeight, PixelFormat.Rgba16f));
        }
        _levels = levels;
        _lastWidth = width;
        _lastHeight = height;
    }

    private void BlurPyramid(int levelCount, BlurUniforms uniforms)
    {
        for (int index = 0; index < levelCount - 1; index++)
        {
            Level current = _levels[index];
            Level next = _levels[index + 1];
            BlurLevel(current, uniforms);
            CombineTexture(current.Vertical, next.Viewport, next.Vertical, Blend.Replace);
        }
        for (int index = levelCount - 1; index > 0; index--)
        {
            Level current = _levels[index];
            Level next = _levels[index - 1];
            BlurLevel(current, uniforms);
            CombineTexture(current.Vertical, next.Viewport, next.Vertical, Blend.Replace);
        }
        BlurLevel(_levels[0], uniforms);
    }

    private void BlurLevel(Level level, BlurUniforms uniforms)
    {
        BlurStep(level.Vertical, level.Horizontal, level.Viewport, uniforms, vertical: false);
        BlurStep(level.Horizontal, level.Vertical, level.Viewport, uniforms, vertical: true);
    }

    private void CombineTexture(Texture input, Viewport viewport, Texture? output, Blend blend) =>
        host.Draw(new Pass(Combine, viewport, new Input(InputKind.Texture, Filter.Linear, input), new Output(output), blend));

    private void BlurStep(Texture input, Texture output, Viewport viewport, BlurUniforms uniforms, bool vertical) =>
        host.Draw(new Pass(vertical ? BlurVertical : BlurHorizontal, viewport, new Input(InputKind.Texture, Filter.Nearest, input),
            new Output(output), Uniforms: uniforms));

    private static BlurUniforms MakeBlurUniforms(float amount)
    {
        var weights = new float[Taps + 1];
        ComputeBlurSamples(weights.AsSpan(0, Taps), amount);
        return new BlurUniforms(weights);
    }

    public static float ComputeBlurGaussian(float position, float theta) =>
        1f / MathF.Sqrt(2 * MathF.PI * theta) * MathF.Exp(-(position * position) / (2f * theta * theta));

    public static void ComputeBlurSamples(Span<float> weights, float amount)
    {
        if (weights.Length % 2 == 0)
            throw new ArgumentException("A Gaussian kernel requires an odd number of taps.", nameof(weights));
        if (!float.IsFinite(amount) || amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount));

        weights[0] = ComputeBlurGaussian(0, amount);
        float total = weights[0];
        for (int index = 0; index < weights.Length / 2; index++)
        {
            float weight = ComputeBlurGaussian(index + 1, amount);
            weights[index * 2 + 1] = weight;
            weights[index * 2 + 2] = weight;
            total += 2 * weight;
        }
        for (int index = 0; index < weights.Length; index++)
            weights[index] /= total;
    }

    private static int HalfRoundedUp(int value) => value / 2 + value % 2;
}
