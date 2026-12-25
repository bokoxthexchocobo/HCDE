using System.Buffers.Binary;
using System.Numerics;
using static HCDE.Client.VmHardwarePostprocessBloom1554Slice;
using SpecialMap = HCDE.Client.VmSpecialColormap1397Slice.SpecialMap;

namespace HCDE.Client;

/// <summary>Schedules colormap, tone mapping, and screen-space ambient occlusion passes.</summary>
public sealed class VmHardwarePostprocessLighting1556Slice(Host host)
{
    public enum Tonemap { None, Uncharted2, HejlDawson, Reinhard, Linear, Palette }
    public enum AmbientQuality { Off, Low, Medium, High }
    public sealed record ColormapUniforms(Vector4 MapStart, Vector4 MapRange) : Uniforms;
    public readonly record struct AmbientOptions(AmbientQuality Quality, bool LevelDisabled, int DebugMode,
        int Samples, float Bias, float Radius, float Blur, float Strength, float Exponent);
    public sealed record LinearDepthUniforms(int SampleIndex, float LinearizeDepthA, float LinearizeDepthB,
        float InverseDepthRangeA, float InverseDepthRangeB, Vector2 Scale, Vector2 Offset) : Uniforms;
    public sealed record AmbientUniforms(int SampleIndex, Vector2 UvToViewA, Vector2 UvToViewB, Vector2 InverseResolution,
        float NDotVBias, float NegativeInverseRadiusSquared, float RadiusToScreen, float Multiplier, float Strength,
        Vector2 Scale, Vector2 Offset) : Uniforms;
    public sealed record DepthBlurUniforms(float Sharpness, float Exponent) : Uniforms;
    public sealed record AmbientCombineUniforms(int SampleCount, Vector2 Scale, Vector2 Offset, int DebugMode) : Uniforms;

    private sealed record AmbientTargets(int Width, int Height, Viewport Viewport, Texture Depth, Texture First, Texture Second);
    private sealed record AmbientShaders(Shader Depth, Shader DepthMs, Shader Occlude, Shader OccludeMs,
        Shader BlurHorizontal, Shader BlurVertical, Shader Combine, Shader CombineMs);

    private const int FirstSpecialColormap = 1;
    private const int PaletteSize = 256;
    private static readonly Input Current = new(InputKind.Current, Filter.Nearest);
    private static readonly Output Next = new(null, Next: true);
    private static readonly Shader ColormapShader = new("shaders/pp/colormap.fp");
    private readonly Texture[] _randomTextures = CreateRandomTextures();
    private Texture? _palette;
    private AmbientTargets? _ambientTargets;
    private AmbientShaders? _ambientShaders;
    private AmbientQuality _lastQuality;

    public void RenderColormap(Viewport viewport, int fixedColormap, float flash, IReadOnlyList<SpecialMap> specialMaps)
    {
        int index = fixedColormap - FirstSpecialColormap;
        ColormapUniforms uniforms;
        if ((uint)index >= (uint)specialMaps.Count)
        {
            if (flash == 1)
                return;
            uniforms = new ColormapUniforms(new Vector4(0, 0, 0, flash), new Vector4(0, 0, 0, 1));
        }
        else
        {
            SpecialMap map = specialMaps[index];
            uniforms = new ColormapUniforms(new Vector4(map.Start, flash), new Vector4(map.End - map.Start, 0));
        }

        host.PushGroup("colormap");
        try
        {
            host.Draw(new Pass(ColormapShader, viewport, Current, Next, Uniforms: uniforms));
        }
        finally
        {
            host.PopGroup();
        }
    }

    public void RenderTonemap(Viewport viewport, Tonemap levelMode, Tonemap globalMode, ReadOnlySpan<uint> palette,
        bool reverseLookup, float exponent)
    {
        Tonemap mode = levelMode != Tonemap.None ? levelMode : globalMode;
        if (mode == Tonemap.None)
            return;
        UpdatePalette(globalMode, palette, reverseLookup, exponent);
        string define = mode switch
        {
            Tonemap.Uncharted2 => "UNCHARTED2",
            Tonemap.HejlDawson => "HEJLDAWSON",
            Tonemap.Reinhard => "REINHARD",
            Tonemap.Palette => "PALETTE",
            _ => "LINEAR"
        };
        var shader = new Shader("shaders/pp/tonemap.fp", $"#define {define}\n");
        Input? lookup = mode == Tonemap.Palette
            ? new Input(InputKind.Texture, Filter.Nearest, _palette ?? throw new InvalidOperationException("Palette tone mapping requires a global palette."))
            : null;
        host.PushGroup("tonemap");
        try
        {
            host.Draw(new Pass(shader, viewport, Current, Next, Second: lookup));
        }
        finally
        {
            host.PopGroup();
        }
    }

    public void ResetPalette() => _palette = null;

    private void UpdatePalette(Tonemap globalMode, ReadOnlySpan<uint> palette, bool reverseLookup, float exponent)
    {
        if (globalMode != Tonemap.Palette || _palette is not null)
            return;
        if (palette.Length < PaletteSize)
            throw new ArgumentException("Palette tone mapping requires 256 colors.", nameof(palette));

        Span<double> powers = stackalloc double[PaletteSize];
        VmPalette1395Slice.FillPrecisionPowers(powers, exponent);
        const int side = 512;
        var data = new byte[side * side * 4];
        int index = 0;
        for (int r = 0; r < 64; r++)
        {
            for (int g = 0; g < 64; g++)
            {
                for (int b = 0; b < 64; b++)
                {
                    int match = VmPalette1395Slice.PrecisionBestColor(palette, (r << 2) | (r >> 4), (g << 2) | (g >> 4),
                        (b << 2) | (b >> 4), reverseLookup, powers, 0, PaletteSize);
                    uint color = palette[match];
                    data[index++] = (byte)(color >> 16);
                    data[index++] = (byte)(color >> 8);
                    data[index++] = (byte)color;
                    data[index++] = 255;
                }
            }
        }
        _palette = new Texture(side, side, PixelFormat.Rgba8, data);
    }

    public void RenderAmbientOcclusion(int width, int height, View view, float projectionY, float zNear, float zFar, AmbientOptions options)
    {
        if (options.Quality == AmbientQuality.Off || width <= 0 || height <= 0 || options.LevelDisabled)
            return;
        AmbientShaders shaders = CreateAmbientShaders(options.Quality);
        AmbientTargets targets = UpdateAmbientTargets(width, height);
        float tanHalfFovy = 1f / projectionY;
        Vector2 inverseFocal = new(tanHalfFovy * (width / (float)height), tanHalfFovy);
        float bias = Math.Clamp(options.Bias, 0, 1);
        float nearInverse = 1 / zNear;
        var depthUniforms = new LinearDepthUniforms(0, 1 / zFar - nearInverse, MathF.Max(nearInverse, 1e-8f),
            1, 0, view.SceneScale, view.SceneOffset);
        var ambientUniforms = new AmbientUniforms(0, 2 * inverseFocal, -inverseFocal,
            new Vector2(1f / targets.Viewport.Width, 1f / targets.Viewport.Height), bias, -1 / (options.Radius * options.Radius),
            options.Radius * 0.5f / inverseFocal.Y * targets.Viewport.Height, 1 / (1 - bias), options.Strength, view.SceneScale, view.SceneOffset);
        var blurUniforms = new DepthBlurUniforms(1 / options.Blur, options.Exponent);
        var combineUniforms = new AmbientCombineUniforms(options.Samples, view.SceneScale, view.SceneOffset, options.DebugMode);
        bool ms = options.Samples > 1;
        Texture random = _randomTextures[Math.Clamp((int)options.Quality - 1, 0, _randomTextures.Length - 1)];

        host.PushGroup("ssao");
        try
        {
            host.Draw(new Pass(ms ? shaders.DepthMs : shaders.Depth, targets.Viewport,
                new Input(InputKind.SceneDepth, Filter.Nearest), new Output(targets.Depth), Uniforms: depthUniforms,
                Second: new Input(InputKind.SceneColor, Filter.Nearest)));
            host.Draw(new Pass(ms ? shaders.OccludeMs : shaders.Occlude, targets.Viewport,
                new Input(InputKind.Texture, Filter.Nearest, targets.Depth), new Output(targets.First), Uniforms: ambientUniforms,
                Second: new Input(InputKind.SceneNormal, Filter.Nearest), Third: new Input(InputKind.Texture, Filter.Nearest, random, Repeat: true)));
            if (options.DebugMode < 2)
            {
                host.Draw(new Pass(shaders.BlurHorizontal, targets.Viewport, new Input(InputKind.Texture, Filter.Nearest, targets.First),
                    new Output(targets.Second), Uniforms: blurUniforms));
                host.Draw(new Pass(shaders.BlurVertical, targets.Viewport, new Input(InputKind.Texture, Filter.Nearest, targets.Second),
                    new Output(targets.First), Uniforms: blurUniforms));
            }
            var input = options.DebugMode < 4 ? new Input(InputKind.Texture, Filter.Linear, targets.First) : new Input(InputKind.SceneNormal, Filter.Linear);
            host.Draw(new Pass(ms ? shaders.CombineMs : shaders.Combine, view.SceneViewport, input,
                new Output(null, SceneColor: true), options.DebugMode == 0 ? Blend.Alpha : Blend.Replace,
                combineUniforms, new Input(InputKind.SceneFog, Filter.Nearest)));
        }
        finally
        {
            host.PopGroup();
        }
    }

    private AmbientTargets UpdateAmbientTargets(int width, int height)
    {
        if (_ambientTargets is { } existing && existing.Width == width && existing.Height == height)
            return existing;
        int w = width / 2 + width % 2;
        int h = height / 2 + height % 2;
        return _ambientTargets = new AmbientTargets(width, height, new Viewport(0, 0, w, h),
            new Texture(w, h, PixelFormat.R32f), new Texture(w, h, PixelFormat.Rg16f), new Texture(w, h, PixelFormat.Rg16f));
    }

    private AmbientShaders CreateAmbientShaders(AmbientQuality quality)
    {
        if (_ambientShaders is not null && quality == _lastQuality)
            return _ambientShaders;
        int directions = quality switch
        {
            AmbientQuality.Medium => 4,
            AmbientQuality.High => 8,
            _ => 2
        };
        string defines = FormattableString.Invariant($"#define USE_RANDOM_TEXTURE\n#define RANDOM_TEXTURE_WIDTH 4.0\n#define NUM_DIRECTIONS {directions}.0\n#define NUM_STEPS 4.0\n");
        const string multisample = "#define MULTISAMPLE\n";
        _lastQuality = quality;
        return _ambientShaders = new AmbientShaders(
            new Shader("shaders/pp/lineardepth.fp"), new Shader("shaders/pp/lineardepth.fp", multisample),
            new Shader("shaders/pp/ssao.fp", defines), new Shader("shaders/pp/ssao.fp", defines + multisample),
            new Shader("shaders/pp/depthblur.fp", "#define BLUR_HORIZONTAL\n"), new Shader("shaders/pp/depthblur.fp", "#define BLUR_VERTICAL\n"),
            new Shader("shaders/pp/ssaocombine.fp"), new Shader("shaders/pp/ssaocombine.fp", multisample));
    }

    private static Texture[] CreateRandomTextures()
    {
        var random = new AmbientRandom(1337);
        var textures = new Texture[3];
        for (int quality = 0; quality < textures.Length; quality++)
        {
            int directions = 2 << quality;
            var data = new byte[4 * 4 * 4 * sizeof(short)];
            for (int index = 0; index < 16; index++)
            {
                double angle = 2 * Math.PI * random.NextUnit() / directions;
                int offset = index * 8;
                WriteNormalized(data.AsSpan(offset), Math.Cos(angle));
                WriteNormalized(data.AsSpan(offset + 2), Math.Sin(angle));
                WriteNormalized(data.AsSpan(offset + 4), random.NextUnit());
                WriteNormalized(data.AsSpan(offset + 6), random.NextUnit());
            }
            textures[quality] = new Texture(4, 4, PixelFormat.Rgba16Snorm, data);
        }
        return textures;
    }

    private static void WriteNormalized(Span<byte> data, double value) =>
        BinaryPrimitives.WriteInt16LittleEndian(data, (short)Math.Clamp(value * 32767, -32768, 32767));

    private sealed class AmbientRandom
    {
        private const int StateSize = 624;
        private readonly uint[] _state = new uint[StateSize];
        private int _index = StateSize;

        public AmbientRandom(uint seed)
        {
            _state[0] = seed;
            for (uint i = 1; i < StateSize; i++)
                _state[i] = unchecked(1812433253u * (_state[i - 1] ^ (_state[i - 1] >> 30)) + i);
        }

        // Match the canonical double sampling used by libstdc++.
        public double NextUnit() => Math.Min((Next() + Next() * 4294967296.0) / 18446744073709551616.0, Math.BitDecrement(1.0));

        private uint Next()
        {
            if (_index == StateSize)
            {
                for (int i = 0; i < StateSize; i++)
                {
                    uint x = (_state[i] & 0x80000000) | (_state[(i + 1) % StateSize] & 0x7fffffff);
                    _state[i] = _state[(i + 397) % StateSize] ^ (x >> 1) ^ ((x & 1) == 0 ? 0 : 0x9908b0dfu);
                }
                _index = 0;
            }
            uint y = _state[_index++];
            y ^= y >> 11;
            y ^= (y << 7) & 0x9d2c5680;
            y ^= (y << 15) & 0xefc60000;
            return y ^ (y >> 18);
        }
    }
}
