using System.Numerics;
using Tex = HCDE.Client.VmSwWallTexcoords1485Slice;
using Wall = HCDE.Client.VmSwMaskedSprite1482Slice.Wall;

namespace HCDE.Client.Tests;

public class VmSwWallTexcoords1485SliceTests
{
    private static readonly Wall Projection = new(0, 4, 2, 4, 0, 1);
    private static readonly Tex.View View = new(0, 10, 1);
    private static readonly Tex.Mapping Identity = new(1, 1, 0, 0);

    [Fact]
    public void PerspectiveGradientsPreserveScreenOriginAndReciprocalDepth()
    {
        var result = Tex.Project(View, 64, Projection, new(64, 32, 1, 1), 0, 8, 2, false);
        Assert.Equal(0.5f, result.StartX);
        Assert.Equal(new Vector3(0, 0.125f, 0.5f), result.Origin);
        Assert.Equal(new Vector3(0.0625f, -0.015625f, -0.0625f), result.StepX);
        Assert.Equal(new Vector3(0, 0.0625f, 0), result.StepY);

        var flipped = Tex.Project(View, -64, Projection, new(64, 32, 1, 1), 0, 8, 2, true);
        Assert.Equal(result, flipped);
    }

    [Fact]
    public void ScreenProjectionRoundsAfterApplyingDoublePrecisionViewportValues()
    {
        var view = View with { CenterY = 16777217 };
        var result = Tex.Project(view, 64, Projection, new(64, 32, 1, 1), 0, 8, 2, false);
        Assert.Equal(12.5f / 208, result.StepY.Y, 6);
    }

    [Fact]
    public void PeggingUsesTheCorrectSectorAndPairedSkyTextureHeight()
    {
        var texture = new Tex.Texture(64, 32, 1, 1);
        var side = new Tex.Side(64, Identity with { ScaleY = -1 }, Identity, Identity,
            DontPegTop: true, DontPegBottom: true);
        var front = new Tex.Sector(4, 24, true);
        var back = new Tex.Sector(8, 16, true);
        Assert.Equal(8f / 64, Tex.ProjectTop(View, front, back, side, Projection, texture).Origin.Y);
        Assert.Equal(36f / 64, Tex.ProjectMid(View, front, side, Projection, texture).Origin.Y);
        Assert.Equal(40f / 64, Tex.ProjectTranslucent(View, front, back, side, Projection, texture).Origin.Y);
        Assert.Equal(16f / 64, Tex.ProjectBottom(View, front, back, side, Projection, texture).Origin.Y);
        Assert.Equal(24f / 64, Tex.ProjectBottom(View, front, back with { SkyCeiling = false },
            side, Projection, texture).Origin.Y);
    }

    [Fact]
    public void TextureOffsetsUseNativeWrappingSignAndRounding()
    {
        var side = new Tex.Side(32, Identity, new(-2, -3, 0.25, -4), new(1, 2, 0, -4));
        var texture = new Tex.Texture(64, 32, 2, 0.5, true);
        Assert.Equal(-6, Tex.GetRowOffset(side, texture, Tex.Tier.Middle));
        Assert.Equal(28, Tex.GetRowOffset(side, texture, Tex.Tier.Bottom));
        Assert.Equal(65536, Tex.GetXOffset(side, texture, Tex.Tier.Middle));
        Assert.Equal(-16384, Tex.GetXOffset(side, texture with { WorldPanning = false }, Tex.Tier.Middle));
    }

    [Fact]
    public void FloorWallSelectsSideScaleButCombinesOnlyMiddleOffsets()
    {
        var side = new Tex.Side(64, new(2, 2, 20, 20), new(1, 1, 0.5, -6), new(5, 5, 20, 20));
        var master = new Tex.Side(99, Identity, new(3, 4, 0.5, 2), Identity);
        var texture = new Tex.Texture(64, 32, 1, 1, true);
        var floor = new Tex.Floor(master, 12, true, true);
        var upper = Tex.Project3DFloor(View, floor, side, Projection, texture);
        Assert.Equal(2f / 128, upper.Origin.X);
        Assert.Equal(80f / 64, upper.Origin.Y);

        var middle = Tex.Project3DFloor(View, floor with { UpperTexture = false, LowerTexture = false },
            side, Projection, texture with { WorldPanning = false });
        Assert.Equal(1f / 128, middle.Origin.X);
        Assert.Equal(76f / 64, middle.Origin.Y);
    }
}
