using System.Collections;
using System.Numerics;
using Dither = HCDE.Client.VmHardwareDither1528Slice;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;

namespace HCDE.Client.Tests;

public class VmHardwareDither1528SliceTests
{
    [Fact]
    public void VisibleWallsMarkExactTiersAndBackVolumeCount()
    {
        var front = new Dither.Side(new(0, Floor(0), Ceiling(20), []));
        var back = new Dither.Side(new(1, Floor(4), Ceiling(14), [Volume(), Volume()]));
        var sections = new BitArray(new[] { true, false });
        Assert.Equal(Dither.TraceStatus.ContinueOutOfBounds, Callback(4));
        Assert.Equal(Dither.WallFlags.Bottom, front.Flags);
        Callback(10);
        Assert.Equal(Dither.WallFlags.Bottom | Dither.WallFlags.Middle, front.Flags);
        Callback(14);
        Assert.Equal(Dither.WallFlags.Bottom | Dither.WallFlags.Middle | Dither.WallFlags.Top, front.Flags);
        Assert.Equal(2, front.DitherCount);
        Dither.TraceCallbackForDitherTransparency(new Dither.WallHit(new(0, 0, 10), back, front), sections);
        Assert.Equal(0, back.DitherCount);

        var oneSided = new Dither.Side(front.Sector);
        Dither.TraceCallbackForDitherTransparency(new Dither.WallHit(new(0, 0, 21), oneSided, null), sections);
        Assert.Equal(0, oneSided.DitherCount);
        Dither.TraceCallbackForDitherTransparency(new Dither.WallHit(new(0, 0, 20), oneSided, null), sections);
        Assert.Equal(Dither.WallFlags.Middle, oneSided.Flags);
        Assert.Equal(1, oneSided.DitherCount);

        Dither.TraceStatus Callback(double z) =>
            Dither.TraceCallbackForDitherTransparency(new Dither.WallHit(new(0, 0, z), front, back), sections);
    }

    [Fact]
    public void PlaneHitsRequireApproachAndSelectFirstMatchingRenderableVolume()
    {
        var first = Volume();
        var inside = Volume() with { Flags = Volume().Flags | Dither.FloorFlags.ThisInside };
        var second = Volume();
        var sector = new Dither.Sector(0, Floor(0), Ceiling(20), [inside, first, second]);
        var sections = new BitArray(1, true);
        Mark(0, 1, Sky.PlaneSide.Floor);
        Assert.False(sector.Floor.Dither);
        Mark(0, -1, Sky.PlaneSide.Floor);
        Assert.True(sector.Floor.Dither);
        Mark(12, -1, Sky.PlaneSide.Floor);
        Mark(8, 1, Sky.PlaneSide.Ceiling);
        Assert.True(first.Top.Dither);
        Assert.True(first.Bottom.Dither);
        Assert.False(inside.Top.Dither);
        Assert.False(second.Top.Dither);
        Assert.False(second.Bottom.Dither);
        sections[0] = false;
        Mark(20, 1, Sky.PlaneSide.Ceiling);
        Assert.False(sector.Ceiling.Dither);

        void Mark(double z, double dz, Sky.PlaneSide side) =>
            Dither.TraceCallbackForDitherTransparency(new Dither.PlaneHit(new(0, 0, z), new(0, 0, dz), sector, side), sections);
    }

    [Theory]
    [InlineData(false, 0, 8)]
    [InlineData(true, -40, 48)]
    public void SixRaysUseTwoHeightsPerStartSectorAndMarkActorVolumePlanes(bool orthographic, double startX, double distance)
    {
        var volume = Volume() with { Flags = 0 };
        var sector = new Dither.Sector(0, Floor(0), Ceiling(20), [volume]);
        var host = new Recorder(sector);
        var actor = new Dither.Actor(new(10, 0, 0), 2, 8, sector);
        var view = new Projection.View(default, default, 0, 0, 1, 0, 1, 0)
        {
            Orthographic = orthographic,
            CameraOffsetLength = 10
        };
        new Dither(host).SetDitherTransparency(actor, view, new(1, true));
        Assert.Equal(new[] { new Point(startX, 2, 2), new(startX, 0, 2), new(startX, -2, 2) }, host.Lookups);
        Assert.Equal(new[] { 2d, 6d, 2d, 6d, 2d, 6d }, host.Rays.Select(ray => ray.Origin.Z));
        Assert.All(host.Rays, ray =>
        {
            Assert.Same(sector, ray.StartSector);
            Assert.Same(actor, ray.Ignore);
            Assert.Equal(new Point(1, 0, 0), ray.Direction);
            Assert.Equal(distance, ray.Distance);
            Assert.Equal(8, ray.TraceFlags);
        });
        Assert.True(volume.Top.Dither);
        Assert.True(volume.Bottom.Dither);
    }

    [Fact]
    public void CoronaTraceSkipsOnlyTheIdenticalViewActor()
    {
        var actor = new Dither.Actor(default, 2, 8, null);
        Assert.Equal(Dither.TraceStatus.Skip, Dither.CheckForViewpointActor(new Dither.ActorHit(actor), actor));
        Assert.Equal(Dither.TraceStatus.Stop, Dither.CheckForViewpointActor(new Dither.ActorHit(actor with { }), actor));
        Assert.Equal(Dither.TraceStatus.Stop, Dither.CheckForViewpointActor(new Dither.ActorHit(null), null));
    }

    [Fact]
    public void CoronaStateBindsHudProjectionThenRestoresSceneViewAndDepth()
    {
        var info = new Draw.DrawInfo
        {
            ViewpointIndex = 7,
            ViewUniforms = new() { ViewMatrix = Matrix4x4.CreateTranslation(1, 2, 3) }
        };
        var original = info.ViewUniforms;
        var host = new Recorder(new(null, Floor(0), Ceiling(20), []));
        Dither.DrawCoronas(info, host);
        Assert.Equal(new[] { "depth False", "mask False", "upload", "normal texture", "bind 7",
            "depth True", "mask True" }, host.Events);
        Assert.Equal(Matrix4x4.Identity, host.Hud!.ViewMatrix);
        Assert.Equal(host.HudProjection, host.Hud.Projection);
        Assert.Equal(host.FrameTime, info.LastFrameTime);
        Assert.Same(original, info.ViewUniforms);
    }

    private static Dither.Plane Floor(double height) => new(new(new(0, 0, 1), -height));
    private static Dither.Plane Ceiling(double height) => new(new(new(0, 0, -1), height));
    private static Dither.FloorVolume Volume() =>
        new(Dither.FloorFlags.Exists | Dither.FloorFlags.RenderPlanes, Floor(12), Ceiling(8));

    private sealed class Recorder(Dither.Sector sector) : Dither.TraceHost, Dither.CoronaHost
    {
        public List<Dither.Ray> Rays { get; } = [];
        public List<Point> Lookups { get; } = [];
        public List<string> Events { get; } = [];
        public Matrix4x4 HudProjection => Matrix4x4.CreateScale(4);
        public ulong FrameTime => 1000;
        public Draw.Uniforms? Hud { get; private set; }
        public Dither.Sector FindRenderSector(Point position) { Lookups.Add(position); return sector; }
        public void Trace(Dither.Ray ray, Func<Dither.Hit, Dither.TraceStatus> onHit)
        {
            Rays.Add(ray);
            Assert.Equal(Dither.TraceStatus.ContinueOutOfBounds, onHit(new Dither.ActorHit(ray.Ignore)));
        }
        public void EnableDepthTest(bool enabled) => Events.Add($"depth {enabled}");
        public void SetDepthMask(bool enabled) => Events.Add($"mask {enabled}");
        public void UploadHudViewpoint(Draw.Uniforms uniforms) { Hud = uniforms; Events.Add("upload"); }
        public void SetNormalTextureMode() => Events.Add("normal texture");
        public void BindViewpoint(int index) => Events.Add($"bind {index}");
    }
}
