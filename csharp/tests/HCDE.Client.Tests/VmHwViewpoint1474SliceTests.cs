using HCDE.Playsim;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Budget = HCDE.Client.VmHwShadowBudget1473Slice;
using Render = HCDE.Client.VmHwViewpoint1474Slice;

namespace HCDE.Client.Tests;

public class VmHwViewpoint1474SliceTests
{
    [Fact]
    public void CollectionScoresPortalRelativePositionsAndKeepsStableTiesAndWorldRows()
    {
        var map = new VmShadowMap1265 { Quality = 512, MaxLights = 2 };
        var host = new RecordingHost(map) { ForceAllLights = true };
        var renderer = new Render(map, new Budget(map, host), host);
        var far = new Render.Light(new(30, 0, 0), 1, 0);
        var shifted = new Render.Light(new(97, 0, 0), 2, 1);
        var tied = new Render.Light(new(3, 0, 0), 2, 0);
        var gated = new Render.Light(default, 1, 0, MinQuality: 4);
        var optedOut = new Render.Light(default, 1, 0, DontShadowmap: true);
        var inactive = new Render.Light(default, 1, 0, Active: false, Shadowmapped: true);
        var rows = Enumerable.Repeat(77f, VmShadowMap1265.LightFloats).ToArray();
        renderer.CollectLights([far, shifted, tied, gated, optedOut, inactive], default, 0, rows);

        Assert.Equal((0, 1), (shifted.ShadowIndex, tied.ShadowIndex));
        Assert.Equal(1024, far.ShadowIndex);
        Assert.Equal(1024, gated.ShadowIndex);
        Assert.Equal(1024, optedOut.ShadowIndex);
        Assert.Equal(1024, inactive.ShadowIndex);
        Assert.Equal(new[] { 97f, 0, 0, 2, 3, 0, 0, 2 }, rows[..8]);
        Assert.All(rows[8..], value => Assert.Equal(0, value));
        Assert.Equal((6, 3, 2, 1, 1), (map.LightsProcessed, map.LightsEligible, map.LightsShadowmapped,
            map.LightsBudgetedOut, renderer.LightsGatedByQuality));

        map.MaxLights = 0;
        renderer.CollectLights([shifted, tied], default, 0, rows);
        Assert.Equal(1024, shifted.ShadowIndex);
        Assert.Equal(1, map.LightRowsUpdated);
        Assert.All(rows, value => Assert.Equal(0, value));
    }

    [Fact]
    public void MainScreenViewCollectsLightListAndRunsStereoPassesWithSeparateProjections()
    {
        var map = new VmShadowMap1265 { Enabled = true, MaxLights = 16 };
        var host = new RecordingHost(map) { UseSsao = true, EyeCount = 2 };
        var renderer = new Render(map, new Budget(map, host), host);
        var light = new Render.Light(new(4, 0, 0), 1, 0, Shadowmapped: true);
        var tree = new object();
        var mesh = new object();
        var level = new Render.Level([light], false, false, true, tree, mesh, null);
        var view = new Render.View(new(1, 2, 3), 80, 5, null);
        var camera = new Render.Camera(level, new(0, 0, 4), true);

        Assert.Equal(5, renderer.RenderViewpoint(view, camera, null, 90, 1.5f, 2, true, true));
        Assert.Same(tree, host.Tree);
        Assert.Same(mesh, host.Mesh);
        Assert.Equal(0, light.ShadowIndex);
        Assert.Equal(new[] { (0.5f, true), (2f, false), (0.5f, true), (2f, false) }, host.Projections);
        Assert.Equal(new[] { new Point(2, 12, 3), new Point(3, 12, 3) }, host.Positions);
        Assert.Equal(new[] { "frame", "tree", "upload", "mesh", "attenuate:True", "eyes:True", "first",
            "viewport", "target:True", "gbuffer:True", "buffers:3", "start", "3d", "area", "fullbright:True",
            "map:4", "fov:90", "projection", "view", "scene:True", "post:begin", "drawend:5", "gbuffer:False",
            "buffers:1", "post", "2d:5", "post:end", "map:0", "end", "next:2",
            "viewport", "target:True", "gbuffer:True", "buffers:3", "start", "3d", "area", "fullbright:True",
            "map:4", "fov:90", "projection", "view", "scene:True", "post:begin", "drawend:5", "gbuffer:False",
            "buffers:1", "post", "2d:5", "post:end", "map:0", "end" }, host.Calls);

        host.Calls.Clear();
        renderer.RenderViewpoint(view, camera with { Level = level with { NoShadowmap = true } },
            null, 90, 1.5f, 2, true, true);
        Assert.Null(host.Tree);
        Assert.Null(map.Collect);
        Assert.DoesNotContain("upload", host.Calls);
    }

    [Fact]
    public void OffscreenMainViewRunsPostprocessingWithoutClosingTheScreenScene()
    {
        var map = new VmShadowMap1265 { Enabled = true, MaxLights = 16 };
        var host = new RecordingHost(map);
        var renderer = new Render(map, new Budget(map, host), host);
        var level = new Render.Level([], true, false, false, new object(), null, new() { ShadowProfile = 4 });
        renderer.RenderViewpoint(new(default, 0, 5, null), new(level, default, false),
            null, 90, 1, 1, true, false);

        Assert.Equal(0, host.ShadowProfile);
        Assert.Null(host.Tree);
        Assert.Null(map.Collect);
        Assert.Contains("eyes:False", host.Calls);
        Assert.Contains("scene:False", host.Calls);
        Assert.Contains("2d:5", host.Calls);
        Assert.DoesNotContain("drawend:5", host.Calls);
    }

    private sealed class RecordingHost(VmShadowMap1265 map) : Render.Host, Render.Scene, Budget.ProfileSettings
    {
        public Budget.Device Device { get; } = new(true, true, 8192);
        public int ShadowProfile { get; set; }
        public bool UseSsao { get; init; }
        public bool ForceAllLights { get; init; }
        public bool GBufferPass { get; private set; }
        public int DrawBufferCount => GBufferPass ? 3 : 1;
        public int EyeCount { get; init; } = 1;
        public object? Tree { get; private set; }
        public object? Mesh { get; private set; }
        public object CameraPlayer { get; } = new();
        public Render.View Viewpoint { get; private set; } = new(default, 0, null, null);
        public List<string> Calls { get; } = [];
        public List<(float FovRatio, bool Orthographic)> Projections { get; } = [];
        public List<Point> Positions { get; } = [];

        public Point PortalOffset(int from, int to) => from == to ? default : new(-100, 0, 0);
        public Render.View SetupFrame(Render.View view, Render.Camera camera) { Calls.Add("frame"); return view; }
        public void SetShadowTree(object? tree)
        {
            map.NewTree = tree is not null && !ReferenceEquals(Tree, tree);
            Tree = tree;
            Calls.Add("tree");
        }
        public void UpdateShadowMap() { Calls.Add("upload"); Assert.True(map.PerformUpdate()); }
        public void SetLevelMesh(object? mesh) { Mesh = mesh; Calls.Add("mesh"); }
        public void SetAttenuation(bool enabled) => Calls.Add($"attenuate:{enabled}");
        public IReadOnlyList<Render.Eye> GetEyes(bool mainScreenView)
        {
            Calls.Add($"eyes:{mainScreenView}");
            return Enumerable.Range(1, EyeCount).Select(index => (Render.Eye)new TestEye(this, index)).ToArray();
        }
        public void FirstEye() => Calls.Add("first");
        public void NextEye(int count) => Calls.Add($"next:{count}");
        public void SetViewport(Render.Bounds? bounds) => Calls.Add("viewport");
        public void SetSceneRenderTarget(bool useSsao) => Calls.Add($"target:{useSsao}");
        public void SetGBufferPass(bool enabled) { GBufferPass = enabled; Calls.Add($"gbuffer:{enabled}"); }
        public void EnableDrawBuffers(int count) => Calls.Add($"buffers:{count}");
        public Render.Scene StartScene(Render.View view) { Viewpoint = view; Calls.Add("start"); return this; }
        public void SetSpecialColormap(int colormap, float flash) => Calls.Add($"map:{colormap}");
        public void BeginPostProcess() => Calls.Add("post:begin");
        public void PostProcessScene(int colormap, float flash, Action draw2D) { Calls.Add("post"); draw2D(); }
        public void EndPostProcess() => Calls.Add("post:end");
        public void Set3DViewport() => Calls.Add("3d");
        public void SetViewArea()
        {
            var position = Viewpoint.Position;
            Viewpoint = Viewpoint with { Position = position with { Y = position.Y + 10 } };
            Calls.Add("area");
        }
        public int SetFullbrightFlags(object? player) { Calls.Add($"fullbright:{player is not null}"); return 4; }
        public void SetFieldOfView(float degrees) => Calls.Add($"fov:{degrees}");
        public void SetProjection(VmVsMatrix primary, VmVsMatrix secondary) => Calls.Add("projection");
        public void SetupView(Point shiftedPosition) { Positions.Add(shiftedPosition); Calls.Add("view"); }
        public void Process(bool toScreen) => Calls.Add($"scene:{toScreen}");
        public void EndDrawScene(int? sector) => Calls.Add($"drawend:{sector}");
        public void DrawEndScene2D(int? sector) => Calls.Add($"2d:{sector}");
        public void End() => Calls.Add("end");

        private sealed class TestEye(RecordingHost host, int shift) : Render.Eye
        {
            public VmVsMatrix Projection(float fov, float ratio, float fovRatio, bool orthographic)
            {
                host.Projections.Add((fovRatio, orthographic));
                return new();
            }
            public Point Shift(double yawDegrees) => new(shift, 0, 0);
        }
    }
}
