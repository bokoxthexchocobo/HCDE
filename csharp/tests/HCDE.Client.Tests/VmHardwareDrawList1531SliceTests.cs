using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using List = HCDE.Client.VmHardwareDrawList1529Slice;

namespace HCDE.Client.Tests;

public class VmHardwareDrawList1531SliceTests
{
    private static readonly List.ClipSplit NoClip = new(-1000000, 1000000);

    [Fact]
    public void OpaqueBatchesSortTextureAndLowWallFlagsBeforeDrawing()
    {
        var walls = new List();
        walls.Add(Wall("last", 5, 4));
        walls.Add(Wall("middle", 2, 3));
        walls.Add(Wall("first", 2, 8));
        walls.SortWalls();
        var host = new Recorder();
        walls.DrawWalls(new(), host, false);
        Assert.Equal(new[] { "first", "middle", "last" }, host.Calls.Select(call => call.Name));
        Assert.All(host.Calls, call => Assert.False(call.Translucent));
        Assert.Equal(new[] { (List.GeometryKind.Wall, true), (List.GeometryKind.Wall, false) }, host.Timing);

        var flats = new List();
        flats.Add(new List.Flat(8, false) { TextureSortKey = 9, RenderData = "second" });
        flats.Add(new List.Flat(6, false) { TextureSortKey = 4, RenderData = "first" });
        flats.SortFlats();
        host = new Recorder();
        flats.DrawFlats(new(), host, true);
        Assert.Equal(new[] { "first", "second" }, host.Calls.Select(call => call.Name));
        Assert.All(host.Calls, call => Assert.True(call.Translucent));
        Assert.Equal(new[] { (List.GeometryKind.Flat, true), (List.GeometryKind.Flat, false) }, host.Timing);
    }

    [Fact]
    public void MixedDrawPreservesSubmissionOrderAndTimesEachGeometryKind()
    {
        var list = new List();
        list.Add(Wall("wall", 5, 0));
        list.Add(new List.Flat(4, true) { RenderData = "flat" });
        list.Add(Sprite("sprite", 0, 2));
        var host = new Recorder();
        list.Draw(new(), host, true);
        Assert.Equal(new[] { "wall", "flat", "sprite" }, host.Calls.Select(call => call.Name));
        Assert.Equal(new[]
        {
            (List.GeometryKind.Wall, true), (List.GeometryKind.Wall, false),
            (List.GeometryKind.Flat, true), (List.GeometryKind.Flat, false),
            (List.GeometryKind.Sprite, true), (List.GeometryKind.Sprite, false)
        }, host.Timing);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SortedDrawClipsFarAndNearCopiesAndReusesTree(bool aboveView)
    {
        var list = new List();
        list.Add(new List.Flat(5, aboveView) { RenderData = "flat" });
        list.Add(new List.Flat(5, aboveView) { RenderData = "equal" });
        list.Add(Sprite("split", 2, 8));
        var host = new Recorder();
        var info = new Draw.DrawInfo();
        var options = new List.SortOptions(aboveView ? 0 : 10, false);
        list.DrawSorted(info, host, options);
        var far = aboveView ? NoClip with { Bottom = 5 } : NoClip with { Top = 5 };
        var near = aboveView ? NoClip with { Top = 5 } : NoClip with { Bottom = 5 };
        Assert.Equal(new (string?, bool, List.ClipSplit)[] { ("split", true, far), ("flat", true, NoClip), ("equal", true, NoClip),
            ("split", true, near) }, host.Calls);
        Assert.Equal(new[] { (1, true), (2, true), (1, false), (2, false) }, host.Clips);
        Assert.Equal(new[] { "map", "unmap", "clear", "clear" }, host.BufferEvents);
        var sorted = list.Sorted;
        list.DrawSorted(info, host, options);
        Assert.Equal(4, list.Items.Count);
        Assert.Same(sorted, list.Sorted);
        Assert.Equal(new[] { "map", "unmap", "clear", "clear", "clear", "clear" }, host.BufferEvents);
    }

    [Fact]
    public void EmptyDrawLeavesStateAloneAndFailedDrawRestoresClipDistances()
    {
        var list = new List();
        var host = new Recorder { FailOnSprite = true };
        var info = new Draw.DrawInfo();
        var options = new List.SortOptions(0, false);
        list.DrawSorted(info, host, options);
        Assert.Empty(host.BufferEvents);
        Assert.Empty(host.Clips);
        list.Add(new List.Flat(5, true) { RenderData = "flat" });
        list.Add(Sprite("far", 6, 8));
        Assert.Throws<InvalidOperationException>(() => list.DrawSorted(info, host, options));
        Assert.Equal(NoClip, host.GetClipSplit());
        Assert.Equal(new[] { (1, true), (2, true), (1, false), (2, false) }, host.Clips);
        Assert.Equal((List.GeometryKind.Sprite, false), host.Timing[^1]);
    }

    private static List.Wall Wall(string name, int texture, int flags) =>
        new(default, default, default, default, default, default, 0, 0)
        { RenderData = name, TextureSortKey = texture, Flags = flags };

    private static List.Sprite Sprite(string name, float low, float high) =>
        new(default, default, high, low, 0, 1, false) { RenderData = name };

    private sealed class Recorder : List.DrawHost
    {
        private List.ClipSplit _current = NoClip;
        public List<(string? Name, bool Translucent, List.ClipSplit Split)> Calls { get; } = [];
        public List<(List.GeometryKind, bool)> Timing { get; } = [];
        public List<(int, bool)> Clips { get; } = [];
        public List<string> BufferEvents { get; } = [];
        public bool FailOnSprite { get; init; }
        public bool HasClipPlanes => true;
        public bool BuffersArePersistent => true;
        public List.Wall MakeWallVertices(List.Wall wall, bool noSplit) => wall;
        public List.Sprite CreateSpriteVertices(List.Sprite sprite) => sprite;
        public void SetGeometryTiming(List.GeometryKind kind, bool start) => Timing.Add((kind, start));
        public void DrawFlat(Draw.DrawInfo info, List.Flat flat, bool translucent) => Record(flat, translucent);
        public void DrawWall(Draw.DrawInfo info, List.Wall wall, bool translucent) => Record(wall, translucent);
        public void DrawSprite(Draw.DrawInfo info, List.Sprite sprite, bool translucent)
        {
            if (FailOnSprite)
                throw new InvalidOperationException("Draw failed.");
            Record(sprite, translucent);
        }
        public void MapVertexBuffer() => BufferEvents.Add("map");
        public void UnmapVertexBuffer() => BufferEvents.Add("unmap");
        public List.ClipSplit GetClipSplit() => _current;
        public void SetClipSplit(List.ClipSplit split) => _current = split;
        public void ClearClipSplit() { _current = NoClip; BufferEvents.Add("clear"); }
        public void EnableClipDistance(int index, bool enabled) => Clips.Add((index, enabled));
        private void Record(List.Item item, bool translucent) => Calls.Add(((string?)item.RenderData, translucent, _current));
    }
}
