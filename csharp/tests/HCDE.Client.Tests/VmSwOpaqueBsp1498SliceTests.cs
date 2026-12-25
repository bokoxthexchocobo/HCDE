using Bsp = HCDE.MapLoader.VmMapLoaderLoadGlSubsectorsAndNodes;
using Render = HCDE.Client.VmSwOpaqueBsp1498Slice;

namespace HCDE.Client.Tests;

public class VmSwOpaqueBsp1498SliceTests
{
    private static readonly Render.View View = new(default, new(0, 1, 0, 1, 160, 100, 1, 320, 200, 0), false);

    [Fact]
    public void BoundingBoxProjectsHalfOpenScreenRangeAndMirrorsItsCorners()
    {
        var host = new Recorder();
        var renderer = new Render(host);
        float[] box = [3, -1, 10, 12];
        Assert.True(renderer.CheckBoundingBox(View, box));
        Assert.True(renderer.CheckBoundingBox(View with { Mirror = true }, box));
        Assert.Equal(new[] { (112, 176), (144, 208) }, host.Checks);
    }

    [Fact]
    public void ViewInsideBoxBypassesClipperAndBoxBehindViewIsRejected()
    {
        var host = new Recorder { Visible = false };
        var renderer = new Render(host);
        Assert.True(renderer.CheckBoundingBox(View, [2, -2, -2, 2]));
        Assert.False(renderer.CheckBoundingBox(View, [2, -2, -12, -10]));
        Assert.Empty(host.Checks);
    }

    [Fact]
    public void SceneVisitsNearChildBeforeCheckingFarVisibilityAndResetsSectorTracking()
    {
        var host = new Recorder { HideAfterFirstSubsector = true };
        var renderer = new Render(host);
        var root = new Bsp.BspNode { Y = -2 << 16, Dx = 1 << 16 };
        root.Children[1] = new() { IsSubsector = true, Index = 1 };
        root.Children[0] = new() { IsSubsector = true, Index = 0 };
        root.Bbox[0] = [3, -1, 10, 12];
        var state = new Render.SceneState { InSubsector = 0 };
        state.SubsectorDepths.Add(0);
        state.PvsSubsectors.Add(0);
        state.SeenSpriteSectors.Add(3);
        state.SeenActors.Add(new object());

        renderer.RenderScene(View, [root], 2, state);
        Assert.Equal(new[] { "start", "subsector 1", "clip", "stop" }, host.Events);
        Assert.Equal(new[] { uint.MaxValue, 0u }, state.SubsectorDepths);
        Assert.Equal(new[] { 1 }, state.PvsSubsectors);
        Assert.Empty(state.SeenSpriteSectors);
        Assert.Empty(state.SeenActors);
        Assert.Null(state.InSubsector);
    }

    [Fact]
    public void NodelessSceneRendersFirstSubsectorAndClearsOnlyActiveClipColumns()
    {
        var host = new Recorder { MainThread = false };
        new Render(host).RenderScene(View, [], 1, new());
        Assert.Equal(new[] { "subsector 0" }, host.Events);
        short[] floor = [9, 9, 9];
        short[] ceiling = [9, 9, 9];
        Render.ClearClip(floor, ceiling, 2, 200);
        Assert.Equal(new short[] { 200, 200, 9 }, floor);
        Assert.Equal(new short[] { 0, 0, 9 }, ceiling);
    }

    private sealed class Recorder : Render.Host
    {
        public bool MainThread { get; init; } = true;
        public bool Visible { get; set; } = true;
        public bool HideAfterFirstSubsector { get; init; }
        public List<string> Events { get; } = [];
        public List<(int, int)> Checks { get; } = [];
        public void StartWallTimer() => Events.Add("start");
        public void StopWallTimer() => Events.Add("stop");
        public bool IsVisible(int first, int last)
        {
            Events.Add("clip");
            Checks.Add((first, last));
            return Visible;
        }
        public void RenderSubsector(int index, Render.SceneState state)
        {
            Events.Add($"subsector {index}");
            state.SubsectorDepths[index] = (uint)state.PvsSubsectors.Count;
            state.PvsSubsectors.Add(index);
            if (HideAfterFirstSubsector)
                Visible = false;
        }
    }
}
