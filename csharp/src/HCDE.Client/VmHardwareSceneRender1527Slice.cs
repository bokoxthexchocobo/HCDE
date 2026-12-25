using System.Numerics;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Setup = HCDE.Client.VmHardwareSceneSetup1526Slice;
using Sub = HCDE.Client.VmHardwareSubsector1523Slice;
using Bounds = HCDE.Client.VmHwViewpoint1474Slice.Bounds;

namespace HCDE.Client;

/// <summary>Executes the hardware scene passes, including nested portals and HUD rendering.</summary>
public sealed class VmHardwareSceneRender1527Slice(Draw pool, Setup setup, VmHardwareSceneRender1527Slice.Host host)
{
    private static readonly Bounds DisabledScissor = new(0, 0, -1, -1);
    private int _recursion;
    private int _ambientOcclusionPortals;

    public enum Mode { MainView, Offscreen, Portal }
    public enum DrawOrder { Opaque, TranslucentBorder, SortedTranslucent }
    public enum Style { Source, Translucent }
    public enum DepthFunction { Less, LessOrEqual }
    [Flags]
    public enum ClearBuffers { Color = 1, Depth = 2, Stencil = 4 }

    public sealed record Options(Setup.ViewWindow Window, float HardwarePitch, int PlaneMirrorFlags,
        bool SortTextures, bool Textures, float MaskThreshold, float SpriteMaskThreshold,
        int AmbientOcclusionPortals, bool SkyboxAmbientOcclusion, bool DitherTransparency, bool NoSkyClear);

    public sealed class Camera
    {
        public uint RenderFlags { get; set; }
        public object? Tracer { get; init; }
    }

    public interface Portal
    {
        bool AllowAmbientOcclusion { get; }
        void SetupStencil(Draw.DrawInfo outer, bool useStencil);
        void DrawContents(Draw.DrawInfo inner);
        void RemoveStencil(Draw.DrawInfo outer, bool useStencil);
    }

    public interface SectorStackPortal : Portal
    {
        void AddSubsector(Sub.Subsector subsector);
    }

    public interface Host
    {
        Bounds ScreenViewport { get; }
        Bounds SceneViewport { get; }
        Matrix4x4 HudProjection { get; }
        bool HasHudModel { get; }
        bool IsGBufferPass { get; }
        object ConsoleActor { get; }
        void SetRenderTiming(bool start);
        void SetDepthMask(bool enabled);
        void EnableFog(bool enabled);
        void SetStyle(Style style);
        void SetDepthFunction(DepthFunction function);
        void SetAlphaThreshold(float minimum);
        void ClearDepthBias();
        void SetDepthBias(float factor, float units);
        void EnableTexture(bool enabled);
        void EnableBrightmap(bool enabled);
        void Sort(Draw.DrawListKind kind, List<object> items);
        void DrawList(Draw.DrawInfo info, Draw.DrawListKind kind, DrawOrder order);
        void DrawDecals(IReadOnlyList<object> decals);
        void SetLightIndex(int index);
        void BindSceneVertexBuffer();
        void BindViewpoint(int index);
        void UploadHudViewpoint(Draw.Uniforms uniforms);
        void Clear(ClearBuffers buffers);
        void DrawPlayerSprites(Draw.DrawInfo info, bool models);
        void EnableStencil(bool enabled);
        void SetInitialStencil();
        void SetViewport(Bounds bounds);
        void SetScissor(Bounds bounds);
        void ResetColor();
        void EnableDepthTest(bool enabled);
        void EnableMultisampling(bool enabled);
        void DisableSoftLight();
        void SetDitherTransparency(object actor);
        void RenderFirstSkyPortal(int recursion, Draw.DrawInfo info);
        void AmbientOccludeScene(float verticalProjectionScale);
        void EndPortalFrame(Draw.DrawInfo info);
        void BeginPortalScene();
        SectorStackPortal CreateSectorStackPortal(object source);
    }

    public void RenderScene(Draw.DrawInfo info, Options options)
    {
        host.SetRenderTiming(true);
        try
        {
            host.SetDepthMask(true);
            host.EnableFog(true);
            host.SetStyle(Style.Source);
            if (options.SortTextures)
            {
                Sort(Draw.DrawListKind.PlainWalls);
                Sort(Draw.DrawListKind.PlainFlats);
                Sort(Draw.DrawListKind.MaskedWalls);
                Sort(Draw.DrawListKind.MaskedFlats);
                Sort(Draw.DrawListKind.OffsetMaskedWalls);
            }

            host.SetDepthFunction(DepthFunction.Less);
            host.SetAlphaThreshold(0);
            host.ClearDepthBias();
            host.EnableTexture(options.Textures);
            host.EnableBrightmap(true);
            DrawOpaque(Draw.DrawListKind.PlainWalls);
            DrawOpaque(Draw.DrawListKind.PlainFlats);
            host.SetAlphaThreshold(options.MaskThreshold);
            DrawOpaque(Draw.DrawListKind.MaskedWalls);
            DrawOpaque(Draw.DrawListKind.MaskedFlats);
            if (info.DrawLists[(int)Draw.DrawListKind.OffsetMaskedWalls].Count != 0)
            {
                host.SetDepthBias(-1, -128);
                try
                {
                    DrawOpaque(Draw.DrawListKind.OffsetMaskedWalls);
                }
                finally
                {
                    host.ClearDepthBias();
                }
            }

            DrawOpaque(Draw.DrawListKind.Models);
            host.SetStyle(Style.Translucent);
            host.SetDepthFunction(DepthFunction.LessOrEqual);
            host.DrawDecals(info.Decals);
        }
        finally
        {
            host.SetRenderTiming(false);
        }

        void Sort(Draw.DrawListKind kind) => host.Sort(kind, info.DrawLists[(int)kind]);
        void DrawOpaque(Draw.DrawListKind kind) => host.DrawList(info, kind, DrawOrder.Opaque);
    }

    public void RenderTranslucent(Draw.DrawInfo info, Options options)
    {
        host.SetRenderTiming(true);
        try
        {
            host.SetAlphaThreshold(options.SpriteMaskThreshold);
            host.SetStyle(Style.Translucent);
            host.EnableBrightmap(true);
            host.DrawList(info, Draw.DrawListKind.TranslucentBorder, DrawOrder.TranslucentBorder);
            host.SetDepthMask(false);
            host.DrawList(info, Draw.DrawListKind.Translucent, DrawOrder.SortedTranslucent);
        }
        finally
        {
            host.EnableBrightmap(false);
            host.SetAlphaThreshold(.5f);
            host.SetDepthMask(true);
            host.SetRenderTiming(false);
        }
    }

    public void RenderPortal(Draw.DrawInfo outer, Portal portal, Draw.Settings settings, bool useStencil)
    {
        var level = outer.Level ?? throw new InvalidOperationException("Portal rendering requires an active level.");
        portal.SetupStencil(outer, useStencil);
        try
        {
            var inner = pool.StartDrawInfo(level, outer.Viewpoint, settings, outer.ViewUniforms);
            try
            {
                inner.CurrentPortal = portal;
                host.SetLightIndex(-1);
                portal.DrawContents(inner);
            }
            finally
            {
                pool.EndDrawInfo(inner);
            }
        }
        finally
        {
            host.BindSceneVertexBuffer();
            host.BindViewpoint(outer.ViewpointIndex);
            portal.RemoveStencil(outer, useStencil);
        }
    }

    public void EndDrawScene(Draw.DrawInfo info)
    {
        host.EnableFog(false);
        if (host.HasHudModel)
        {
            host.Clear(ClearBuffers.Depth);
            host.DrawPlayerSprites(info, models: true);
        }

        host.EnableStencil(false);
        host.SetViewport(host.ScreenViewport);
        RestoreDrawingState();
    }

    public void DrawEndScene2D(Draw.DrawInfo info)
    {
        host.UploadHudViewpoint(info.ViewUniforms with
        {
            ViewMatrix = Matrix4x4.Identity,
            Projection = host.HudProjection
        });
        host.EnableDepthTest(false);
        host.EnableMultisampling(false);
        host.DrawPlayerSprites(info, models: false);
        host.DisableSoftLight();
        RestoreDrawingState();
    }

    public void Set3DViewport()
    {
        host.SetScissor(DisabledScissor);
        host.Clear(ClearBuffers.Color | ClearBuffers.Depth | ClearBuffers.Stencil);
        var bounds = host.SceneViewport;
        host.SetViewport(bounds);
        host.SetScissor(bounds);
        host.EnableMultisampling(true);
        host.EnableDepthTest(true);
        host.EnableStencil(true);
        host.SetInitialStencil();
    }

    public void DrawScene(Draw.DrawInfo info, Mode mode, Options options, Camera? camera)
    {
        var applyAmbientOcclusion = false;
        switch (mode)
        {
            case Mode.MainView:
                _ambientOcclusionPortals = options.AmbientOcclusionPortals;
                applyAmbientOcclusion = true;
                if (options.DitherTransparency && info.Viewpoint.OutOfBounds)
                    host.SetDitherTransparency(camera?.Tracer ?? host.ConsoleActor);
                break;
            case Mode.Offscreen:
                _ambientOcclusionPortals = 0;
                break;
            case Mode.Portal when _ambientOcclusionPortals > 0:
                applyAmbientOcclusion = (info.CurrentPortal as Portal)?.AllowAmbientOcclusion == true ||
                    options.SkyboxAmbientOcclusion;
                _ambientOcclusionPortals--;
                break;
        }

        if (camera is not null)
        {
            var savedFlags = camera.RenderFlags;
            try
            {
                CollectScene(mode == Mode.MainView);
            }
            finally
            {
                camera.RenderFlags = savedFlags;
            }
        }
        else
        {
            CollectScene(false);
        }

        host.SetDepthMask(true);
        if (!options.NoSkyClear)
            host.RenderFirstSkyPortal(_recursion, info);
        RenderScene(info, options);
        if (applyAmbientOcclusion && host.IsGBufferPass)
        {
            host.AmbientOccludeScene(info.ViewUniforms.Projection.M22);
            host.BindViewpoint(info.ViewpointIndex);
        }

        _recursion++;
        try
        {
            host.EndPortalFrame(info);
        }
        finally
        {
            _recursion--;
        }
        RenderTranslucent(info, options);

        void CollectScene(bool drawPlayerSprites) =>
            setup.CreateScene(info, options.Window, options.HardwarePitch, options.PlaneMirrorFlags, drawPlayerSprites);
    }

    public void ProcessScene(Draw.DrawInfo info, bool toScreen, Options options, Camera? camera)
    {
        host.BeginPortalScene();
        pool.UpdateCurrentMapSection(info);
        DrawScene(info, toScreen ? Mode.MainView : Mode.Offscreen, options, camera);
    }

    public void AddSubsectorToPortal(List<Setup.Portal?> portals, object source, Sub.Subsector subsector)
    {
        var portal = Setup.FindPortal(portals, source);
        if (portal is null)
        {
            portal = new(source, host.CreateSectorStackPortal(source));
            portals.Add(portal);
        }
        ((SectorStackPortal)portal.Payload).AddSubsector(subsector);
    }

    private void RestoreDrawingState()
    {
        host.SetStyle(Style.Translucent);
        host.ResetColor();
        host.EnableTexture(true);
        host.SetScissor(DisabledScissor);
    }
}
