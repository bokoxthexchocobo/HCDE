using Projection = HCDE.Client.VmClipperProjection1464Slice;

namespace HCDE.Client.Tests;

public class VmClipperProjection1464SliceTests
{
    private static readonly Projection.View Forward = new(new(0, 0, 0), new(0, 0, 0), 0, 0, 1, 0, 1, 0)
    {
        CameraZ = 20, ScreenProjection = .1, ScreenProjectionX = .1, FieldOfView = 90, FrustumAngle = 0x20000000
    };

    [Fact]
    public void PerspectiveYawAndPitchUseTheNativeUnsignedAngleCircle()
    {
        var projection = new Projection(new());
        Assert.Equal(0u, Projection.AngleToPseudo(0));
        Assert.Equal(0x40000000u, Projection.AngleToPseudo(0x40000000));
        Assert.Equal(0x80000000u, Projection.AngleToPseudo(0x80000000));
        Assert.Equal(0xc0000000u, Projection.AngleToPseudo(0xc0000000));
        Assert.Equal(0x40000000u, Projection.PitchToPseudo(0));
        Assert.Equal(0xe0000000u, projection.PointToPseudoAngle(Forward, 8, -8));
        Assert.Equal(0u, projection.PointToPseudoAngle(Forward, 0, 0));
        Assert.Equal(0x40000000u, projection.PointToPseudoPitch(Forward, 8, 0, 0));
        Assert.Equal(0xc0000000u, projection.PointToPseudoPitch(Forward, -8, 0, 0));
        Assert.Equal(0u, projection.PointToPseudoPitch(Forward, 0, 0, 0));
    }

    [Fact]
    public void RadarUsesTheOffsetOriginAndOrthographicClampsAtViewEdges()
    {
        var projection = new Projection(new());
        var radar = Forward with { Radar = true, Orthographic = true, OffsetPosition = new(8, 0, 0) };
        Assert.Equal(0x40000000u, projection.PointToPseudoAngle(radar, 8, 4));
        var ortho = Forward with { Orthographic = true, CameraOffsetLength = 1 };
        Assert.Equal(Projection.AngleToPseudo(0x20000000), projection.PointToPseudoAngle(ortho, 10, 30));
        Assert.Equal(Projection.AngleToPseudo(0xe0000000), projection.PointToPseudoAngle(ortho, 10, -30));
        Assert.Equal(Projection.AngleToPseudo(0x08000000), projection.PointToPseudoAngle(ortho, 0, 5));
        Assert.Equal(Projection.PitchToPseudo(-67.5), projection.PointToPseudoPitch(ortho, 10, 0, 30));
        Assert.Equal(Projection.PitchToPseudo(-45), projection.PointToPseudoPitch(ortho, 10, 0, 10));
        Assert.Equal(0u, projection.PointToPseudoAngle(ortho with { CameraOffsetLength = 0 }, 10, 30));
    }

    [Fact]
    public void BoundingBoxesUseVisibleAngularSpansAndOrthographicPitchExtent()
    {
        var clipper = new VmVisibilityClipper1463Slice();
        var projection = new Projection(clipper);
        var box = new Projection.Box(2, -2, 8, 12);
        Assert.True(projection.CheckBox(Forward, box));
        clipper.Add(projection.PointToPseudoAngle(Forward, 8, -2), projection.PointToPseudoAngle(Forward, 8, 2));
        Assert.False(projection.CheckBox(Forward, box));
        Assert.True(projection.CheckBox(Forward with { Position = new(10, 0, 0) }, box));
        Assert.True(projection.CheckBoxOrthoPitch(Forward, box));
        Assert.False(projection.CheckBoxOrthoPitch(Forward with { Orthographic = true }, box));
        Assert.True(projection.CheckBoxOrthoPitch(Forward with { Orthographic = true, CameraOffsetLength = 1 }, box));
    }

    [Fact]
    public void OrthographicBoundsStayVisibleWhenPitchProjectionIsSingular()
    {
        var projection = new Projection(new());
        var view = Forward with { Orthographic = true, CameraOffsetLength = 1 };
        var box = new Projection.Box(2, -2, 8, 12);
        Assert.True(projection.CheckBoxOrthoPitch(view with { ScreenProjection = 0 }, box));
        Assert.True(projection.CheckBoxOrthoPitch(view with { PitchCos = 0 }, box));
    }

    [Fact]
    public void PitchRetainsTheNativePrecisionOfTheSelectedPath()
    {
        var floatProjection = new Projection(new()) { SinglePrecisionPitch = true };
        var doubleProjection = new Projection(new()) { SinglePrecisionPitch = false };
        const double scale = 0x40000000;
        var sse = (uint)Math.Round((1.0 + 4f / 7) * scale);
        var scalar = (uint)Math.Round((1.0 + 4.0 / 7) * scale);
        Assert.NotEqual(scalar, sse);
        Assert.Equal(sse, floatProjection.PointToPseudoPitch(Forward, 3, 0, 4));
        Assert.Equal(scalar, doubleProjection.PointToPseudoPitch(Forward, 3, 0, 4));
    }
}
