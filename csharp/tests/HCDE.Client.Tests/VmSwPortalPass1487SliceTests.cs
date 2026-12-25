using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Pass = HCDE.Client.VmSwPortalPass1487Slice;

namespace HCDE.Client.Tests;

public class VmSwPortalPass1487SliceTests
{
    [Fact]
    public void SkyAndStackedPlanesDrawMaskedPassesInReverseAndRestoreView()
    {
        var host = new RecordingHost();
        var renderer = new Pass(host) { CurrentPortalUniq = 42 };
        var saved = host.Viewpoint;
        var partner = new Pass.Portal(Pass.Kind.Portal, 9, default);
        host.Partner = partner;
        var sky = new Pass.Portal(Pass.Kind.SkyViewpoint, 3, default, 1,
            new(fraction => new(100 * fraction, 20, 30), 350, 10, 8));
        var stacked = new Pass.Portal(Pass.Kind.LinkedPortal, 4, new(10, -2, 88));
        host.Pending.Enqueue(Plane(sky, 11));
        host.Pending.Enqueue(Plane(stacked, 12));
        host.Pending.Enqueue(Plane(new(Pass.Kind.Horizon, 5, default), 13));

        renderer.RenderPlanePortals();

        Assert.Equal(saved, host.Viewpoint);
        Assert.Equal(7, host.Visibility);
        Assert.Equal(2, renderer.SkyboxCount);
        Assert.False(renderer.InSkybox);
        Assert.False(renderer.IsInSkybox(sky));
        Assert.True(renderer.IsInSkybox(partner));
        Assert.Equal(new Point(50, 20, 30), renderer.Stacked!.Position);
        Assert.Equal(375, renderer.Stacked.Yaw, 6);
        Assert.Equal(0, renderer.Stacked.ExtraLight);
        Assert.Equal(new[] { 3, 4 }, host.OpaqueViews.Select(view => view.Sector!.Value));
        Assert.All(host.OpaqueViews, view => Assert.Null(view.Camera));
        Assert.Equal(new Point(13, 2, 5), host.OpaqueViews[1].Position);
        Assert.Equal(new[] { new Point(13, 2, 5), new Point(50, 20, 30) }, host.MaskedPositions);
        Assert.Equal(new[] { (13, 65536, false, false), (12, 128, true, true), (11, 128, true, true) }, host.PlaneDraws);
        Assert.Equal(new short[] { 20, 4 }, host.Silhouettes[0].Top);
        Assert.Equal(new short[] { -1, 18 }, host.Silhouettes[0].Bottom);
        Assert.All(host.Silhouettes, silhouette => Assert.Equal(42, silhouette.Uniq));
        Assert.Equal((0, 0), (host.Sprites, host.DrawSegments));
        Assert.Equal(1, host.PortalClears);
    }

    [Fact]
    public void InvalidAndDisabledPlanesFallBackWithoutClearingActiveFakePlanes()
    {
        var host = new RecordingHost { SkyboxesEnabled = false, FakePlanesActive = true };
        var renderer = new Pass(host);
        renderer.RenderPlanePortals();
        Assert.Equal(0, host.Entries);

        host.Pending.Enqueue(Plane(new(Pass.Kind.Portal, 4, default), 10));
        host.Pending.Enqueue(Plane(null, 11) with { Left = 3, Right = 2 });
        renderer.RenderPlanePortals();
        Assert.Equal(1, host.Entries);
        Assert.Equal(0, renderer.SkyboxCount);
        Assert.Empty(host.OpaqueViews);
        Assert.Equal(new[] { (10, 65536, false, false), (11, 65536, false, false) }, host.PlaneDraws);
        Assert.Equal(0, host.PortalClears);
    }

    [Fact]
    public void LineDispatchUsesInitialCountAndMainResetClearsPortalState()
    {
        var host = new RecordingHost();
        var renderer = new Pass(host) { MirrorFlags = 3, CurrentPortalUniq = 55 };
        var source = new object();
        var second = new object();
        short[] top = [99, 1, 2, 99];
        renderer.AddLinePortal(source, null, true, 1, 3, top, [99, 7, 8, 99]);
        top[1] = 77;
        host.LineCallback = _ => renderer.AddLinePortal(second, source, false, 0, 1, [0], [1]);

        renderer.RenderLinePortals();
        var portal = Assert.Single(host.LineDraws);
        Assert.Same(source, portal.Destination);
        Assert.Equal(new short[] { 1, 2 }, portal.Top.ToArray());
        Assert.Equal(new short[] { 7, 8 }, portal.Bottom.ToArray());
        Assert.Equal(0, renderer.CurrentPortalUniq);
        renderer.SetMainPortal(4, 20);
        renderer.RenderLinePortals();
        Assert.Single(host.LineDraws);
        Assert.Equal((4, 20, 0), (renderer.WindowLeft, renderer.WindowRight, renderer.MirrorFlags));
    }

    [Fact]
    public void FailedOpaquePortalReleasesItsMarkerAndRestoresTheView()
    {
        var host = new RecordingHost { FailOpaque = true };
        var renderer = new Pass(host);
        var portal = new Pass.Portal(Pass.Kind.Portal, 4, default);
        var saved = host.Viewpoint;
        host.Pending.Enqueue(Plane(portal, 11));
        Assert.Throws<InvalidOperationException>(renderer.RenderPlanePortals);
        Assert.False(renderer.IsInSkybox(portal));
        Assert.False(renderer.InSkybox);
        Assert.Equal(saved, host.Viewpoint);
        Assert.Equal((0, 0), (host.Sprites, host.DrawSegments));
    }

    private static Pass.Plane Plane(Pass.Portal? portal, int texture) =>
        new(1, 3, new short[] { 0, short.MaxValue, 4 }, new short[] { 0, 17, 18 },
            portal, new(3, 4, 5), 70, 8, 2.5, texture, 128, true);

    internal class RecordingHost : Pass.Host
    {
        public Pass.View Viewpoint { get; set; } = new(new(1, 2, 3), 15, 20, 25, 3, 0.5, new object(), 1);
        public Pass.Portal? Partner { get; set; }
        public int ViewHeight => 20;
        public int SkyFlat => 99;
        public double Visibility { get; private set; } = 7;
        public bool SkyboxesEnabled { get; init; } = true;
        public bool NoLightFade => true;
        public bool FakePlanesActive { get; init; }
        public bool FailOpaque { get; init; }
        public bool HasPortalPlanes => Pending.Count != 0;
        public Memory<short> CeilingClip { get; } = new short[4];
        public Memory<short> FloorClip { get; } = new short[4];
        public Queue<Pass.Plane> Pending { get; } = new();
        public List<Pass.View> OpaqueViews { get; } = [];
        public List<Point> MaskedPositions { get; } = [];
        public List<(int Texture, int Alpha, bool Additive, bool PortalBlend)> PlaneDraws { get; } = [];
        public List<(int Uniq, short[] Top, short[] Bottom)> Silhouettes { get; } = [];
        public List<Pass.LinePortal> LineDraws { get; } = [];
        public Action<Pass.LinePortal>? LineCallback { get; set; }
        public int Sprites { get; private set; }
        public int DrawSegments { get; private set; }
        public int Entries { get; private set; }
        public int PortalClears { get; private set; }
        public Pass.Plane? PopFirstPortalPlane() => Pending.TryDequeue(out var plane) ? plane : null;
        public Pass.Portal GetSectorPortal(int index) => Partner!;
        public void EnterSkybox() => Entries++;
        public void LeaveSkybox() { }
        public void SetVisibility(double visibility, bool noLightFade) => Visibility = visibility;
        public void SetViewAngle() { }
        public void SetupPolyViewport() { }
        public void ClearSeenSprites() { }
        public void ClearFakeFloors() { }
        public void ClearPlanesKeepingFakePlanes() { }
        public void ClearClipSegments(int left, int right) { }
        public void PushDrawSegments() => DrawSegments++;
        public void PushSprites() => Sprites++;
        public void PopDrawSegments() => DrawSegments--;
        public void PopSprites() => Sprites--;
        public void PushSkySilhouette(int portalUniq, int left, int right, ReadOnlySpan<short> ceiling,
            ReadOnlySpan<short> floor) => Silhouettes.Add((portalUniq, ceiling[left..right].ToArray(), floor[left..right].ToArray()));
        public virtual void RenderOpaqueScene()
        {
            if (FailOpaque)
                throw new InvalidOperationException("Test render failure.");
            OpaqueViews.Add(Viewpoint);
        }
        public void Reset3DClip() { }
        public void RenderPlanes() { }
        public virtual void RenderTranslucent() => MaskedPositions.Add(Viewpoint.Position);
        public void RenderPlane(Pass.Plane plane, int alpha, bool additive, bool usePortalBlend) =>
            PlaneDraws.Add((plane.Texture, alpha, additive, usePortalBlend));
        public void ClearPortalPlanes() => PortalClears++;
        public void RenderLinePortal(Pass.LinePortal portal, int depth)
        {
            Assert.Equal(0, depth);
            LineDraws.Add(portal);
            LineCallback?.Invoke(portal);
        }
    }
}
