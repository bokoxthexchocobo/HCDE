using Clipper = HCDE.Client.VmVisibilityClipper1463Slice;
using FakeFlat = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;

namespace HCDE.Client.Tests;

public class VmHardwareBspLines1521SliceTests
{
    private static readonly Projection.View Camera = new(default, default, 0, 0, 1, 0, 1, 0);
    private static readonly Lines.View View = new(Camera, false, false, true, false, true, false, 7);
    private static readonly FakeFlat.Sector Front = new(1,
        new(default, 0, 0, default, 0, 0, 0, 0, []),
        new(default, 0, 0, default, 0, 0, 0, 0, []), 0, 0, 128, default, []);

    [Fact]
    public void SolidWallMarksTheSubsectorAndOccludesUntilUnclip()
    {
        var clip = new Clipper();
        var host = new Recorder();
        var renderer = new Lines(host, clip, new());
        var seg = Segment();
        var state = new Lines.State();
        renderer.AddLine(View, state, seg, Front);
        Assert.True(state.Drawn);
        Assert.True(seg.Line!.Mapped);
        Assert.Equal(7u, seg.Line.ValidCount);
        Assert.Equal(1, state.RenderedLines);
        Assert.Null(Assert.Single(host.Walls));
        Assert.NotEmpty(clip.Ranges);
        clip.Blocked = true;
        renderer.UnclipSubsector(Camera, [seg]);
        Assert.Empty(clip.Ranges);
        Assert.False(clip.Blocked);
    }

    [Fact]
    public void SameSectorWithoutMiddleTextureRecordsValidityAndSkipsTheWall()
    {
        var host = new Recorder { HasTexture = false };
        var seg = Segment(Front);
        var state = new Lines.State();
        new Lines(host, new(), new()).AddLine(View, state, seg, Front);
        Assert.True(state.Drawn);
        Assert.Equal(7u, seg.Line!.ValidCount);
        Assert.False(seg.Line.Mapped);
        Assert.Empty(host.Walls);
    }

    [Fact]
    public void RadarAddsPaddedOcclusionWithoutBlockingMainViewAndDispatchesQueuedWalls()
    {
        var clip = new Clipper();
        var radar = new Clipper();
        var host = new Recorder { Blocks = true };
        var state = new Lines.State();
        var seg = Segment(Front with { Id = 2 });
        new Lines(host, clip, radar).AddLine(View with { OutOfBounds = true, Multithread = true }, state, seg, Front);
        Assert.Empty(clip.Ranges);
        Assert.NotEmpty(radar.Ranges);
        Assert.Equal(2, host.Resolutions);
        Assert.Equal(1, host.AreaChecks);
        Assert.Equal(FakeFlat.Area.Below, state.Area);
        Assert.Same(seg, Assert.Single(host.Queued));
    }

    [Fact]
    public void DitheredWallSubmitsOncePerFrameWithoutOccluding()
    {
        var clip = new Clipper();
        var host = new Recorder();
        var renderer = new Lines(host, clip, new());
        var seg = Segment() with { Side = new(false, false, true, 1) };
        var state = new Lines.State();
        renderer.AddLine(View, state, seg, Front);
        renderer.AddLine(View, state, seg, Front);
        Assert.Empty(clip.Ranges);
        Assert.Single(host.Walls);
        Assert.Equal(1, state.RenderedLines);
    }

    private static Lines.Segment Segment(FakeFlat.Sector? back = null)
        => new(new(10, 5), new(10, -5), 0, Front, back, new(false, false, false, 1), new(false));

    private sealed class Recorder : Lines.Host
    {
        public bool HasTexture { get; init; } = true;
        public bool Blocks { get; init; }
        public int AreaChecks { get; private set; }
        public int Resolutions { get; private set; }
        public List<FakeFlat.Sector?> Walls { get; } = [];
        public List<Lines.Segment> Queued { get; } = [];
        public bool InFrontOfPortal(Lines.Segment segment, Projection.Point position) => false;
        public bool HasValidTexture(int texture) => HasTexture;
        public FakeFlat.Area CheckViewArea(Lines.Segment segment)
        {
            AreaChecks++;
            return FakeFlat.Area.Below;
        }
        public FakeFlat.Sector ResolveBack(FakeFlat.Sector sector, FakeFlat.Area area)
        {
            Resolutions++;
            return sector;
        }
        public bool CheckClip(Lines.Side side, FakeFlat.Sector front, FakeFlat.Sector back) => Blocks;
        public void QueueWall(Lines.Segment segment) => Queued.Add(segment);
        public void StartWallSetup() { }
        public void StopWallSetup() { }
        public void ProcessWall(Lines.Segment segment, FakeFlat.Sector front, FakeFlat.Sector? back) => Walls.Add(back);
    }
}
