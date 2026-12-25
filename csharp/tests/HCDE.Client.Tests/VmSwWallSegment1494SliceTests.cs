using Line = HCDE.Client.VmSwRenderLine1493Slice;
using Render = HCDE.Client.VmSwWallSegment1494Slice;
using Texture = HCDE.Client.VmSwWallTexcoords1485Slice;

namespace HCDE.Client.Tests;

public class VmSwWallSegment1494SliceTests
{
    [Fact]
    public void TranslucentSegmentSnapshotsClipsBeforeAndAfterOpaqueMarking()
    {
        var host = new Recorder();
        var renderer = new Render(host, Wall(twoSided: true));
        Assert.True(renderer.RenderWallSegment(1, 3));
        var segment = Assert.Single(host.Segments);
        Assert.Same(segment, Assert.Single(host.Translucent));
        Assert.True(segment.FrontFloorWall);
        Assert.True(segment.BackFloorWall);
        Assert.True(segment.FogBoundary);
        Assert.NotNull(segment.TranslucentMiddle);
        Assert.Equal(Render.Silhouette.Both, segment.SpriteSilhouette);
        Assert.Equal(new short[] { 2, 3 }, segment.BackupClip);
        Assert.Equal(new short[] { 20, 30 }, segment.TopClip);
        Assert.Equal(new short[] { 8, 7 }, segment.BottomClip);
        Assert.Equal(new[] { "push", "translucent", "clip", "ceiling", "floor", "3d", "opaque",
            "middle", "top", "bottom", "decals" }, host.Events);

        Assert.True(renderer.RenderWallSegment(0, 1));
        Assert.Equal(1, host.SetupCalls);
    }

    [Fact]
    public void OneSidedWallKeepsConstantSilhouetteAndPortalUsesViewClips()
    {
        var host = new Recorder();
        Assert.True(new Render(host, Wall(twoSided: false)).RenderWallSegment(1, 2));
        var opaque = Assert.Single(host.Segments);
        Assert.Equal(new short[] { 200 }, opaque.TopClip);
        Assert.Equal(new short[] { -1 }, opaque.BottomClip);

        host = new Recorder { MarkPortal = true };
        Assert.True(new Render(host, Wall(twoSided: false)).RenderWallSegment(1, 2));
        var portal = Assert.Single(host.Segments);
        Assert.Equal(new short[] { 20 }, portal.TopClip);
        Assert.Equal(new short[] { 8 }, portal.BottomClip);
        Assert.Equal("portal", host.Events[^1]);
        Assert.DoesNotContain("decals", host.Events);
    }

    [Fact]
    public void FakeFloorPassUpdatesPlanesAndSkipsDrawSubmission()
    {
        var host = new Recorder { Normal = false };
        Assert.False(new Render(host, Wall(twoSided: true)).RenderWallSegment(1, 3));
        Assert.Equal(new[] { "clip", "ceiling", "floor", "3d" }, host.Events);
        Assert.Empty(host.Segments);
        Assert.Empty(host.Translucent);
    }

    private static Line.Wall Wall(bool twoSided)
    {
        var floor = new Line.Surface(new(new(0, 0, 1), 0), 1, null, 0, 0, new(true));
        var ceiling = floor with { Plane = new(new(0, 0, -1), 10) };
        var front = new Line.Sector(floor, ceiling, 128, default, false);
        var back = twoSided ? front : null;
        var line = new Line.Line(default, new(1, 0, 0), false, false, false, true, false);
        var segment = new Line.Segment(default, new(1, 0, 0), line, back);
        var heights = new Line.Heights(0, 0, 10, 10);
        return new(segment, new(), front, back, heights, heights,
            new(new(0, 4, 2, 3, 0, 1), default, default), null, null, new(false, false, false), false);
    }

    private sealed class Recorder : Render.Host
    {
        private readonly short[] _ceilingClip = [1, 2, 3, 4];
        public ReadOnlyMemory<short> CeilingClip => _ceilingClip;
        public ReadOnlyMemory<short> FloorClip { get; } = new short[] { 9, 8, 7, 6 };
        public bool Normal { get; init; } = true;
        public bool MarkPortal { get; init; }
        public int SetupCalls { get; private set; }
        public List<string> Events { get; } = [];
        public List<Render.Segment> Segments { get; } = [];
        public List<Render.Segment> Translucent { get; } = [];
        public Render.Setup SetWallVariables(Line.Wall wall)
        {
            SetupCalls++;
            var map = new Texture.Mapping(1, 1, 0, 0);
            return new(Normal, new(0, 0, 5), 200, 7, 11, true, 0.5, MarkPortal, default, default,
                [Render.FloorFlags.RenderSides | Render.FloorFlags.InvertSides],
                [Render.FloorFlags.RenderSides | Render.FloorFlags.AllSides],
                new(new(5, 50, 1), new(0, 10), new(0, 10), new(32, map, map, map)));
        }
        public void Push(Render.Segment segment) { Segments.Add(segment); Events.Add("push"); }
        public void PushTranslucent(Render.Segment segment) { Translucent.Add(segment); Events.Add("translucent"); }
        public bool IsFogBoundary(Line.Sector front, Line.Sector back) => true;
        public Texture.Texture? GetPalettedMiddle(Line.Line line) => new Texture.Texture(64, 64, 1, 1);
        public void ClipTopBottom(Render.Segment segment) => Events.Add("clip");
        public void MarkCeiling(Render.Segment segment) => Events.Add("ceiling");
        public void MarkFloor(Render.Segment segment) => Events.Add("floor");
        public void Mark3DFloors(Render.Segment segment) => Events.Add("3d");
        public void MarkOpaqueClip(Render.Segment segment)
        {
            Events.Add("opaque");
            _ceilingClip[1] = 20;
            _ceilingClip[2] = 30;
        }
        public void RenderMiddle(Render.Segment segment) => Events.Add("middle");
        public void RenderTop(Render.Segment segment) => Events.Add("top");
        public void RenderBottom(Render.Segment segment) => Events.Add("bottom");
        public void RenderDecals(Render.Segment segment) => Events.Add("decals");
        public void AddPortal(Render.Segment segment) => Events.Add("portal");
    }
}
