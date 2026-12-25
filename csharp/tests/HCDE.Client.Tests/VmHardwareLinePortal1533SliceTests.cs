using System.Numerics;
using Clip = HCDE.Client.VmVisibilityClipper1463Slice;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Frames = HCDE.Client.VmHardwarePortalStencil1532Slice;
using Portal = HCDE.Client.VmHardwareLinePortal1533Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Render = HCDE.Client.VmHardwareSceneRender1527Slice;
using Setup = HCDE.Client.VmHardwareSceneSetup1526Slice;
using LinesVertex = HCDE.Client.VmHardwareBspLines1521Slice.Vertex;

namespace HCDE.Client.Tests;

public class VmHardwareLinePortal1533SliceTests
{
    private static readonly Portal.Settings Settings = new(3, new(48, 4d / 3, 1), new(0, 0, 0), 1);

    [Fact]
    public void SegmentSubsectorAndPointUsePrecisePortalSides()
    {
        var line = new Portal.Line(new(0, 0), new(10, 0));
        Assert.Equal(Portal.ClipResult.Inside, Portal.ClipSegment(line, null, default));
        Assert.Equal(Portal.ClipResult.InFront, Portal.ClipSegment(line, new(new(1, 2), new(3, 2)), default));
        Assert.Equal(Portal.ClipResult.Inside, Portal.ClipSegment(line, new(new(1, -2), new(3, -2)), default));
        Assert.Equal(Portal.ClipResult.InFront, Portal.ClipPoint(line, new(4, 2)));
        Assert.Equal(Portal.ClipResult.Inside, Portal.ClipPoint(line, new(4, 0)));
        Assert.Equal(Portal.ClipResult.Inside, Portal.ClipSubsector(line, [new(1, 2), new(2, -1)]));
        Assert.Equal(Portal.ClipResult.InFront, Portal.ClipSubsector(line, [new(1, 2), new(2, 1)]));
    }

    [Fact]
    public void ClipperRotatesApertureAndProtectsOcclusionWhileRadarUsesOffsetOrigin()
    {
        var outer = CreateInfo(new(0, 0, 0), new(0, 20, 0));
        var inner = CreateInfo(default);
        inner.Outer = outer;
        inner.Viewpoint = inner.Viewpoint with { Projection = inner.Viewpoint.Projection with { Yaw = 90 } };
        Portal.Line[] aperture = [new(new(10, 5), new(10, -5))];
        var wide = Settings with { CameraAngles = new(90, 0, 0) };
        var main = new Clip();
        Portal.ClearClipper(inner, main, aperture, wide, radar: false);
        Assert.True(VisibleAt(main, 90));
        Assert.False(VisibleAt(main, 25));
        main.Remove(0, uint.MaxValue);
        Assert.False(VisibleAt(main, 25));

        var radar = new Clip();
        Portal.ClearClipper(inner, radar, aperture, wide, radar: true);
        Assert.True(VisibleAt(radar, 27));
        Assert.False(VisibleAt(radar, 90));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AxialMirrorReflectsWithBiasAndRestoresParityOnShutdown(bool vertical)
    {
        var host = new Recorder();
        var state = new Frames(host);
        state.StartFrame();
        var portal = new Portal(state, new Setup(host), host);
        var inner = CreateInfo(new(2, 3, 5));
        var line = vertical ? new Portal.Line(new(4, 1), new(4, 10)) : new(new(1, 4), new(10, 4));
        var mirror = new Portal.Mirror(line, 2);
        Assert.True(portal.SetupMirror(inner, mirror, inner.Horizontal, Settings));
        var reflected = inner.Viewpoint.Projection.Position;
        Assert.Equal(vertical ? 5.9 : 2, reflected.X, 8);
        Assert.Equal(vertical ? 3 : 4.9, reflected.Y, 8);
        Assert.Equal(vertical ? 180 : 0, inner.Viewpoint.Projection.Yaw, 8);
        Assert.True(inner.Viewpoint.ShowViewer);
        Assert.Null(inner.Viewpoint.ViewActor);
        Assert.True(inner.CurrentMapSections[2]);
        Assert.Equal(new Vector4((float)line.First.X, (float)line.First.Y, (float)line.Dx, (float)line.Dy),
            inner.ViewUniforms.ClipLine);
        Assert.Same(mirror, inner.ClipPortal);
        Assert.Equal(1, state.MirrorFlags);
        Assert.Equal(42, inner.ViewpointIndex);
        portal.ShutdownMirror();
        Assert.Equal(0, state.MirrorFlags);
        Assert.False(portal.SetupMirror(inner, mirror, inner.Horizontal, Settings with { RecursionLimit = 0 }));
    }

    [Fact]
    public void DiagonalMirrorAddsDepthScaledNormalBias()
    {
        var host = new Recorder();
        var state = new Frames(host);
        state.StartFrame();
        state.StartFrame();
        var portal = new Portal(state, new Setup(host), host);
        var inner = CreateInfo(new(2, 0, 3));
        Assert.True(portal.SetupMirror(inner, new(new(new(0, 0), new(4, 4)), null), inner.Horizontal, Settings));
        var reflected = inner.Viewpoint.Projection.Position;
        Assert.Equal(Math.Sqrt(.5), reflected.X, 6);
        Assert.Equal(2 - Math.Sqrt(.5), reflected.Y, 6);
        Assert.Equal(90, inner.Viewpoint.Projection.Yaw);
        portal.ShutdownMirror();
    }

    [Fact]
    public void LinkedPortalTranslatesViewAndPathMarksDestinationsAndHidesCrossingCamera()
    {
        var host = new Recorder();
        var state = new Frames(host);
        state.StartFrame();
        var portal = new Portal(state, new Setup(host), host);
        var inner = CreateInfo(new(1, 0, 3), new(2, 1, 9));
        inner.Outer = CreateInfo(default);
        inner.Viewpoint = inner.Viewpoint with
        {
            ActorPosition = new(3, 1, 7),
            PathStart = new(1, -1, 7),
            PathEnd = new(1, 1, 7)
        };
        var destination = new Portal.Line(new(10, 0), new(15, 0));
        var transform = new HCDE.Playsim.VmPortalClipTranslate.TranslatePortalContext
        {
            HasPortal = true, DestV2X = 10, Alignment = 1, SrcFloorZ = 2, DstFloorZ = 6
        };
        var link = new Portal.Link(transform, destination, [new(new(10, 5), new(10, -5))],
            [new(destination, 1, false), new(destination, 0, true)]);
        Assert.True(portal.SetupLineToLine(inner, link, inner.Horizontal, Settings));
        Assert.Equal(new Projection.Point(11, 0, 7), inner.Viewpoint.Projection.Position);
        Assert.Equal(new Projection.Point(12, 1, 13), inner.Viewpoint.Projection.OffsetPosition);
        Assert.Equal(new Projection.Point(13, 1, 7), inner.Viewpoint.ActorPosition);
        Assert.Equal(new Projection.Point(11, -1, 7), inner.Viewpoint.PathStart);
        Assert.Equal(new Projection.Point(11, 1, 7), inner.Viewpoint.PathEnd);
        Assert.Null(inner.Viewpoint.ViewActor);
        Assert.Equal(0x02000000u, host.Camera.RenderFlags);
        Assert.True(inner.CurrentMapSections[1]);
        Assert.True(inner.CurrentMapSections[3]);
        Assert.Same(link, inner.ClipPortal);
        portal.RenderAttached(link, inner);
        Assert.Same(link, host.Attached);
    }

    private static bool VisibleAt(Clip clip, double degrees)
    {
        var bam = (uint)Math.Round(degrees * (0x40000000 / 90d));
        var pseudo = Projection.AngleToPseudo(bam);
        return clip.IsVisible(pseudo, pseudo + 1);
    }

    private static Draw.DrawInfo CreateInfo(Projection.Point position, Projection.Point offset = default) => new()
    {
        Viewpoint = new(new(position, offset, 0, 0, 1, 0, 1, 0) { FieldOfView = 90 }, position, false)
            { ViewActor = new() },
        Horizontal = new(),
        CurrentMapSections = { Length = 4 }
    };

    private sealed class Recorder : Portal.Host, Frames.FrameHost, Setup.Host
    {
        public Render.Camera Camera { get; } = new();
        public Portal.Link? Attached { get; private set; }
        public bool PortalsEnabled => true;
        public Render.Camera? FindCamera(Draw.DrawInfo info) => Camera;
        public int FindMapSection(LinesVertex position) => 3;
        public void RenderAttachedActors(Portal.Link link, Draw.DrawInfo info) => Attached = link;
        public void ResetSectorStacks() { }
        public void LogPortal(string message) { }
        public void RenderPortal(Draw.DrawInfo outer, Frames.Portal portal, bool useStencil) { }
        public int UploadViewpoint(Draw.Uniforms uniforms) => 42;
        public object AllocateDecal() => new();
        public void StartPortalFrame() { }
        public void SetProcessTiming(bool start) { }
        public void Map(Setup.Buffer buffer) { }
        public void Unmap(Setup.Buffer buffer) { }
        public void RenderBsp(Draw.DrawInfo info, bool drawPlayerSprites) { }
        public void HandleMissingTextures(Draw.DrawInfo info) { }
        public void HandleHackedSubsectors(Draw.DrawInfo info) { }
        public void PrepareUnhandledMissingTextures(Draw.DrawInfo info) { }
        public void DispatchRenderHacks(Draw.DrawInfo info) { }
    }
}
