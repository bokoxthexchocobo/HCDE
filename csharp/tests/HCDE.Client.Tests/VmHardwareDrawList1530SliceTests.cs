using System.Numerics;
using DrawList = HCDE.Client.VmHardwareDrawList1529Slice;

namespace HCDE.Client.Tests;

public class VmHardwareDrawList1530SliceTests
{
    private static readonly DrawList.SortOptions Options = new(4, false);
    private static readonly DrawList.Wall Pivot = new(new(-4, 0), new(4, 0), new(10), new(0),
        default, default, 10, 6);

    [Fact]
    public void CrossingWallSplitsHeightsLineFractionAndTextureSeam()
    {
        var list = new DrawList();
        var candidate = new DrawList.Wall(new(0, -2), new(0, 2), new(8, 12), new(1, 5),
            new(new(.1f, 1), new(.1f, 0), new(.9f, 0), new(.9f, 1)),
            new(new(2, 3), new(2, 4), new(6, 4), new(6, 3)), 10, 8)
        {
            LeftFraction = .25f,
            RightFraction = .75f
        };
        list.Add(Pivot);
        list.Add(candidate);
        var host = new Recorder();
        var root = list.Sort(Options, host)!;
        Assert.Equal(0, root.ItemIndex);
        var far = Assert.IsType<DrawList.Wall>(list.Items[root.Left!.ItemIndex]);
        var near = Assert.IsType<DrawList.Wall>(list.Items[root.Right!.ItemIndex]);
        Assert.Equal(Vector2.Zero, far.First);
        Assert.Equal(Vector2.Zero, near.Second);
        Assert.Equal(.5f, far.LeftFraction);
        Assert.Equal(.5f, near.RightFraction);
        Assert.Equal(new Vector2(10, 12), far.Top);
        Assert.Equal(new Vector2(1, 3), near.Bottom);
        Assert.Equal(.5f, far.Texture.UpperLeft.X, 5);
        Assert.Equal(.5f, near.Lightmap.UpperRight.X, 5);
        Assert.Equal(new[] { 0, 0 }, host.WallVertexCounts);
    }

    [Fact]
    public void CoplanarFogBoundaryAndOrdinaryGeometryUseDifferentBranches()
    {
        var list = new DrawList();
        list.Add(Pivot with { FogBoundary = true });
        list.Add(Pivot);
        list.Add(new DrawList.Sprite(new(-1, 0), new(1, 0), 7, 1, 0, 1, false));
        list.Add(Pivot with { FogBoundary = true });
        var root = list.Sort(Options, new Recorder())!;
        Assert.Equal(0, root.ItemIndex);
        Assert.Equal(3, root.Equal!.ItemIndex);
        Assert.Equal(1, root.Left!.ItemIndex);
        Assert.Equal(2, root.Left.Equal!.ItemIndex);
        Assert.Null(root.Right);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CrossingSpriteSplitsUAndUpdatesVerticesForBufferMode(bool persistent)
    {
        var list = new DrawList();
        list.Add(Pivot);
        list.Add(new DrawList.Sprite(new(0, 2), new(0, -2), 10, 0, 0, 1, false)
            { ULeft = .25f, URight = .75f, VertexIndex = 8 });
        var host = new Recorder { BuffersArePersistent = persistent };
        var root = list.Sort(Options, host)!;
        var far = Assert.IsType<DrawList.Sprite>(list.Items[root.Left!.ItemIndex]);
        var near = Assert.IsType<DrawList.Sprite>(list.Items[root.Right!.ItemIndex]);
        Assert.Equal(Vector2.Zero, far.Second);
        Assert.Equal(Vector2.Zero, near.First);
        Assert.Equal(.5f, far.URight);
        Assert.Equal(.5f, near.ULeft);
        Assert.Equal(persistent ? -1 : 2, far.VertexIndex);
        Assert.Equal(persistent ? -1 : 1, near.VertexIndex);
        Assert.Equal(persistent ? 0 : 2, host.SpriteVertexCount);
    }

    [Theory]
    [InlineData(DrawList.SpriteActor.Roll)]
    [InlineData(DrawList.SpriteActor.ForceXY)]
    [InlineData(DrawList.SpriteActor.FaceCamera)]
    public void UnsplittableSpriteUsesCenterSide(DrawList.SpriteActor actorFlags)
    {
        var list = new DrawList();
        list.Add(Pivot);
        list.Add(new DrawList.Sprite(new(0, 2), new(0, -2), 10, 0, 0, 1, false)
            { Actor = actorFlags, Center = new(0, -1) });
        var root = list.Sort(Options, new Recorder())!;
        Assert.Equal(2, list.Items.Count);
        Assert.Null(root.Left);
        Assert.Equal(1, root.Right!.ItemIndex);
    }

    [Theory]
    [InlineData(false, 1, 0, 2, 3)]
    [InlineData(true, 0, 2, 1, 3)]
    public void SpriteOrderingUsesDepthThenCompatibilityIndexAndStableTies(bool reverse, int first, int second, int third, int fourth)
    {
        var list = new DrawList();
        var sprite = new DrawList.Sprite(default, Vector2.One, 4, 0, 0, 1, false);
        list.Add(sprite with { Depth = 9, Index = 4 });
        list.Add(sprite with { Depth = 9, Index = 2 });
        list.Add(sprite with { Depth = 9, Index = 4 });
        list.Add(sprite with { Depth = 8, Index = 8 });
        var head = list.Sort(Options with { ReverseSpriteTies = reverse }, new Recorder())!;
        Assert.Equal(new[] { first, second, third, fourth }, EqualChain(head));
        Assert.Same(head, list.Sorted);
        list.Reset();
        Assert.Null(list.Sorted);
        Assert.Null(list.Sort(Options, new Recorder()));

        static IEnumerable<int> EqualChain(DrawList.Node? node)
        {
            while (node is not null)
            {
                yield return node.ItemIndex;
                node = node.Equal;
            }
        }
    }

    [Fact]
    public void RecursiveSortUsesPlaneFirstThenWallAndSpriteLeaves()
    {
        var list = new DrawList();
        list.Add(Pivot with { Top = new(4), Bottom = new(0) });
        list.Add(new DrawList.Flat(6, false));
        list.Add(new DrawList.Sprite(new(0, 2), new(0, 3), 4, 1, 0, 1, false));
        list.Add(new DrawList.Sprite(new(0, -2), new(0, -3), 12, 8, 0, 1, false));
        var root = list.Sort(Options with { ViewHeight = 10 }, new Recorder())!;
        Assert.Equal(1, root.ItemIndex);
        Assert.Equal(0, root.Left!.ItemIndex);
        Assert.Equal(2, root.Left.Left!.ItemIndex);
        Assert.Equal(3, root.Right!.ItemIndex);
    }

    private sealed class Recorder : DrawList.SortHost
    {
        public bool HasClipPlanes => true;
        public bool BuffersArePersistent { get; init; }
        public List<int> WallVertexCounts { get; } = [];
        public int SpriteVertexCount { get; private set; }
        public DrawList.Wall MakeWallVertices(DrawList.Wall wall, bool noSplit)
        {
            WallVertexCounts.Add(wall.VertexCount);
            return wall with { VertexCount = 4 };
        }
        public DrawList.Sprite CreateSpriteVertices(DrawList.Sprite sprite) => sprite with { VertexIndex = ++SpriteVertexCount };
    }
}
