using System.Numerics;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Scene = HCDE.Client.VmHardwareSceneSetup1526Slice;

namespace HCDE.Client.Tests;

public class VmHardwareSceneSetup1526SliceTests
{
    private static readonly Scene.ViewWindow Window = new(48, 4d / 3, 1);

    [Theory]
    [InlineData(int.MinValue, 2, Scene.FullbrightMode.Torch, 3, 6, 1, 0)]
    [InlineData(0, 2, Scene.FullbrightMode.None, 3, 3, 5, 7)]
    [InlineData(0, -1, Scene.FullbrightMode.Torch, 1, 0, 1, 7)]
    [InlineData(0, -1, Scene.FullbrightMode.Nightvision, 1, 0, 7, 7)]
    public void FixedColormapTakesPrecedenceAndVisionFlagsFollowMode(int playerLight, int colormap,
        Scene.FullbrightMode mode, int stealth, int expectedColormap, int expectedFlags, int expectedLight)
    {
        var info = CreateInfo();
        var extra = 7;
        Assert.Equal(expectedColormap,
            Scene.SetFullbrightFlags(info, new(playerLight, colormap, 0, false, mode), stealth, ref extra));
        Assert.Equal(expectedFlags, info.FullbrightFlags);
        Assert.Equal(expectedLight, extra);
        Assert.Equal(0, Scene.SetFullbrightFlags(info, null, stealth, ref extra));
        Assert.Equal(0, info.FullbrightFlags);
    }

    [Fact]
    public void FrustumUsesDistinctPitchLimitsAndAspectForOutOfBounds()
    {
        var view = CreateInfo().Viewpoint with { OutOfBounds = false };
        Assert.Equal(560731841u, Scene.FrustumAngle(view, Window, 0));
        Assert.Equal(uint.MaxValue, Scene.FrustumAngle(view, Window, 47));
        var outside = view with { OutOfBounds = true };
        Assert.Equal(uint.MaxValue, Scene.FrustumAngle(outside, Window, 11));
        Assert.Equal(uint.MaxValue, Scene.FrustumAngle(outside, Window with { AspectMultiplier = 36 }, 90));
        Assert.InRange(Scene.FrustumAngle(outside, Window, 0), 1u, 0x3fffffffu);
    }

    [Fact]
    public void SetupViewUploadsSwizzledCameraAndMirroredMatrixWithTracerOffset()
    {
        var host = new Recorder();
        var scene = new Scene(host);
        var view = CreateInfo();
        var tracer = new Projection.Point(9, 8, 7);
        scene.SetupView(view, Window, new(0, 0, 10, tracer), new(1, 2, 3),
            pixelStretch: 2, mirror: true, planeMirror: true);
        Assert.Equal(tracer, view.Viewpoint.Projection.OffsetPosition);
        Assert.Equal(new Vector4(1, 3, 2, 0), view.ViewUniforms.CameraPosition);
        Assert.Equal(new Vector3(-1, 6, -2), view.ViewUniforms.ViewMatrix.Translation);
        Assert.Equal(-2, view.ViewUniforms.ViewMatrix.M22);
        Assert.Equal(-.5f, view.ViewUniforms.NormalView.M22);
        Assert.Equal(12, view.ViewpointIndex);
        Assert.Same(view.ViewUniforms, host.Uploaded);
    }

    [Fact]
    public void SceneCollectsBspAndHacksBeforeUnmappingInNativeOrder()
    {
        var info = CreateInfo();
        var host = new Recorder();
        var scene = new Scene(host);
        scene.CreateScene(info, Window, 5, 1, true);
        Assert.Equal(-.25, info.Viewpoint.Projection.PitchSin);
        Assert.NotEmpty(info.Horizontal.Ranges);
        Assert.NotEmpty(info.Vertical.Ranges);
        Assert.Equal(new[] { "portal", "start", "map Vertices", "map Lights", "map Bones", "bsp True",
            "missing", "hacked", "unhandled", "dispatch", "unmap Lights", "unmap Bones", "unmap Vertices", "stop" },
            host.Events);
    }

    [Fact]
    public void FailureDuringMappingReleasesOnlyMappedBuffersAndStopsTiming()
    {
        var host = new Recorder { FailAt = Scene.Buffer.Bones };
        Assert.Throws<InvalidOperationException>(() => new Scene(host).CreateScene(CreateInfo(), Window, 0, 0, false));
        Assert.Equal(new[] { "portal", "start", "map Vertices", "map Lights", "map Bones",
            "unmap Lights", "unmap Vertices", "stop" }, host.Events);
    }

    [Fact]
    public void PortalLookupUsesIdentityAndDecalsAreRoutedToSeparatePasses()
    {
        var key = new object();
        var earlier = new Scene.Portal(key, new());
        var recent = new Scene.Portal(key, new());
        Assert.Same(recent, Scene.FindPortal([earlier, recent, new(new(), new())], key));
        Assert.Null(Scene.FindPortal([earlier, null, new(new(), new())], key));
        var info = CreateInfo();
        var scene = new Scene(new Recorder());
        Assert.Same(scene.AddDecal(info, false), Assert.Single(info.Decals));
        Assert.Same(scene.AddDecal(info, true), Assert.Single(info.MirrorDecals));
    }

    private static Draw.DrawInfo CreateInfo() => new()
    {
        Viewpoint = new(new(new(1, 2, 3), default, 270, 0, 1, 0, 1, .25)
            { FieldOfView = 90, CameraOffsetLength = 10 }, default, true),
        Horizontal = new(),
        Vertical = new()
    };

    private sealed class Recorder : Scene.Host
    {
        public List<string> Events { get; } = [];
        public Draw.Uniforms? Uploaded { get; private set; }
        public Scene.Buffer? FailAt { get; init; }
        public int UploadViewpoint(Draw.Uniforms uniforms) { Uploaded = uniforms; return 12; }
        public object AllocateDecal() => new();
        public void StartPortalFrame() => Events.Add("portal");
        public void SetProcessTiming(bool start) => Events.Add(start ? "start" : "stop");
        public void Map(Scene.Buffer buffer)
        {
            Events.Add($"map {buffer}");
            if (buffer == FailAt)
                throw new InvalidOperationException("Map failed.");
        }
        public void Unmap(Scene.Buffer buffer) => Events.Add($"unmap {buffer}");
        public void RenderBsp(Draw.DrawInfo info, bool drawPlayerSprites) => Events.Add($"bsp {drawPlayerSprites}");
        public void HandleMissingTextures(Draw.DrawInfo info) => Events.Add("missing");
        public void HandleHackedSubsectors(Draw.DrawInfo info) => Events.Add("hacked");
        public void PrepareUnhandledMissingTextures(Draw.DrawInfo info) => Events.Add("unhandled");
        public void DispatchRenderHacks(Draw.DrawInfo info) => Events.Add("dispatch");
    }
}
