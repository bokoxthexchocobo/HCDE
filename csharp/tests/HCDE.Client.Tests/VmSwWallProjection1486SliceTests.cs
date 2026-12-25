using System.Numerics;
using Project = HCDE.Client.VmSwWallProjection1486Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Wall = HCDE.Client.VmSwMaskedSprite1482Slice.Wall;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;

namespace HCDE.Client.Tests;

public class VmSwWallProjection1486SliceTests
{
    private static readonly Project.View View = new(0, 1, 0, 1, 50, 10, 2, 100, 20, 0);

    [Fact]
    public void EndpointsClipBothEdgesAndRemapTheReverseSideAtPixelCenters()
    {
        var first = new Point(8, 16, 0);
        var second = new Point(8, -16, 0);
        var segment = new Project.Segment(new(0, 2, 0), new(0, 6, 0), default, new(0, 8, 0), true);
        var result = Project.ProjectEndpoints(View, first, second, false, segment)!.Value;
        Assert.Equal(new Vector2(-16, 8), result.Left);
        Assert.Equal(new Vector2(16, 8), result.Right);
        Assert.Equal((0, 100), (result.Projection.X1, result.Projection.X2));
        Assert.Equal(8, result.Projection.Depth1);
        Assert.Equal(0.62375f, result.Projection.U1, 5);
        Assert.Equal(0.37375f, result.Projection.U2, 5);
        Assert.Null(Project.ProjectEndpoints(View, new(0.001, 0, 0), new(0.001, -0.0005, 0), false));
    }

    [Fact]
    public void UnequalDepthsRemapReciprocalDepthAndMirrorsReverseTheScreenSpan()
    {
        var first = new Point(10, 5, 0);
        var second = new Point(20, -5, 0);
        var result = Project.ProjectEndpoints(View, first, second, false)!.Value;
        Assert.Equal((25, 63), (result.Projection.X1, result.Projection.X2));
        Assert.Equal(10f / (1f - 0.5f / 37.5f * 0.5f), result.Projection.Depth1, 5);
        var mirror = Project.ProjectEndpoints(View, first, second, true)!.Value;
        Assert.Equal((38, 75), (mirror.Projection.X1, mirror.Projection.X2));
        Assert.Equal(new Vector2(-5, 20), mirror.Left);
        Assert.Equal(new Vector2(5, 10), mirror.Right);
    }

    [Fact]
    public void HeightProjectionReportsCullAndClipsOnlyTheRequestedColumns()
    {
        var view = View with { Width = 6 };
        var wall = new Wall(1, 5, 2, 2, 0, 1);
        short[] output = [42, 42, 42, 42, 42, 42];
        Assert.Equal(Project.Cull.OutsideAbove, Project.ProjectHeight(view, 11, wall, output));
        Assert.Equal(new short[] { 42, 0, 0, 0, 0, 42 }, output);
        Assert.Equal(Project.Cull.OutsideBelow, Project.ProjectHeight(view, -11, wall, output));
        Assert.Equal(new short[] { 42, 20, 20, 20, 20, 42 }, output);
        Assert.Equal(Project.Cull.Visible, Project.ProjectHeight(view, 12, -16, wall, output));
        Assert.Equal(new short[] { 42, 0, 5, 12, 19, 42 }, output);

        Project.ClipTop(1, 5, output, [0, 2, 8, 0, 0, 0]);
        Project.ClipBottom(1, 5, output, [0, 20, 20, 10, 11, 0]);
        Assert.Equal(new short[] { 42, 2, 8, 10, 11, 42 }, output);
    }

    [Fact]
    public void EmptySilhouetteRetainsTheNativeOffscreenClassification()
    {
        var wall = new Wall(0, 0, 2, 2, 0, 1);
        short[] output = [42];
        Assert.Equal(Project.Cull.OutsideAbove, Project.ProjectHeight(View, 11, wall, output));
        Assert.Equal(Project.Cull.OutsideBelow, Project.ProjectHeight(View, -11, wall, output));
        Assert.Equal(Project.Cull.Visible, Project.ProjectHeight(View, 0, wall, output));
        Assert.Equal(42, output[0]);
    }

    [Fact]
    public void SlopedSilhouetteUsesClippedWorldEndpointsInBothDirections()
    {
        var view = View with { Width = 4 };
        var wall = new Wall(0, 4, 2, 2, 0, 1);
        var coords = new Project.Coords(wall, new(-4, 2), new(4, 2));
        var plane = new Plane(new(-1, 0, 1), 0);
        var output = new short[4];
        var first = new Point(0, 0, 0);
        var second = new Point(8, 0, 0);
        Assert.Equal(Project.Cull.Visible, Project.ProjectPlane(view, plane, coords, first, second, false, output));
        Assert.Equal(new short[] { 8, 7, 6, 5 }, output);
        Assert.Equal(Project.Cull.Visible, Project.ProjectPlane(view, plane, coords, first, second, true, output));
        Assert.Equal(new short[] { 4, 5, 6, 7 }, output);
    }

    [Fact]
    public void PlaneProjectionUsesViewHeightAndReusesTheFirstHeightForOneColumn()
    {
        var view = View with { Z = 1 };
        var output = new short[3];
        var coords = new Project.Coords(new(1, 2, 2, 4, 0, 1), default, default);
        Assert.Equal(Project.Cull.Visible, Project.ProjectPlane(view, new Plane(new(0, 0, 1), -3),
            coords, default, default, false, output));
        Assert.Equal(8, output[1]);

        var slope = new Plane(new(-1, 0, 1), 0);
        Assert.Equal(Project.Cull.OutsideAbove, Project.ProjectPlane(view, slope, coords,
            new(30, 0, 0), default, false, output));
        Assert.Equal(0, output[1]);
    }
}
