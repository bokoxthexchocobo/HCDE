using System.Numerics;
using Viewport = HCDE.Client.VmHwViewpoint1474Slice;

namespace HCDE.Client;

/// <summary>Coordinates main-view rendering and savegame image capture.</summary>
public sealed class VmHwFrame1475Slice(VmHwFrame1475Slice.Host host)
{
    public enum PixelFormat { Paletted, Rgb, Bgra }
    public readonly record struct ScreenBlend(Vector4 Color, uint Modulation);
    public sealed record CameraTexture(Viewport.Camera Camera, object Target, float AspectRatio,
        float PixelStretch, float FieldOfView);

    public interface Canvas
    {
        object? Target { get; }
        int Width { get; }
        int Height { get; }
        bool NeedsUpdate();
        void Draw(int width, int height);
        void Clear();
        void SetUpdated();
    }

    public interface SoftwareDrawer
    {
        int? RenderView(Viewport.Camera? camera);
    }

    public interface Host
    {
        bool HardwareRenderer { get; }
        bool NoAmbientOcclusion { get; }
        int? TonemapMode { get; }
        bool CapFps { get; }
        bool NoInterpolate { get; }
        bool NoInterpolateView { get; set; }
        double TicFraction { set; }
        double TimeFraction { get; }
        ulong FrameTime { get; }
        ulong FirstFrame { get; set; }
        ulong GetShaderStartTime(Viewport.Camera camera);
        float FieldOfView { get; }
        float WidescreenRatio { get; }
        float Gamma { get; }
        Viewport.Camera SaveCamera { get; }
        IReadOnlyList<Canvas> Canvases { get; }
        IEnumerable<CameraTexture> UpdatedCameraTextures { get; }
        ReadOnlyMemory<uint> BasePalette { get; }
        bool FlipSavePicture { get; }
        void SetVertexBuffer();
        void ResetVertexBuffer();
        void SetTonemapMode(int mode);
        void DisableAmbientOcclusion();
        void SetActiveRenderTarget();
        SoftwareDrawer CreateSoftwareDrawer();
        void ClearFakeFlats();
        void ResetDynamicLightCounters();
        void CheckBenchActive();
        void ResetProfiling();
        void ClearLights();
        void ClearBones();
        void ClearViewpoints();
        void RenderTextureView(object target, Action<Viewport.Bounds> render);
        void SetViewport(Viewport.Bounds? bounds);
        void TransitionScene(bool render);
        int? RenderViewpoint(Viewport.Camera camera, Viewport.Bounds? bounds, float fov, float ratio,
            float fovRatio, bool mainView, bool toScreen, bool isolated);
        void StopFrameTimer();
        void WriteSoftwareSavePicture(Viewport.Camera? camera, Stream file, int width, int height);
        void WaitForCommands(bool finish);
        void UseSaveBuffers(bool enabled);
        void EnableStencil(bool enabled);
        void SetNoSoftLightLevel();
        void CopyScreen(int width, int height, Span<byte> rgb);
        ScreenBlend CalculateBlend(int? sector);
        void WritePng(Stream file, ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> palette, PixelFormat format,
            int width, int height, int start, int pitch, float gamma);
    }

    private SoftwareDrawer? _softwareDrawer;

    public void WritePicture(Stream file, PixelFormat format, Span<byte> pixels, int width, int height,
        int? sector, bool upsideDown)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var pixelSize = format == PixelFormat.Rgb ? 3 : 1;
        var pitch = checked(width * pixelSize);
        var size = checked(pitch * height);
        if (pixels.Length < size)
            throw new ArgumentException("The image buffer is too short.", nameof(pixels));

        var (blend, modulation) = host.CalculateBlend(sector);
        uint[]? palette = null;
        if (format == PixelFormat.Rgb)
        {
            if (modulation != uint.MaxValue)
            {
                var red = ((modulation >> 16) & 255) / 255f;
                var green = ((modulation >> 8) & 255) / 255f;
                var blue = (modulation & 255) / 255f;
                for (var index = 0; index < size; index += 3)
                {
                    pixels[index] = (byte)(pixels[index] * red);
                    pixels[index + 1] = (byte)(pixels[index + 1] * green);
                    pixels[index + 2] = (byte)(pixels[index + 2] * blue);
                }
            }
            var inverse = 1f - blend.W;
            var redBlend = blend.X * blend.W;
            var greenBlend = blend.Y * blend.W;
            var blueBlend = blend.Z * blend.W;
            for (var index = 0; index < size; index += 3)
            {
                pixels[index] = (byte)(pixels[index] * inverse + redBlend);
                pixels[index + 1] = (byte)(pixels[index + 1] * inverse + greenBlend);
                pixels[index + 2] = (byte)(pixels[index + 2] * inverse + blueBlend);
            }
        }
        else if (format == PixelFormat.Paletted)
        {
            palette = new uint[256];
            VmPaletteBlend1396Slice.Blend(host.BasePalette.Span[..palette.Length], palette,
                (byte)blend.X, (byte)blend.Y, (byte)blend.Z, (byte)(blend.W * 255));
        }

        var start = upsideDown ? (height - 1) * pitch : 0;
        host.WritePng(file, pixels, palette, format, width, height, start, upsideDown ? -pitch : pitch, host.Gamma);
    }

    public void WriteSavePicture(Viewport.Camera? camera, Stream file, int width, int height)
    {
        if (!host.HardwareRenderer)
        {
            host.WriteSoftwareSavePicture(camera, file, width, height);
            return;
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var pixels = new byte[checked(width * height * 3)];
        var bounds = new Viewport.Bounds(0, 0, width, height);
        host.WaitForCommands(false);
        host.UseSaveBuffers(true);
        try
        {
            host.TransitionScene(true);
            host.SetTonemapMode(host.TonemapMode ?? 0);
            host.ClearFakeFlats();
            host.ResetVertexBuffer();
            host.SetVertexBuffer();
            ClearFrameBuffers();
            var sector = host.RenderViewpoint(host.SaveCamera, bounds, host.FieldOfView, 1.6f, 1.6f,
                mainView: true, toScreen: false, isolated: true);
            host.EnableStencil(false);
            host.SetNoSoftLightLevel();
            host.CopyScreen(width, height, pixels);
            WritePicture(file, PixelFormat.Rgb, pixels, width, height, sector, host.FlipSavePicture);
        }
        finally
        {
            try { host.SetViewport(null); }
            finally { host.UseSaveBuffers(false); }
        }
    }

    public static ulong CheckTimer(ulong firstFrame, ulong frameTime, ulong shaderStartTime) =>
        firstFrame == 0 || unchecked(frameTime - firstFrame) >= (1UL << 24) || shaderStartTime >= firstFrame
            ? unchecked(frameTime - 1)
            : firstFrame;

    public int? RenderView(Viewport.Camera? camera)
    {
        host.SetVertexBuffer();
        host.ResetVertexBuffer();
        host.SetTonemapMode(host.TonemapMode ?? 0);
        if (host.NoAmbientOcclusion)
            host.DisableAmbientOcclusion();

        int? sector;
        if (!host.HardwareRenderer)
        {
            host.SetActiveRenderTarget();
            _softwareDrawer ??= host.CreateSoftwareDrawer();
            sector = _softwareDrawer.RenderView(camera);
        }
        else
        {
            host.ClearFakeFlats();
            host.ResetDynamicLightCounters();
            host.CheckBenchActive();
            host.ResetProfiling();
            host.TicFraction = host.CapFps || host.NoInterpolate ? 1 : host.TimeFraction;
            ClearFrameBuffers();

            var savedInterpolation = host.NoInterpolateView;
            host.NoInterpolateView = false;
            try
            {
                if (camera is not null)
                    host.FirstFrame = CheckTimer(host.FirstFrame, host.FrameTime, host.GetShaderStartTime(camera));

                foreach (var canvas in host.Canvases)
                {
                    if (canvas.Target is not { } target || !canvas.NeedsUpdate())
                        continue;
                    host.RenderTextureView(target, bounds =>
                    {
                        host.SetViewport(bounds);
                        canvas.Draw(canvas.Width, canvas.Height);
                        canvas.Clear();
                    });
                    canvas.SetUpdated();
                }

                foreach (var texture in host.UpdatedCameraTextures)
                {
                    host.RenderTextureView(texture.Target, bounds =>
                    {
                        var textureRatio = texture.AspectRatio / texture.PixelStretch;
                        host.RenderViewpoint(texture.Camera, bounds, texture.FieldOfView, textureRatio, textureRatio,
                            mainView: false, toScreen: false, isolated: true);
                    });
                }
            }
            finally
            {
                host.NoInterpolateView = savedInterpolation;
            }

            var ratio = host.WidescreenRatio;
            var fovRatio = ratio >= 1.3f ? 1.333333f : ratio;
            host.TransitionScene(true);
            sector = host.RenderViewpoint(camera ?? throw new ArgumentNullException(nameof(camera)), null,
                host.FieldOfView, ratio, fovRatio, mainView: true, toScreen: true, isolated: false);
        }
        host.StopFrameTimer();
        return sector;
    }

    private void ClearFrameBuffers()
    {
        host.ClearLights();
        host.ClearBones();
        host.ClearViewpoints();
    }
}
