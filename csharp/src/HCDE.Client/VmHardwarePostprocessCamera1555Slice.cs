using System.Numerics;
using static HCDE.Client.VmHardwarePostprocessBloom1554Slice;

namespace HCDE.Client;

/// <summary>Schedules lens distortion, FXAA, and camera exposure passes.</summary>
public sealed class VmHardwarePostprocessCamera1555Slice(Host host)
{
    public enum FxaaQuality { None, Low, Medium, High, Extreme }
    public readonly record struct LensOptions(bool Enabled, float Quadratic, float Cubic, float Chromatic);
    public readonly record struct ExposureOptions(bool BloomEnabled, float Base, float Minimum, float Scale, float Speed);
    public sealed record LensUniforms(float Aspect, float Scale, Vector4 Quadratic, Vector4 Cubic) : Uniforms;
    public sealed record FxaaUniforms(Vector2 ReciprocalResolution) : Uniforms;
    public sealed record ExposureCombineUniforms(float Base, float Minimum, float Scale, float Speed) : Uniforms;
    private sealed record ExposureLevel(Viewport Viewport, Texture Texture);

    private static readonly Shader Lens = new("shaders/pp/lensdistortion.fp");
    private static readonly Shader ExposureExtract = new("shaders/pp/exposureextract.fp");
    private static readonly Shader ExposureAverage = new("shaders/pp/exposureaverage.fp", Version: 400);
    private static readonly Shader ExposureCombine = new("shaders/pp/exposurecombine.fp");
    private static readonly Input CurrentLinear = new(InputKind.Current, Filter.Linear);
    private static readonly Output Next = new(null, Next: true);

    private Shader _fxaaLuma;
    private Shader _fxaa;
    private FxaaQuality _lastQuality = (FxaaQuality)(-1);
    private ExposureLevel[] _exposureLevels = [];
    private bool _firstExposureFrame = true;
    public Texture CameraTexture { get; } = new(1, 1, PixelFormat.R32f);

    public void RenderLens(View view, LensOptions options)
    {
        if (!options.Enabled)
            return;
        float aspect = view.SceneViewport.Width / (float)view.SceneViewport.Height;
        Vector4 quadratic = Coefficients(options.Quadratic, options.Chromatic);
        Vector4 cubic = Coefficients(options.Cubic, options.Chromatic);
        float radiusSquared = aspect * aspect * 0.25f + 0.25f;
        float radius = MathF.Sqrt(radiusSquared);
        float f0 = 1 + MathF.Max(radiusSquared * (quadratic.X + cubic.X * radius), 0);
        float f2 = 1 + MathF.Max(radiusSquared * (quadratic.Z + cubic.Z * radius), 0);
        float scale = 1 / MathF.Max(f0, f2);
        var uniforms = new LensUniforms(aspect, scale, quadratic, cubic);

        host.PushGroup("lens");
        try
        {
            host.Draw(new Pass(Lens, view.ScreenViewport, CurrentLinear, Next, Uniforms: uniforms));
        }
        finally
        {
            host.PopGroup();
        }
    }

    public void RenderFxaa(Viewport viewport, FxaaQuality quality, float glslVersion)
    {
        if (quality == FxaaQuality.None)
            return;
        CreateFxaaShaders(quality, glslVersion);
        var uniforms = new FxaaUniforms(new Vector2(1f / viewport.Width, 1f / viewport.Height));
        host.PushGroup("fxaa");
        try
        {
            host.Draw(new Pass(_fxaaLuma, viewport, new Input(InputKind.Current, Filter.Nearest), Next));
            host.Draw(new Pass(_fxaa, viewport, CurrentLinear, Next, Uniforms: uniforms));
        }
        finally
        {
            host.PopGroup();
        }
    }

    public void RenderExposure(int width, int height, View view, ExposureOptions options)
    {
        if (!options.BloomEnabled)
            return;
        host.PushGroup("exposure");
        try
        {
            UpdateExposureTextures(width, height);
            ExposureLevel first = _exposureLevels[0];
            host.Draw(new Pass(ExposureExtract, first.Viewport, CurrentLinear, new Output(first.Texture),
                Uniforms: new ExtractUniforms(view.SceneScale, view.SceneOffset)));
            for (int index = 0; index + 1 < _exposureLevels.Length; index++)
            {
                ExposureLevel current = _exposureLevels[index];
                ExposureLevel next = _exposureLevels[index + 1];
                host.Draw(new Pass(ExposureAverage, next.Viewport, LinearTexture(current.Texture), new Output(next.Texture)));
            }
            var uniforms = new ExposureCombineUniforms(options.Base, options.Minimum, options.Scale, options.Speed);
            host.Draw(new Pass(ExposureCombine, new Viewport(0, 0, 1, 1), LinearTexture(_exposureLevels[^1].Texture),
                new Output(CameraTexture), _firstExposureFrame ? Blend.Replace : Blend.Alpha, uniforms));
        }
        finally
        {
            host.PopGroup();
        }
        _firstExposureFrame = false;
    }

    private void UpdateExposureTextures(int width, int height)
    {
        width = Math.Max(width / 2, 1);
        height = Math.Max(height / 2, 1);
        if (_exposureLevels.Length > 0 && _exposureLevels[0].Viewport.Width == width && _exposureLevels[0].Viewport.Height == height)
            return;

        var levels = new List<ExposureLevel>();
        while (true)
        {
            var viewport = new Viewport(0, 0, width, height);
            levels.Add(new ExposureLevel(viewport, new Texture(width, height, PixelFormat.R32f)));
            if (width == 1 && height == 1)
                break;
            width = Math.Max(width / 2, 1);
            height = Math.Max(height / 2, 1);
        }
        _exposureLevels = levels.ToArray();
        _firstExposureFrame = true;
    }

    private void CreateFxaaShaders(FxaaQuality quality, float glslVersion)
    {
        if (_lastQuality == quality)
            return;
        int version = GetMaxVersion(glslVersion);
        _fxaaLuma = new Shader("shaders/pp/fxaa.fp", "#define FXAA_LUMA_PASS\n");
        _fxaa = new Shader("shaders/pp/fxaa.fp", GetDefines(quality, version), version);
        _lastQuality = quality;
    }

    public static int GetMaxVersion(float glslVersion) => glslVersion >= 4 ? 400 : 330;

    public static string GetDefines(FxaaQuality quality, int version)
    {
        int preset = quality switch
        {
            FxaaQuality.Medium => 12,
            FxaaQuality.High => 29,
            FxaaQuality.Extreme => 39,
            _ => 10
        };
        int gatherAlpha = version >= 400 ? 1 : 0;
        return FormattableString.Invariant($"#define FXAA_QUALITY__PRESET {preset}\n#define FXAA_GATHER4_ALPHA {gatherAlpha}\n");
    }

    private static Vector4 Coefficients(float value, float chromatic)
    {
        float green = value * chromatic;
        return new Vector4(value, green, green * chromatic, 0);
    }

    private static Input LinearTexture(Texture texture) => new(InputKind.Texture, Filter.Linear, texture);
}
