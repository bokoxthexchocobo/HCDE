namespace HCDE.Client;

/// <summary>OpenGL stereo presentation and quad-buffer capability checks.</summary>
public sealed class VmStereoPresent1457Slice(VmStereoPresent1457Slice.Host host)
{
    public readonly record struct Rectangle(int Left, int Top, int Width, int Height);
    public readonly record struct ColorMask(bool Red, bool Green, bool Blue, bool Alpha = true);
    public sealed record MenuEntry(int Value, string Label);

    public enum SideBySideMode { Full = 3, Squished = 4, Letterbox = 8 }
    public enum BackBuffer { Both, Left, Right }

    public interface Host
    {
        Rectangle OutputLetterbox { get; set; }
        IReadOnlyList<MenuEntry>? VrModeOptions { get; set; }
        bool IsWindows { get; }
        bool QuadBufferedEnabled { get; }
        void BindOutputFramebuffer();
        void BindDefaultDrawFramebuffer();
        bool SupportsDoubleBuffering();
        bool SupportsStereo();
        void ClearBorders();
        void SetColorMask(ColorMask mask);
        void SetDrawBuffer(BackBuffer buffer);
        void BindEyeTexture(int eye, int unit);
        void DrawPresentTexture(Rectangle bounds, bool applyGamma);
    }

    public void UpdateVrModes(bool considerQuadBuffered)
    {
        if (host.VrModeOptions is not { } options) return;
        var filtered = new List<MenuEntry>(options.Count);
        foreach (var mode in options)
        {
            if (mode.Value == 7 && (!host.IsWindows || !host.QuadBufferedEnabled || !considerQuadBuffered))
                continue;
            filtered.Add(mode);
        }
        host.VrModeOptions = filtered.AsReadOnly();
    }

    public void PresentAnaglyph(bool red, bool green, bool blue)
    {
        host.BindOutputFramebuffer();
        host.ClearBorders();
        try
        {
            host.SetColorMask(new(red, green, blue));
            DrawEye(0, host.OutputLetterbox);
            host.SetColorMask(new(!red, !green, !blue));
            DrawEye(1, host.OutputLetterbox);
        }
        finally
        {
            host.SetColorMask(new(true, true, true));
        }
    }

    public void PresentSideBySide(SideBySideMode mode)
    {
        switch (mode)
        {
            case SideBySideMode.Full:
            case SideBySideMode.Squished:
                host.BindOutputFramebuffer();
                host.ClearBorders();
                DrawHorizontalPair(host.OutputLetterbox);
                break;
            case SideBySideMode.Letterbox:
                host.BindOutputFramebuffer();
                var bounds = host.OutputLetterbox;
                host.OutputLetterbox = bounds with { Top = bounds.Height };
                var bordersCleared = false;
                try
                {
                    host.ClearBorders();
                    bordersCleared = true;
                }
                finally
                {
                    host.OutputLetterbox = bordersCleared ? bounds with { Top = 0 } : bounds;
                }
                var height = bounds.Height / 2;
                DrawHorizontalPair(host.OutputLetterbox with { Top = height / 2, Height = height });
                break;
        }
    }

    private void DrawHorizontalPair(Rectangle bounds)
    {
        var leftWidth = bounds.Width / 2;
        DrawEye(0, bounds with { Width = leftWidth });
        DrawEye(1, bounds with { Left = bounds.Left + leftWidth, Width = bounds.Width - leftWidth });
    }

    public void PresentTopBottom()
    {
        host.BindOutputFramebuffer();
        host.ClearBorders();
        var bounds = host.OutputLetterbox;
        var topHeight = bounds.Height / 2;
        DrawEye(0, bounds with { Top = topHeight, Height = topHeight });
        DrawEye(1, bounds with { Top = 0, Height = bounds.Height - topHeight });
    }

    public bool CheckQuadStereo()
    {
        host.BindDefaultDrawFramebuffer();
        if (!host.SupportsDoubleBuffering()) return false;
        if (host.SupportsStereo()) return true;
        UpdateVrModes(false);
        return false;
    }

    public void PresentQuadStereo()
    {
        var quad = CheckQuadStereo();
        host.BindOutputFramebuffer();
        if (!quad)
        {
            host.ClearBorders();
            DrawEye(0, host.OutputLetterbox);
            return;
        }

        try
        {
            host.SetDrawBuffer(BackBuffer.Left);
            host.ClearBorders();
            DrawEye(0, host.OutputLetterbox);
            host.SetDrawBuffer(BackBuffer.Right);
            host.ClearBorders();
            DrawEye(1, host.OutputLetterbox);
        }
        finally
        {
            host.SetDrawBuffer(BackBuffer.Both);
        }
    }

    private void DrawEye(int eye, Rectangle bounds)
    {
        host.BindEyeTexture(eye, 0);
        host.DrawPresentTexture(bounds, applyGamma: true);
    }
}
