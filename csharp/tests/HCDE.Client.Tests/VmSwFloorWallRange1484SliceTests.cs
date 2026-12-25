using Draw = HCDE.Client.VmSwDrawSegment1483Slice;
using Range = HCDE.Client.VmSwFloorWallRange1484Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;

namespace HCDE.Client.Tests;

public class VmSwFloorWallRange1484SliceTests
{
    private const Range.FloorFlags Visible = Range.FloorFlags.Exists | Range.FloorFlags.RenderSides;

    [Fact]
    public void TraversalDirectionSelectsOppositeEndsAndFrontOnlySwapsTheSectorLists()
    {
        var (segment, host) = Setup();
        var high = Floor(70, 90, 11);
        var low = Floor(10, 30, 22);
        var opposite = Floor(45, 55, 33);
        host.Back = [high, low];
        var range = new Range(host);
        range.Render(segment, default, host.Draw);
        Assert.Same(high.Wall, Assert.Single(host.Draws).Wall);

        host.Draws.Clear();
        range.Render(segment, new(null, null, true), host.Draw);
        Assert.Same(low.Wall, Assert.Single(host.Draws).Wall);

        host.Front = [opposite];
        host.Back = [];
        host.Draws.Clear();
        range.Render(segment with { Front3DFloorWall = true, Back3DFloorWall = false }, default, host.Draw);
        Assert.Same(opposite.Wall, Assert.Single(host.Draws).Wall);
        Assert.Equal(new[] { 11, 22, 33 }, host.TextureRequests);
    }

    [Fact]
    public void AscendingContinuesPastSolidOcclusionWhileDescendingStops()
    {
        var (segment, host) = Setup();
        var high = Floor(60, 90, 11, Visible | Range.FloorFlags.Solid);
        var low = Floor(15, 30, 22, Visible | Range.FloorFlags.Solid);
        host.Back = [high, low];
        host.Front = [Floor(35, 75, 33, Visible | Range.FloorFlags.Solid)];
        var range = new Range(host);
        range.Render(segment, new(95, 5), host.Draw);
        Assert.Empty(host.Draws);

        // A front floor with the same model blocks only the lower candidate here.
        host.Front = [low with { Top = Height(6), Bottom = Height(4) }];
        range.Render(segment, new(95, 10, true), host.Draw);
        Assert.Same(high.Wall, Assert.Single(host.Draws).Wall);
    }

    [Fact]
    public void InsideWallChoosesItsOwnTextureAndCanFallBackToTheBackFloor()
    {
        var (segment, host) = Setup();
        var rover = Floor(10, 25, 22);
        var inside = Floor(55, 75, 33, Visible | Range.FloorFlags.BothPlanes | Range.FloorFlags.UpperTexture);
        host.Back = [rover];
        host.Front = [inside];
        var range = new Range(host);
        range.Render(segment, new(90, 40), host.Draw);
        var first = Assert.Single(host.Draws);
        Assert.Same(inside.Wall, first.Wall);
        Assert.Equal((90.0, 40.0), (first.Top, first.Bottom));
        Assert.Equal(101, Assert.Single(host.TextureRequests));

        host.Draws.Clear();
        host.TextureRequests.Clear();
        host.MissingTexture = 101;
        range.Render(segment, new(90, 40), host.Draw);
        Assert.Same(rover.Wall, Assert.Single(host.Draws).Wall);
        Assert.Equal(new[] { 101, 22 }, host.TextureRequests);
    }

    [Fact]
    public void SharedWaterAndOneSidedRangesNeverLookUpATexture()
    {
        var (segment, host) = Setup();
        host.Back = [Floor(50, 80, 22, Visible | Range.FloorFlags.Swimmable)];
        host.Front = [Floor(30, 70, 33, Visible | Range.FloorFlags.Swimmable | Range.FloorFlags.Solid)];
        var range = new Range(host);
        range.Render(segment, default, host.Draw);
        range.Render(segment with { Line = segment.Line with { Back = null } }, default, host.Draw);
        Assert.Empty(host.Draws);
        Assert.Empty(host.TextureRequests);
    }

    [Fact]
    public void AscendingOcclusionSuppressesLaterInsideWallFallback()
    {
        var (segment, host) = Setup();
        var upper = Floor(90, 98, 11);
        var lower = Floor(20, 35, 22);
        var inside = Floor(45, 65, 33, Visible | Range.FloorFlags.BothPlanes);
        host.Back = [upper, lower];
        host.Front = [inside, lower];
        var range = new Range(host);
        range.Render(segment, new(80, 10, true), host.Draw);
        Assert.Empty(host.Draws);
        Assert.Empty(host.TextureRequests);

        host.Back = [upper];
        host.Front = [inside];
        range.Render(segment, new(80, 10, true), host.Draw);
        Assert.Same(inside.Wall, Assert.Single(host.Draws).Wall);
    }

    private static Range.Floor Floor(int bottom, int top, int texture, Range.FloorFlags flags = Visible) =>
        new(new(255, false, new object()), Height(top), Height(bottom), flags, texture);

    private static Plane Height(int z) => new(new(0, 0, 1), -z);

    private static (Draw.Segment Segment, RecordingHost Host) Setup()
    {
        var front = new Draw.Sector(Height(100), Height(0), 100, 0);
        var back = new Draw.Sector(Height(100), Height(0), 100, 0);
        var line = new Draw.Line(default, new(1, 0, 0), front, back, 0, 1, 0,
            false, false, false, false, false, 1, null);
        return (new(line, default, default, default, new object(), false, false, false, true), new(front, back));
    }

    private sealed class RecordingHost(Draw.Sector front, Draw.Sector back) : Range.Host
    {
        public IReadOnlyList<Range.Floor> Front { get; set; } = [];
        public IReadOnlyList<Range.Floor> Back { get; set; } = [];
        public int? MissingTexture { get; set; }
        public List<int> TextureRequests { get; } = [];
        public List<(Draw.FloorWall Wall, double Top, double Bottom)> Draws { get; } = [];
        private readonly Draw.WallTexture _texture = new(new(new VmSwDrawSegment1483SliceTests.Source()), 1, 1, false);

        public Range.SectorData GetSectorData(Draw.Sector sector)
        {
            if (ReferenceEquals(front, sector))
                return new(default, Front);
            Assert.Same(back, sector);
            return new(default, Back);
        }

        public int GetUpperTexture(Draw.Line line) => 101;
        public int GetLowerTexture(Draw.Line line) => 102;
        public Draw.WallTexture? GetPalettedTexture(int id, bool animate)
        {
            Assert.True(animate);
            TextureRequests.Add(id);
            return id == MissingTexture ? null : _texture;
        }

        public void Draw(Draw.FloorWall wall, double top, double bottom, Draw.WallTexture texture) =>
            Draws.Add((wall, top, bottom));
    }
}
