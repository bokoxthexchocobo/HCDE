using Stereo = HCDE.Client.VmStereoPresent1457Slice;

namespace HCDE.Client.Tests;

public class VmStereoPresent1457SliceTests
{
    private sealed class Host : Stereo.Host
    {
        private int eye;
        public Stereo.Rectangle OutputLetterbox { get; set; } = new(10, 5, 101, 81);
        public IReadOnlyList<Stereo.MenuEntry>? VrModeOptions { get; set; } = [new(3, "Side by side"), new(7, "Quad")];
        public bool IsWindows { get; init; } = true;
        public bool QuadBufferedEnabled { get; init; } = true;
        public bool DoubleBuffered { get; set; } = true;
        public bool StereoSupported { get; set; }
        public bool FailDraw { get; set; }
        public bool FailClear { get; set; }
        public List<string> Calls { get; } = [];
        public List<Stereo.Rectangle> Borders { get; } = [];
        public List<Stereo.ColorMask> Masks { get; } = [];
        public List<Stereo.BackBuffer> Buffers { get; } = [];
        public List<(int Eye, Stereo.Rectangle Bounds)> Draws { get; } = [];
        public void BindOutputFramebuffer() => Calls.Add("output");
        public void BindDefaultDrawFramebuffer() => Calls.Add("default");
        public bool SupportsDoubleBuffering() { Calls.Add("double"); return DoubleBuffered; }
        public bool SupportsStereo() { Calls.Add("stereo"); return StereoSupported; }
        public void ClearBorders()
        {
            Borders.Add(OutputLetterbox);
            if (FailClear) throw new InvalidOperationException("Border clear failed.");
        }
        public void SetColorMask(Stereo.ColorMask mask) => Masks.Add(mask);
        public void SetDrawBuffer(Stereo.BackBuffer buffer) => Buffers.Add(buffer);
        public void BindEyeTexture(int index, int unit)
        {
            Assert.Equal(0, unit);
            eye = index;
        }
        public void DrawPresentTexture(Stereo.Rectangle bounds, bool applyGamma)
        {
            Assert.True(applyGamma);
            if (FailDraw) throw new InvalidOperationException("Draw failed.");
            Draws.Add((eye, bounds));
        }
    }

    [Fact]
    public void SplitPresentationsPreserveOddPixelsAndRestoreLetterboxForScreenshots()
    {
        var host = new Host();
        var present = new Stereo(host);
        present.PresentSideBySide(Stereo.SideBySideMode.Squished);
        Assert.Equal(new[] { (0, new Stereo.Rectangle(10, 5, 50, 81)),
            (1, new Stereo.Rectangle(60, 5, 51, 81)) }, host.Draws);

        host.Draws.Clear();
        present.PresentSideBySide(Stereo.SideBySideMode.Letterbox);
        Assert.Equal(81, host.Borders[^1].Top);
        Assert.Equal(0, host.OutputLetterbox.Top);
        Assert.Equal(new[] { (0, new Stereo.Rectangle(10, 20, 50, 40)),
            (1, new Stereo.Rectangle(60, 20, 51, 40)) }, host.Draws);

        host.Draws.Clear();
        present.PresentTopBottom();
        Assert.Equal(new[] { (0, new Stereo.Rectangle(10, 40, 101, 40)),
            (1, new Stereo.Rectangle(10, 0, 101, 41)) }, host.Draws);
    }

    [Fact]
    public void FailedLetterboxClearRestoresTheOriginalOutputBounds()
    {
        var host = new Host { FailClear = true };
        var bounds = host.OutputLetterbox;
        var present = new Stereo(host);
        Assert.Throws<InvalidOperationException>(() => present.PresentSideBySide(Stereo.SideBySideMode.Letterbox));
        Assert.Equal(bounds, host.OutputLetterbox);
        Assert.Empty(host.Draws);
    }

    [Fact]
    public void AnaglyphUsesComplementaryMasksAndRestoresColorWrites()
    {
        var host = new Host();
        var present = new Stereo(host);
        present.PresentAnaglyph(true, true, false);
        Assert.Equal(new Stereo.ColorMask[] { new(true, true, false), new(false, false, true), new(true, true, true) },
            host.Masks);
        Assert.Equal(new[] { (0, host.OutputLetterbox), (1, host.OutputLetterbox) }, host.Draws);
        host.FailDraw = true;
        Assert.Throws<InvalidOperationException>(() => present.PresentAnaglyph(true, false, false));
        Assert.Equal(new Stereo.ColorMask(true, true, true), host.Masks[^1]);
    }

    [Fact]
    public void QuadProbeKeepsOptionsUntilAUsableContextRejectsStereo()
    {
        var host = new Host { DoubleBuffered = false };
        var present = new Stereo(host);
        present.PresentQuadStereo();
        Assert.Equal(new[] { "default", "double", "output" }, host.Calls);
        Assert.Equal(2, host.VrModeOptions!.Count);
        Assert.Equal(0, Assert.Single(host.Draws).Eye);

        host.DoubleBuffered = true;
        Assert.False(present.CheckQuadStereo());
        Assert.Equal(3, Assert.Single(host.VrModeOptions!).Value);
    }

    [Fact]
    public void QuadPresentationSelectsBothEyeBuffersThenRestoresTheDefault()
    {
        var host = new Host { StereoSupported = true };
        var present = new Stereo(host);
        present.UpdateVrModes(true);
        Assert.Equal(2, host.VrModeOptions!.Count);
        present.PresentQuadStereo();
        Assert.Equal(new[] { Stereo.BackBuffer.Left, Stereo.BackBuffer.Right, Stereo.BackBuffer.Both }, host.Buffers);
        Assert.Equal(new[] { (0, host.OutputLetterbox), (1, host.OutputLetterbox) }, host.Draws);
        Assert.Equal(2, host.Borders.Count);

        var otherPlatform = new Host { IsWindows = false };
        new Stereo(otherPlatform).UpdateVrModes(true);
        Assert.Equal(3, Assert.Single(otherPlatform.VrModeOptions!).Value);
    }
}
