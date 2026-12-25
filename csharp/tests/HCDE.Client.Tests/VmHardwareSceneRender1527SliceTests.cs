using System.Numerics;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Render = HCDE.Client.VmHardwareSceneRender1527Slice;
using Setup = HCDE.Client.VmHardwareSceneSetup1526Slice;
using Sub = HCDE.Client.VmHardwareSubsector1523Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Bounds = HCDE.Client.VmHwViewpoint1474Slice.Bounds;
using DrawList = HCDE.Client.VmHardwareDrawList1529Slice;

namespace HCDE.Client.Tests;

public class VmHardwareSceneRender1527SliceTests
{
    private static readonly Draw.Settings Settings = new(480, 0, false, 0, 1, 1, -1, 0);
    private static readonly Render.Options Options = new(new(48, 4d / 3, 1), 0, 0,
        true, true, .4f, .2f, 1, false, true, false);

    [Fact]
    public void MainSceneRunsSkyOpaqueAmbientOcclusionPortalsThenTranslucency()
    {
        var host = new Recorder();
        var (pool, info, renderer) = Create(host);
        info.ViewUniforms = info.ViewUniforms with { Projection = Matrix4x4.CreateScale(1, 2, 1) };
        foreach (var kind in Enum.GetValues<Draw.DrawListKind>())
        {
            DrawList.Item item = kind switch
            {
                Draw.DrawListKind.PlainFlats or Draw.DrawListKind.MaskedFlats => new DrawList.Flat(0, false),
                Draw.DrawListKind.PlainWalls or Draw.DrawListKind.MaskedWalls or Draw.DrawListKind.OffsetMaskedWalls
                    => new DrawList.Wall(default, default, default, default, default, default, 0, 0),
                _ => new DrawList.Sprite(default, default, 0, 0, 0, 0, false)
            };
            info.DrawLists[(int)kind].Add(item with { RenderData = kind });
        }
        var camera = new Render.Camera { RenderFlags = 7, Tracer = new() };
        host.OnBsp = () => camera.RenderFlags = 0;
        renderer.ProcessScene(info, true, Options, camera);
        Assert.True(info.CurrentMapSections[1]);
        Assert.Equal(7u, camera.RenderFlags);
        Assert.Same(camera.Tracer, host.DitherTarget);
        Assert.Equal(new[] { "begin", "dither", "bsp True", "sky 0", "draw PlainWalls False",
            "draw PlainFlats False", "draw MaskedWalls False", "draw MaskedFlats False", "bias -1 -128",
            "draw OffsetMaskedWalls False", "draw Models False", "decals", "ao 2", "bind 0", "portals",
            "draw TranslucentBorder True", "draw Translucent True" }, host.Events);
        Assert.True(host.DepthMask);
        Assert.False(host.Brightmap);
        Assert.Equal(.5f, host.AlphaThreshold);
        pool.EndDrawInfo(info);
    }

    [Fact]
    public void PortalFailureUnwindsDrawInfoAndRebindsOuterStateBeforeStencilRemoval()
    {
        var host = new Recorder();
        var (pool, info, renderer) = Create(host);
        info.ViewpointIndex = 19;
        var portal = new Portal(host) { Fail = true };
        Assert.Throws<InvalidOperationException>(() => renderer.RenderPortal(info, portal, Settings, true));
        Assert.Equal(new[] { "stencil start True", "light -1", "portal contents", "vertex buffer",
            "bind 19", "stencil end True" }, host.Events);
        Assert.Same(info, pool.Current);
        Assert.Equal(0, host.AllocatorResets);
        pool.EndDrawInfo(info);
        Assert.Equal(1, host.AllocatorResets);
    }

    [Fact]
    public void PortalAmbientOcclusionBudgetIsConsumedEvenWhenPortalDeclines()
    {
        var host = new Recorder();
        var (pool, info, renderer) = Create(host);
        var first = new Portal(host);
        var second = new Portal(host) { AllowAmbientOcclusion = true };
        host.OnEndFrame = () =>
        {
            host.OnEndFrame = null;
            foreach (var portal in new[] { first, second })
            {
                portal.OnDraw = inner => renderer.DrawScene(inner, Render.Mode.Portal, Options, null);
                renderer.RenderPortal(info, portal, Settings, true);
            }
        };
        renderer.DrawScene(info, Render.Mode.MainView, Options, null);
        Assert.Single(host.Events, item => item.StartsWith("ao ", StringComparison.Ordinal));
        Assert.Equal(2, host.Events.Count(item => item == "sky 1"));
        pool.EndDrawInfo(info);
    }

    [Fact]
    public void ViewportHudAndSectorStackCoverageUseTheirOwnPasses()
    {
        var host = new Recorder { HasHudModel = true };
        var (pool, info, renderer) = Create(host);
        renderer.Set3DViewport();
        renderer.EndDrawScene(info);
        var matrix = info.ViewUniforms;
        renderer.DrawEndScene2D(info);
        Assert.Equal(new[] { "scissor -1", "clear Color, Depth, Stencil", "viewport 320", "scissor 320",
            "clear Depth", "sprites True", "viewport 640", "scissor -1", "hud uniform", "sprites False",
            "soft light off", "scissor -1" }, host.Events);
        Assert.Same(matrix, info.ViewUniforms);
        Assert.Equal(host.HudProjection, host.HudUniforms!.Projection);
        var portals = new List<Setup.Portal?>();
        var source = new object();
        var subsector = VmHardwareSubsector1523SliceTests.CreateSub();
        renderer.AddSubsectorToPortal(portals, source, subsector);
        renderer.AddSubsectorToPortal(portals, source, subsector);
        Assert.Single(portals);
        Assert.Equal(new[] { subsector, subsector }, host.Stack!.Subsectors);
        pool.EndDrawInfo(info);
    }

    private static (Draw Pool, Draw.DrawInfo Info, Render Renderer) Create(Recorder host)
    {
        var pool = new Draw(host);
        var view = new Draw.View(new(new(0, 0, 1), new(1, 0, 1), 0, 0, 1, 0, 1, 0)
            { FieldOfView = 90 }, default, true);
        var info = pool.StartDrawInfo(new Level(), view, Settings);
        return (pool, info, new(pool, new Setup(host), host));
    }

    private sealed class Level : Draw.Level
    {
        private static readonly Draw.RenderSubsector Sector = new(0, VmHardwareSubsector1523SliceTests.CreateSub().Sector!.Geometry);
        public int MapSectionCount => 2;
        public int SectionCount => 0;
        public int SubsectorCount => 0;
        public int NodeCount => 0;
        public bool HasHeightSectors => false;
        public int LightMode => 2;
        public int LightBlendMode => 0;
        public float ThickFogDistance => -1;
        public float ThickFogMultiplier => 30;
        public Draw.RenderSubsector FindRenderSubsector(Projection.Point position) => Sector with { MapSection = (int)position.X };
    }

    private sealed class Portal(Recorder host) : Render.SectorStackPortal
    {
        public bool AllowAmbientOcclusion { get; init; }
        public bool Fail { get; init; }
        public Action<Draw.DrawInfo>? OnDraw { get; set; }
        public List<Sub.Subsector> Subsectors { get; } = [];
        public void SetupStencil(Draw.DrawInfo outer, bool useStencil) => host.Events.Add($"stencil start {useStencil}");
        public void DrawContents(Draw.DrawInfo inner)
        {
            Assert.Same(this, inner.CurrentPortal);
            host.Events.Add("portal contents");
            if (Fail)
                throw new InvalidOperationException("Portal draw failed.");
            OnDraw?.Invoke(inner);
        }
        public void RemoveStencil(Draw.DrawInfo outer, bool useStencil) => host.Events.Add($"stencil end {useStencil}");
        public void AddSubsector(Sub.Subsector subsector) => Subsectors.Add(subsector);
    }

    private sealed class Recorder : Render.Host, Setup.Host, Draw.Host
    {
        public List<string> Events { get; } = [];
        public Bounds ScreenViewport => new(0, 0, 640, 480);
        public Bounds SceneViewport => new(5, 10, 320, 240);
        public Matrix4x4 HudProjection => Matrix4x4.CreateScale(2);
        public bool HasHudModel { get; init; }
        public bool IsGBufferPass => true;
        public object ConsoleActor { get; } = new();
        public object? DitherTarget { get; private set; }
        public bool DepthMask { get; private set; }
        public bool Brightmap { get; private set; }
        public float AlphaThreshold { get; private set; }
        public Draw.Uniforms? HudUniforms { get; private set; }
        public int AllocatorResets { get; private set; }
        public Portal? Stack { get; private set; }
        public Action? OnEndFrame { get; set; }
        public Action? OnBsp { get; set; }
        public void SetRenderTiming(bool start) { }
        public void SetDepthMask(bool enabled) => DepthMask = enabled;
        public void EnableFog(bool enabled) { }
        public void SetStyle(Render.Style style) { }
        public void SetDepthFunction(Render.DepthFunction function) { }
        public void SetAlphaThreshold(float minimum) => AlphaThreshold = minimum;
        public void ClearDepthBias() { }
        public void SetDepthBias(float factor, float units) => Events.Add($"bias {factor} {units}");
        public void EnableTexture(bool enabled) { }
        public void EnableBrightmap(bool enabled) => Brightmap = enabled;
        public bool HasClipPlanes => true;
        public bool BuffersArePersistent => true;
        public DrawList.SortOptions GetTranslucentSortOptions(Draw.DrawInfo info) => new(0, false);
        public DrawList.Wall MakeWallVertices(DrawList.Wall wall, bool noSplit) => wall;
        public DrawList.Sprite CreateSpriteVertices(DrawList.Sprite sprite) => sprite;
        public void SetGeometryTiming(DrawList.GeometryKind kind, bool start) { }
        public void DrawFlat(Draw.DrawInfo info, DrawList.Flat flat, bool translucent) => RecordDraw(flat, translucent);
        public void DrawWall(Draw.DrawInfo info, DrawList.Wall wall, bool translucent) => RecordDraw(wall, translucent);
        public void DrawSprite(Draw.DrawInfo info, DrawList.Sprite sprite, bool translucent) => RecordDraw(sprite, translucent);
        public void MapVertexBuffer() { }
        public void UnmapVertexBuffer() { }
        public DrawList.ClipSplit GetClipSplit() => new(-1000000, 1000000);
        public void SetClipSplit(DrawList.ClipSplit split) { }
        public void ClearClipSplit() { }
        public void EnableClipDistance(int index, bool enabled) { }
        private void RecordDraw(DrawList.Item item, bool translucent) => Events.Add($"draw {item.RenderData} {translucent}");
        public void DrawDecals(IReadOnlyList<object> decals) => Events.Add("decals");
        public void SetLightIndex(int index) => Events.Add($"light {index}");
        public void BindSceneVertexBuffer() => Events.Add("vertex buffer");
        public void BindViewpoint(int index) => Events.Add($"bind {index}");
        public void UploadHudViewpoint(Draw.Uniforms uniforms) { HudUniforms = uniforms; Events.Add("hud uniform"); }
        public void Clear(Render.ClearBuffers buffers) => Events.Add($"clear {buffers}");
        public void DrawPlayerSprites(Draw.DrawInfo info, bool models) => Events.Add($"sprites {models}");
        public void EnableStencil(bool enabled) { }
        public void SetInitialStencil() { }
        public void SetViewport(Bounds bounds) => Events.Add($"viewport {bounds.Width}");
        public void SetScissor(Bounds bounds) => Events.Add($"scissor {bounds.Width}");
        public void ResetColor() { }
        public void EnableDepthTest(bool enabled) { }
        public void EnableMultisampling(bool enabled) { }
        public void DisableSoftLight() => Events.Add("soft light off");
        public void SetDitherTransparency(object actor) { DitherTarget = actor; Events.Add("dither"); }
        public void RenderFirstSkyPortal(int recursion, Draw.DrawInfo info) => Events.Add($"sky {recursion}");
        public void AmbientOccludeScene(float verticalProjectionScale) => Events.Add($"ao {verticalProjectionScale}");
        public void EndPortalFrame(Draw.DrawInfo info) { Events.Add("portals"); OnEndFrame?.Invoke(); }
        public void BeginPortalScene() => Events.Add("begin");
        public Render.SectorStackPortal CreateSectorStackPortal(object source) => Stack = new(this);
        public int UploadViewpoint(Draw.Uniforms uniforms) => 0;
        public object AllocateDecal() => new();
        public void StartPortalFrame() { }
        public void SetProcessTiming(bool start) { }
        public void Map(Setup.Buffer buffer) { }
        public void Unmap(Setup.Buffer buffer) { }
        public void RenderBsp(Draw.DrawInfo info, bool drawPlayerSprites) { Events.Add($"bsp {drawPlayerSprites}"); OnBsp?.Invoke(); }
        public void HandleMissingTextures(Draw.DrawInfo info) { }
        public void HandleHackedSubsectors(Draw.DrawInfo info) { }
        public void PrepareUnhandledMissingTextures(Draw.DrawInfo info) { }
        public void DispatchRenderHacks(Draw.DrawInfo info) { }
        public double GetGlobalVisibility(double viewWindow, double visibility) => 32;
        public void ResetRenderDataAllocator() => AllocatorResets++;
    }
}
