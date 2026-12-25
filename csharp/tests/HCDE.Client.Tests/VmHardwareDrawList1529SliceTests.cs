using System.Numerics;
using DrawList = HCDE.Client.VmHardwareDrawList1529Slice;

namespace HCDE.Client.Tests;

public class VmHardwareDrawList1529SliceTests
{
    [Fact]
    public void SortChainPreservesInputOrderAndReusesClearedNodes()
    {
        var list = new DrawList();
        Assert.Null(list.MakeSortList());
        list.Add(Wall(1));
        list.Add(new DrawList.Flat(6, false));
        list.Add(Wall(9));
        list.Add(Wall(4));
        list.Add(Wall(6));
        var head = list.MakeSortList()!;
        var plane = list.FindSortPlane(head)!;
        var nearMidpoint = list.FindSortWall(head)!;
        Assert.Equal(1, plane.ItemIndex);
        Assert.Equal(3, nearMidpoint.ItemIndex);
        Assert.Same(head, plane.Parent);
        Assert.Same(plane, head.Next);
        plane.AddToLeft(nearMidpoint);
        Assert.Same(nearMidpoint, plane.Left);
        Assert.Null(nearMidpoint.Parent);
        Assert.Equal(4, plane.Next!.Next!.ItemIndex);
        list.Reset();
        Assert.Empty(list.Items);
        list.Add(new DrawList.Flat(3, false));
        var recycled = list.MakeSortList();
        Assert.Same(head, recycled);
        Assert.Null(recycled!.Next);
        Assert.Null(recycled.Left);
        Assert.Null(list.FindSortWall(recycled));
    }

    [Theory]
    [InlineData(false, 2, 3)]
    [InlineData(true, 3, 2)]
    public void PlanesRespectSurfaceDirectionAndInsertEqualItemsAtFront(bool ceiling, int left, int right)
    {
        var list = new DrawList();
        list.Add(new DrawList.Flat(6, ceiling));
        list.Add(new DrawList.Flat(6, false));
        list.Add(new DrawList.Flat(4, false));
        list.Add(new DrawList.Flat(8, false));
        list.Add(new DrawList.Flat(6, true));
        var head = list.MakeSortList()!;
        while (head.Next is { } candidate)
            list.SortPlaneIntoPlane(head, candidate);
        Assert.Equal(left, head.Left!.ItemIndex);
        Assert.Equal(right, head.Right!.ItemIndex);
        Assert.Equal(4, head.Equal!.ItemIndex);
        Assert.Equal(1, head.Equal.Equal!.ItemIndex);
        Assert.Null(head.Next);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CpuWallSplitInterpolatesTextureAndLightmapAndRebuildsBothHalves(bool ceiling)
    {
        var list = new DrawList();
        list.Add(new DrawList.Flat(6, ceiling));
        var original = Wall(5);
        list.Add(original);
        var plane = list.MakeSortList()!;
        var host = new Recorder();
        list.SortWallIntoPlane(plane, plane.Next!, ceiling ? 4 : 8, host);
        var far = Assert.IsType<DrawList.Wall>(list.Items[plane.Left!.ItemIndex]);
        var near = Assert.IsType<DrawList.Wall>(list.Items[plane.Right!.ItemIndex]);
        var low = ceiling ? near : far;
        var high = ceiling ? far : near;
        Assert.Equal(new Vector2(6), low.Top);
        Assert.Equal(new Vector2(6), high.Bottom);
        Assert.Equal(original.Bottom, low.Bottom);
        Assert.Equal(original.Top, high.Top);
        Assert.Equal(new Vector2(1, .5f), low.Texture.UpperRight);
        Assert.Equal(new Vector2(0, .5f), high.Texture.LowerLeft);
        Assert.Equal(new Vector2(0, 4), low.Lightmap.UpperLeft);
        Assert.Equal(new Vector2(1, 4), high.Lightmap.LowerRight);
        Assert.Equal(new[] { 6, 0 }, host.WallVertexCounts);
        Assert.Equal(4, far.VertexCount);
        Assert.Equal(4, near.VertexCount);
    }

    [Fact]
    public void ShaderSplitCopiesGeometryAndLeavesVertexWorkForClipPlanes()
    {
        var list = new DrawList();
        var wall = Wall(5);
        var model = new DrawList.Sprite(default, Vector2.One, 12, 10, 0, 1, true);
        list.Add(new DrawList.Flat(6, false));
        list.Add(wall);
        list.Add(model);
        var plane = list.MakeSortList()!;
        var host = new Recorder { HasClipPlanes = true };
        list.SortWallIntoPlane(plane, plane.Next!, 8, host);
        list.SortSpriteIntoPlane(plane, plane.Next!, 8, hasClipPlanes: true);
        Assert.Empty(host.WallVertexCounts);
        Assert.Same(wall, list.Items[1]);
        Assert.Equal(wall, list.Items[3]);
        Assert.NotSame(wall, list.Items[3]);
        Assert.Equal(model, list.Items[4]);
        Assert.Equal(2, plane.Left!.ItemIndex);
        Assert.Equal(4, plane.Right!.ItemIndex);
        Assert.Equal(1, plane.Left.Next!.ItemIndex);
        Assert.Equal(3, plane.Right.Next!.ItemIndex);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CpuSpriteSplitInterpolatesVerticalTextureCoordinateAndPlacesFarHalfFirst(bool ceiling)
    {
        var list = new DrawList();
        list.Add(new DrawList.Flat(6, ceiling));
        list.Add(new DrawList.Sprite(default, Vector2.One, 10, 2, .25f, .75f, false));
        var plane = list.MakeSortList()!;
        list.SortSpriteIntoPlane(plane, plane.Next!, ceiling ? 4 : 8, hasClipPlanes: false);
        var far = Assert.IsType<DrawList.Sprite>(list.Items[plane.Left!.ItemIndex]);
        var near = Assert.IsType<DrawList.Sprite>(list.Items[plane.Right!.ItemIndex]);
        var low = ceiling ? near : far;
        var high = ceiling ? far : near;
        Assert.Equal((6f, 2f, .5f, .75f), (low.Z1, low.Z2, low.VTop, low.VBottom));
        Assert.Equal((10f, 6f, .25f, .5f), (high.Z1, high.Z2, high.VTop, high.VBottom));
    }

    private static DrawList.Wall Wall(float viewDistance) => new(default, Vector2.One, new(10), new(2),
        new(new(0, 1), new(0, 0), new(1, 0), new(1, 1)),
        new(new(0, 6), new(0, 2), new(1, 2), new(1, 6)), viewDistance, 6);

    private sealed class Recorder : DrawList.Host
    {
        public bool HasClipPlanes { get; init; }
        public List<int> WallVertexCounts { get; } = [];
        public DrawList.Wall MakeWallVertices(DrawList.Wall wall, bool noSplit)
        {
            Assert.False(noSplit);
            WallVertexCounts.Add(wall.VertexCount);
            return wall with { VertexCount = 4 };
        }
    }
}
