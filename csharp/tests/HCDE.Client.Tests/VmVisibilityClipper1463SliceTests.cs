using Clipper = HCDE.Client.VmVisibilityClipper1463Slice;

namespace HCDE.Client.Tests;

public class VmVisibilityClipper1463SliceTests
{
    [Fact]
    public void AddingRangesMergesTouchesAndBothOverlappingEdges()
    {
        var clipper = new Clipper();
        clipper.Add(100, 200);
        clipper.Add(120, 180);
        clipper.Add(300, 400);
        clipper.Add(150, 350);
        clipper.Add(400, 450);
        clipper.Add(50, 70);
        Assert.Equal(new Clipper.AngleRange[] { new(50, 70), new(100, 450) }, clipper.Ranges);
        Assert.False(clipper.IsVisible(101, 449));
        Assert.True(clipper.IsVisible(65, 110));
    }

    [Fact]
    public void WrappingAtZeroTestsBothPartsOfTheAngleRange()
    {
        var clipper = new Clipper();
        clipper.Add(uint.MaxValue - 50, 40);
        Assert.False(clipper.IsVisible(uint.MaxValue - 20, 10));
        Assert.False(clipper.IsVisible(0, 0));
        Assert.True(clipper.IsVisible(uint.MaxValue - 70, 10));

        clipper.Remove(uint.MaxValue - 20, 10);
        Assert.Equal(new Clipper.AngleRange[] { new(10, 40), new(uint.MaxValue - 50, uint.MaxValue - 20) }, clipper.Ranges);
        Assert.True(clipper.IsVisible(uint.MaxValue - 20, 10));
    }

    [Fact]
    public void RemovalSplitsAndTrimsWhilePreservingNativeEndpoints()
    {
        var clipper = new Clipper();
        clipper.Add(10, 60);
        clipper.Remove(20, 40);
        Assert.Equal(new Clipper.AngleRange[] { new(10, 20), new(40, 60) }, clipper.Ranges);
        clipper.Remove(15, 45);
        Assert.Equal(new Clipper.AngleRange[] { new(10, 15), new(45, 60) }, clipper.Ranges);
        clipper.Remove(10, 15);
        Assert.Equal(new Clipper.AngleRange(45, 60), Assert.Single(clipper.Ranges));
        clipper.Remove(50, 50);
        clipper.Add(50, 50);
        Assert.Equal(new Clipper.AngleRange[] { new(45, 50), new(50, 60) }, clipper.Ranges);
        Assert.True(clipper.IsVisible(48, 52));
    }

    [Fact]
    public void ContainedAdditionDoesNotJoinRangesTouchingAtARemovalBoundary()
    {
        var clipper = new Clipper();
        clipper.Add(0, 30);
        clipper.Remove(10, 10);
        clipper.Add(10, 20);
        Assert.Equal(new Clipper.AngleRange[] { new(0, 10), new(10, 30) }, clipper.Ranges);
        Assert.True(clipper.IsVisible(5, 15));
    }

    [Fact]
    public void SilhouetteIsProtectedFromLaterRemovalsUntilClear()
    {
        var clipper = new Clipper();
        clipper.Add(10, 20);
        clipper.Add(30, 40);
        clipper.SetSilhouette();
        clipper.Add(0, 50);
        clipper.SetSilhouette();
        clipper.Remove(0, 50);
        Assert.Equal(new Clipper.AngleRange[] { new(10, 20), new(30, 40) }, clipper.Ranges);
        Assert.True(clipper.IsVisible(20, 30));
        clipper.Blocked = true;
        var generation = Clipper.Generation;
        clipper.Clear();
        Assert.False(clipper.Blocked);
        Assert.NotEqual(generation, Clipper.Generation);
        Assert.Empty(clipper.Ranges);
        clipper.Add(0, 50);
        clipper.Remove(0, 50);
        Assert.Empty(clipper.Ranges);
    }
}
