using Line = HCDE.Client.VmSwRenderLine1493Slice;
using Setup = HCDE.Client.VmSwWallSetup1495Slice;

namespace HCDE.Client.Tests;

public class VmSwWallSetup1495SliceTests
{
    private static readonly Setup.Options Options = new(new(0, 1, 0, 1, 160, 100, 8, 320, 200, 5),
        new(0, 0, 5), false, 99, 97, true, false);
    private static readonly Setup.Planes DefaultPlanes = new(false, false, 1, 1, 0);

    [Fact]
    public void SharedSkyCopiesUpperEdgeAfterTextureSelectionAndSuppressesUpperTier()
    {
        var host = new Recorder();
        var state = MakeState(frontCeiling: 20, backCeiling: 12, sky: true);
        var result = Setup.SetWallVariables(host, Options, state);

        Assert.Equal(1, host.Mapped);
        Assert.True(host.AtTextureSetup!.HasUpper);
        Assert.False(result.HasUpper);
        Assert.False(result.MarkCeiling);
        Assert.Equal(result.Edges.Upper[8..12], result.Edges.Top[8..12]);
        Assert.NotEqual(host.TopBeforeSkyFix, result.Edges.Top[8]);
    }

    [Fact]
    public void HorizonSetsOnlyWallColumnsAndHonorsAutomapSuppression()
    {
        var host = new Recorder();
        var state = MakeState(frontCeiling: 20, backCeiling: 20, sky: false);
        state = state with { Material = state.Material with { Special = Setup.Special.Horizon } };
        var result = Setup.SetWallVariables(host, Options with { DontMapLines = true }, state);

        Assert.Equal(0, host.Mapped);
        Assert.Equal(new short[] { 0, 97, 97, 97, 97, 0 }, result.Edges.Top[7..13]);
        Assert.Equal(result.Edges.Top, result.Edges.Bottom);
        Assert.False(result.MarkFloor);
        Assert.False(result.MarkCeiling);
    }

    [Fact]
    public void MiddleClippingAndFrontMirrorMarkBothVisiblePlanes()
    {
        var host = new Recorder();
        var state = MakeState(frontCeiling: 20, backCeiling: 20, sky: false);
        state = state with { Material = state.Material with { SideClipsOrWraps = true } };
        var result = Setup.SetWallVariables(host, Options, state);
        Assert.True(result.MarkFloor);
        Assert.True(result.MarkCeiling);

        state = state with { Material = new(Setup.Special.Mirror, false, false, false) };
        Assert.True(Setup.ShouldMarkPortal(state, Options, state.Wall.Segment.Line!));
        Assert.False(Setup.ShouldMarkPortal(state, Options, state.Wall.Segment.Line! with { ReverseSide = true }));
        Assert.True(Setup.SetWallVariables(host, Options, state).MarkCeiling);
    }

    private static Setup.State MakeState(double frontCeiling, double backCeiling, bool sky)
    {
        var floor = new Line.Surface(new(new(0, 0, 1), 0), 1, null, 0, 0, new(true));
        var ceiling = floor with { Plane = new(new(0, 0, -1), frontCeiling), Texture = sky ? 99 : 2 };
        var front = new Line.Sector(floor, ceiling, 128, default, false);
        var back = front with { Ceiling = ceiling with { Plane = new(new(0, 0, -1), backCeiling) } };
        var line = new Line.Line(default, new(1, 0, 0), false, false, false, true, false);
        var segment = new Line.Segment(default, new(1, 0, 0), line, back);
        var wall = new Line.Wall(segment, new(), front, back, new(0, 0, frontCeiling, frontCeiling),
            new(0, 0, backCeiling, backCeiling), new(new(8, 12, 2, 3, 0, 1), default, default),
            new object(), new object(), new(false, false, false), false);
        return new(wall, new(Setup.Special.None, false, false, false), DefaultPlanes, DefaultPlanes);
    }

    private sealed class Recorder : Setup.Host
    {
        public int Mapped { get; private set; }
        public Setup.Result? AtTextureSetup { get; private set; }
        public short TopBeforeSkyFix { get; private set; }
        public void MarkMapped(Line.Line line) => Mapped++;
        public void SetTextures(Setup.State state, Setup.Result setup)
        {
            AtTextureSetup = setup;
            TopBeforeSkyFix = setup.Edges.Top[8];
        }
    }
}
