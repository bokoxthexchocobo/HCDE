using Stereo = HCDE.Client.VmStereoPresent1457Slice;

namespace HCDE.Client;

/// <summary>Interleaved stereo composition and presentation dispatch.</summary>
public sealed class VmStereoInterleaved1458Slice(VmStereoInterleaved1458Slice.Host host)
{
    public enum Mode
    {
        GreenMagenta = 1, RedCyan = 2, SideBySideFull = 3, SideBySideSquished = 4,
        QuadStereo = 7, SideBySideLetterbox = 8, AmberBlue = 9, TopBottom = 11,
        Row = 12, Column = 13, Checker = 14
    }

    public readonly record struct ColorControls(float Gamma, float Contrast, float Saturation,
        float BlackPoint, float WhitePoint, int GrayFormula, int DitherBits);

    public readonly record struct Uniforms(float InvGamma, float Contrast, float Saturation,
        float BlackPoint, float WhitePoint, int GrayFormula, int HdrMode, float ColorScale,
        float ScaleX, float ScaleY, float OffsetX, float OffsetY, int WindowPositionParity);

    public interface Shader
    {
        Uniforms CurrentUniforms { get; }
        void Bind();
        void UploadUniforms(Uniforms uniforms);
        void BindUniformBuffer();
    }

    public interface Host : Stereo.Host
    {
        Mode CurrentMode { get; }
        int CurrentEye { get; }
        bool HardwareGammaActive { get; }
        ColorControls Colors { get; }
        Stereo.Rectangle ScreenViewport { get; }
        (int Width, int Height) RenderBufferSize { get; }
        int GetEyeCount(bool allowVr);
        void BlitToEyeTexture(int eye, bool invalidate);
        Shader GetShader(Mode mode);
        IDisposable SavePostProcessState(int textureBindings);
        void SetActiveTexture(int unit);
        void SetNearestTextureFilters();
        void SetViewport(Stereo.Rectangle rectangle);
        void RenderScreenQuad();
    }

    private readonly Stereo stereo = new(host);

    public void PresentStereo()
    {
        if (host.GetEyeCount(allowVr: true) > 1)
            host.BlitToEyeTexture(host.CurrentEye, invalidate: false);

        var mode = host.CurrentMode;
        switch (mode)
        {
            case Mode.GreenMagenta: stereo.PresentAnaglyph(false, true, false); break;
            case Mode.RedCyan: stereo.PresentAnaglyph(true, false, false); break;
            case Mode.AmberBlue: stereo.PresentAnaglyph(true, true, false); break;
            case Mode.SideBySideFull:
            case Mode.SideBySideSquished:
            case Mode.SideBySideLetterbox:
                stereo.PresentSideBySide((Stereo.SideBySideMode)mode);
                break;
            case Mode.TopBottom: stereo.PresentTopBottom(); break;
            case Mode.Row: PresentInterleaved(Mode.Row); break;
            case Mode.Column: PresentInterleaved(Mode.Column); break;
            case Mode.Checker: PresentInterleaved(Mode.Checker); break;
            case Mode.QuadStereo: stereo.PresentQuadStereo(); break;
        }
    }

    private Uniforms Prepare(Shader shader)
    {
        var (width, height) = host.RenderBufferSize;
        if (width <= 0 || height <= 0)
            throw new InvalidOperationException("Interleaved stereo requires a positive render buffer size.");

        host.BindOutputFramebuffer();
        host.ClearBorders();
        host.BindEyeTexture(0, 0);
        host.BindEyeTexture(1, 1);
        host.SetActiveTexture(0);
        host.SetNearestTextureFilters();
        host.SetActiveTexture(1);
        host.SetNearestTextureFilters();
        host.SetViewport(host.OutputLetterbox);
        shader.Bind();

        var old = shader.CurrentUniforms;
        var hardwareGamma = host.HardwareGammaActive;
        var colors = host.Colors;
        var viewport = host.ScreenViewport;
        var uniforms = new Uniforms(
            hardwareGamma ? 1 : 1 / Math.Clamp(colors.Gamma, 0.1f, 4f),
            hardwareGamma ? 1 : Math.Clamp(colors.Contrast, 0.1f, 3f),
            hardwareGamma ? 1 : Math.Clamp(colors.Saturation, -15f, 15f),
            hardwareGamma ? 0 : Math.Clamp(colors.BlackPoint, 0f, 1f),
            hardwareGamma ? 1 : Math.Clamp(colors.WhitePoint, 0f, 5f),
            hardwareGamma ? old.GrayFormula : colors.GrayFormula, 0,
            colors.DitherBits == -1 ? 255 : (1 << colors.DitherBits) - 1,
            viewport.Width / (float)width, viewport.Height / (float)height, 0, 0, old.WindowPositionParity);
        shader.UploadUniforms(uniforms);
        shader.BindUniformBuffer();
        return uniforms;
    }

    private void PresentInterleaved(Mode mode)
    {
        using var savedState = host.SavePostProcessState(textureBindings: 2);
        var shader = host.GetShader(mode);
        var uniforms = Prepare(shader);
        var parity = mode == Mode.Column ? 0 : (host.OutputLetterbox.Height + 1) % 2;
        shader.UploadUniforms(uniforms with { WindowPositionParity = parity });
        shader.BindUniformBuffer();
        host.RenderScreenQuad();
    }
}
