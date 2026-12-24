using Wipe = HCDE.Client.VmScreenWipe1454Slice;

namespace HCDE.Client.Tests;

public class VmScreenWipe1454SliceTests
{
    private sealed class Texture(string name, List<string> events) : Wipe.Texture
    {
        public override int Width => 640;
        public override int Height => 400;
        public override void Dispose() => events.Add($"dispose {name}");
    }

    private sealed class Host(params ulong[] times) : Wipe.Host
    {
        private readonly Queue<ulong> clock = new(times);
        public List<string> Events { get; } = [];
        public List<Wipe.Layer> Layers { get; } = [];
        public bool CapFps { get; init; }
        public bool FailUnfreeze { get; init; }
        public bool FlipY => true;
        public ulong Milliseconds => clock.Dequeue();
        public void WaitVbl(int ticks) => Events.Add($"wait {ticks}");
        public void EndFrame() => Events.Add("end");
        public void BeginFrame() => Events.Add("begin");
        public void Draw(Wipe.Layer layer) => Layers.Add(layer);
        public void UpdateScreen() => Events.Add("update");
        public void FrameDone() => Events.Add("done");
        public void FreezeTime(bool frozen)
        {
            Events.Add($"freeze {frozen}");
            if (!frozen && FailUnfreeze) throw new InvalidOperationException("Clock failed to unfreeze.");
        }
        public void PauseEffects(bool paused, int slot) => Events.Add($"pause {paused} {slot}");
        public void ClearPreviousTime() => Events.Add("reset time");
    }

    private sealed class OneTick : Wipe.Effect
    {
        public override bool Interpolatable => true;
        public int Ticks { get; private set; }
        public override bool Run(int ticks, Wipe.Texture start, Wipe.Texture end, Wipe.Host host)
        {
            Ticks = ticks;
            return true;
        }
    }

    [Fact]
    public void CrossfadeDrawsTheNewScreenOverTheOldAtTheNativeAlpha()
    {
        var host = new Host();
        var start = new Texture("old", host.Events);
        var end = new Texture("new", host.Events);
        var effect = new Wipe.Crossfade();

        Assert.False(effect.Run(16, start, end, host));
        Assert.False(effect.RunInterpolated(0.5, start, end, host));
        Assert.True(effect.Run(16, start, end, host));
        Assert.Equal(new[] { 1f, .5f, 1f, 16.5f / 32, 1f, 1f }, host.Layers.Select(layer => layer.Alpha));
        Assert.Equal(new Wipe.Texture[] { start, end, start, end, start, end }, host.Layers.Select(layer => layer.Texture));
        Assert.All(host.Layers, layer => Assert.True(layer.FlipY));
    }

    [Fact]
    public void MeltUsesNativeStripClippingAndFractionalMovement()
    {
        var host = new Host();
        var start = new Texture("old", host.Events);
        var end = new Texture("new", host.Events);
        var randomCalls = 0;
        var effect = new Wipe.Melt(() => randomCalls++ == 0 ? (byte)0 : (byte)1);
        Assert.Equal(320, randomCalls);

        Assert.False(effect.Run(1, start, end, host));
        Assert.Equal(321, host.Layers.Count);
        Assert.Equal(new Wipe.Layer(start, true, 2, ClipLeft: 0, ClipRight: 2), host.Layers[1]);
        Assert.Equal(new Wipe.Layer(start, true, 2, ClipLeft: 638, ClipRight: 640), host.Layers[^1]);

        host.Layers.Clear();
        Assert.False(effect.RunInterpolated(0.5, start, end, host));
        Assert.Equal(4, host.Layers[1].Y);
        Assert.True(effect.Run(200, start, end, host));
    }

    [Fact]
    public void MeltZeroTicksKeepsIntegerAndInterpolatedDrawingDistinct()
    {
        var host = new Host();
        var start = new Texture("old", host.Events);
        var end = new Texture("new", host.Events);
        var effect = new Wipe.Melt(() => 15);

        Assert.False(effect.Run(0, start, end, host));
        Assert.Same(end, Assert.Single(host.Layers).Texture);
        host.Layers.Clear();
        Assert.False(effect.RunInterpolated(0, start, end, host));
        Assert.Equal(321, host.Layers.Count);
        Assert.Equal(0, host.Layers[1].Y);
    }

    [Fact]
    public void FailedClockCleanupStillResumesSoundAndClearsPreviousTime()
    {
        var host = new Host(0, 800) { FailUnfreeze = true };
        Assert.Throws<InvalidOperationException>(() => Wipe.Perform(host,
            () => new Texture("old", host.Events), () => new Texture("new", host.Events),
            () => new Wipe.Crossfade()));
        Assert.Equal(new[] { "freeze False", "pause False 1", "reset time" }, host.Events.TakeLast(3));
    }

    [Fact]
    public void FrameLoopUpdatesOverlaysAndRestoresTimeInBothTimingModes()
    {
        var host = new Host(0, 400, 800);
        Wipe.Perform(host, () => new Texture("old", host.Events), () => new Texture("new", host.Events),
            () => new Wipe.Crossfade(), () => host.Events.Add("overlay"));
        Assert.Equal(new[]
        {
            "end", "pause True 1", "freeze True",
            "begin", "overlay", "end", "update", "done",
            "begin", "overlay", "end", "update", "done",
            "dispose old", "dispose new", "freeze False", "pause False 1", "reset time"
        }, host.Events);

        var capped = new Host(0, 24, 60) { CapFps = true };
        var effect = new OneTick();
        Wipe.Perform(capped, () => new Texture("old", capped.Events), () => new Texture("new", capped.Events),
            () => effect);
        Assert.Equal(2, capped.Events.Count(item => item == "wait 2"));
        Assert.Equal(1, effect.Ticks);
    }
}
