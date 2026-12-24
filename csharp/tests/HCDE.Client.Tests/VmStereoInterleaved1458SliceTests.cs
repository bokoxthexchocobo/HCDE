using Present = HCDE.Client.VmStereoInterleaved1458Slice;
using Stereo = HCDE.Client.VmStereoPresent1457Slice;

namespace HCDE.Client.Tests;

public class VmStereoInterleaved1458SliceTests
{
    private sealed class Lease(List<string> calls) : IDisposable
    {
        public void Dispose() => calls.Add("restore");
    }

    private sealed class Shader(List<string> calls) : Present.Shader
    {
        public List<Present.Uniforms> Uploads { get; } = [];
        public Present.Uniforms CurrentUniforms { get; private set; } =
            new(0, 0, 0, 0, 0, 8, 2, 0, 0, 0, 0, 0, 4);
        public void Bind() => calls.Add("shader bind");
        public void UploadUniforms(Present.Uniforms uniforms)
        {
            calls.Add("upload");
            Uploads.Add(uniforms);
            CurrentUniforms = uniforms;
        }
        public void BindUniformBuffer() => calls.Add("buffer bind");
    }

    private sealed class Host : Present.Host
    {
        public List<string> Calls { get; } = [];
        public Shader Program { get; }
        public Stereo.Rectangle OutputLetterbox { get; set; } = new(10, 20, 800, 600);
        public IReadOnlyList<Stereo.MenuEntry>? VrModeOptions { get; set; }
        public bool IsWindows => true;
        public bool QuadBufferedEnabled => true;
        public Present.Mode CurrentMode { get; set; }
        public int CurrentEye => 1;
        public bool HardwareGammaActive { get; set; }
        public Present.ColorControls Colors { get; set; } = new(0, 4, -20, -1, 7, 3, 5);
        public Stereo.Rectangle ScreenViewport => new(0, 0, 750, 300);
        public (int Width, int Height) RenderBufferSize { get; set; } = (1000, 500);
        public int EyeCount { get; set; } = 2;
        public bool FailRender { get; set; }
        public Host() => Program = new Shader(Calls);

        public void BindOutputFramebuffer() => Calls.Add("output");
        public void BindDefaultDrawFramebuffer() => Calls.Add("default");
        public bool SupportsDoubleBuffering() => true;
        public bool SupportsStereo() => true;
        public void ClearBorders() => Calls.Add("clear");
        public void SetColorMask(Stereo.ColorMask mask) => Calls.Add($"mask {mask.Red}/{mask.Green}/{mask.Blue}");
        public void SetDrawBuffer(Stereo.BackBuffer buffer) => Calls.Add($"buffer {buffer}");
        public void BindEyeTexture(int eye, int unit) => Calls.Add($"eye {eye}/{unit}");
        public void DrawPresentTexture(Stereo.Rectangle bounds, bool applyGamma) => Calls.Add($"draw {bounds.Width}/{applyGamma}");
        public int GetEyeCount(bool allowVr) { Calls.Add($"eyes {allowVr}"); return EyeCount; }
        public void BlitToEyeTexture(int eye, bool invalidate) => Calls.Add($"blit {eye}/{invalidate}");
        public Present.Shader GetShader(Present.Mode mode)
        {
            Calls.Add($"shader {mode}");
            return Program;
        }
        public IDisposable SavePostProcessState(int textureBindings)
        {
            Calls.Add($"save {textureBindings}");
            return new Lease(Calls);
        }
        public void SetActiveTexture(int unit) => Calls.Add($"active {unit}");
        public void SetNearestTextureFilters() => Calls.Add("nearest");
        public void SetViewport(Stereo.Rectangle rectangle) => Calls.Add($"viewport {rectangle.Left}/{rectangle.Top}");
        public void RenderScreenQuad()
        {
            Calls.Add("render");
            if (FailRender) throw new InvalidOperationException("Quad draw failed.");
        }
    }

    [Theory]
    [InlineData(Present.Mode.Column, 600, 0)]
    [InlineData(Present.Mode.Row, 600, 1)]
    [InlineData(Present.Mode.Checker, 601, 0)]
    public void InterleavedModesPreserveNativeUniformOrderAndParity(Present.Mode mode, int height, int parity)
    {
        var host = new Host { CurrentMode = mode, OutputLetterbox = new(10, 20, 800, height) };
        new Present(host).PresentStereo();
        Assert.Equal(new[]
        {
            "eyes True", "blit 1/False", "save 2", $"shader {mode}", "output", "clear", "eye 0/0", "eye 1/1",
            "active 0", "nearest", "active 1", "nearest", "viewport 10/20", "shader bind", "upload", "buffer bind",
            "upload", "buffer bind", "render", "restore"
        }, host.Calls);
        var expected = new Present.Uniforms(10, 3, -15, 0, 5, 3, 0, 31, .75f, .6f, 0, 0, 4);
        Assert.Equal(new[] { expected, expected with { WindowPositionParity = parity } }, host.Program.Uploads);
    }

    [Fact]
    public void HardwareGammaKeepsTheShaderFormulaAndRestoresStateOnDrawFailure()
    {
        var host = new Host { CurrentMode = Present.Mode.Row, HardwareGammaActive = true, FailRender = true };
        host.Colors = host.Colors with { DitherBits = -1 };
        Assert.Throws<InvalidOperationException>(() => new Present(host).PresentStereo());
        Assert.Equal("restore", host.Calls[^1]);
        Assert.Equal(new Present.Uniforms(1, 1, 1, 0, 1, 8, 0, 255, .75f, .6f, 0, 0, 1),
            host.Program.Uploads[^1]);
    }

    [Fact]
    public void InvalidRenderBufferSizeAbortsBeforeUploadingUniforms()
    {
        var host = new Host { CurrentMode = Present.Mode.Row, RenderBufferSize = (1000, 0) };
        Assert.Throws<InvalidOperationException>(() => new Present(host).PresentStereo());
        Assert.Empty(host.Program.Uploads);
        Assert.DoesNotContain("output", host.Calls);
        Assert.Equal("restore", host.Calls[^1]);
    }

    [Fact]
    public void DispatchUsesExistingStereoEffectsAndBlitsOnlyWithMultipleEyes()
    {
        var host = new Host { CurrentMode = Present.Mode.RedCyan, EyeCount = 1 };
        var presenter = new Present(host);
        presenter.PresentStereo();
        Assert.Equal(new[]
        {
            "eyes True", "output", "clear", "mask True/False/False", "eye 0/0", "draw 800/True",
            "mask False/True/True", "eye 1/0", "draw 800/True", "mask True/True/True"
        }, host.Calls);
        host.Calls.Clear();
        host.CurrentMode = 0;
        host.EyeCount = 2;
        presenter.PresentStereo();
        Assert.Equal(new[] { "eyes True", "blit 1/False" }, host.Calls);
    }
}
