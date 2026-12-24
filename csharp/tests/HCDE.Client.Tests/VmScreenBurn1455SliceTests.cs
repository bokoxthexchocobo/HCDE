using Burn = HCDE.Client.VmScreenBurn1455Slice;
using Wipe = HCDE.Client.VmScreenWipe1454Slice;

namespace HCDE.Client.Tests;

public class VmScreenBurn1455SliceTests
{
    private sealed class Texture(string name, List<string> events) : Wipe.Texture
    {
        public override int Width => 640;
        public override int Height => 400;
        public override void Dispose() => events.Add($"dispose {name}");
    }

    private sealed class Mask(List<string> events) : Burn.Mask
    {
        public uint[] Pixels { get; private set; } = [];
        public void CheckSize() => Assert.Equal(4096, Pixels.Length);
        public override void CleanHardwareTextures() => events.Add("clean mask");
        public override void WritePixels(ReadOnlySpan<uint> pixels)
        {
            events.Add("write pixels");
            Pixels = pixels.ToArray();
        }
        public override void Dispose() => events.Add("dispose mask");
    }

    private sealed class Host : Burn.Backend, Wipe.Host
    {
        private ulong time;
        public List<string> Events { get; } = [];
        public List<Wipe.Layer> Layers { get; } = [];
        public Mask? Created { get; private set; }
        public bool CapFps => false;
        public bool FlipY => true;
        public ulong Milliseconds { get { Events.Add("clock"); return time; } }
        public void WaitVbl(int ticks) => time += 25;
        public void EndFrame() => Events.Add("end");
        public void BeginFrame() => Events.Add("begin");
        public void Draw(Wipe.Layer layer) => Layers.Add(layer);
        public void UpdateScreen() => Events.Add("update");
        public void FrameDone() => Events.Add("done");
        public void FreezeTime(bool frozen) => Events.Add($"freeze {frozen}");
        public void PauseEffects(bool paused, int slot) => Events.Add($"pause {paused} {slot}");
        public void ClearPreviousTime() => Events.Add("reset clock");
        public Burn.Mask CreateMask(int width, int height)
        {
            Assert.Equal((64, 64), (width, height));
            Events.Add("create mask");
            return Created = new Mask(Events);
        }
        public void ClearTextureLayers(Wipe.Texture texture) => Events.Add("clear layers");
        public void AddTextureLayer(Wipe.Texture texture, Burn.Mask mask) => Events.Add("add layer");
        public void CleanTextureDescriptors(Wipe.Texture texture) => Events.Add("clean descriptors");
    }

    [Fact]
    public void HeatWrapsAcrossEdgesAndKeepsTheGeneratorPhaseAcrossBuffers()
    {
        var controller = new Burn(() => 255, new Host());
        var first = new byte[28];
        Assert.Equal(18, controller.Calculate(first, 4, 2, 8));
        Assert.Equal(new byte[] { 19, 19, 19, 19, 9, 9, 50, 9 }, first[..8]);
        var second = new byte[28];
        Assert.Equal(18, controller.Calculate(second, 4, 2, 8));
        Assert.Equal(new byte[] { 19, 19, 19, 19, 50, 9, 9, 9 }, second[..8]);
    }

    [Fact]
    public void HeatWrapsRowsWhoseWidthIsNotAPowerOfTwo()
    {
        var controller = new Burn(() => 0, new Host());
        var heat = new byte[21];
        heat[7] = 80;
        Assert.Equal(10, controller.Calculate(heat, 3, 2, 0));
        Assert.Equal(new byte[] { 19, 19, 19, 9, 9, 9 }, heat[..6]);
    }

    [Fact]
    public void HeatStopsWhenEveryVisiblePixelMeetsTheNativeThreshold()
    {
        var controller = new Burn(() => throw new InvalidOperationException("Density has no sparks."), new Host());
        var heat = Enumerable.Repeat((byte)255, 28).ToArray();
        Assert.Equal(-1, controller.Calculate(heat, 4, 2, 0));
        Assert.All(heat[..8], value => Assert.True(value >= 126));
    }

    [Fact]
    public void BurnAttachesAndUpdatesItsMaskThenReleasesItBeforeTheFrameTextures()
    {
        var host = new Host();
        var controller = new Burn(() => 0, host);
        Assert.Null(controller.CreateEffect(0));
        Assert.Null(controller.CreateEffect(4));
        Assert.IsType<Wipe.Melt>(controller.CreateEffect(1));
        Assert.IsType<Wipe.Crossfade>(controller.CreateEffect(3));
        Wipe.Perform(host, () => new Texture("old", host.Events), () => new Texture("new", host.Events),
            () => controller.CreateEffect(2));

        Assert.Equal(new[] { "create mask", "clear layers", "add layer", "clock" }, host.Events.Skip(3).Take(4));
        Assert.Equal(33, host.Events.Count(e => e == "write pixels"));
        Assert.Equal(66, host.Layers.Count);
        Assert.False(host.Layers[0].Burn);
        Assert.True(host.Layers[1].Burn);
        host.Created!.CheckSize();
        Assert.All(host.Created.Pixels, argb => Assert.Equal(0x00ffffffu, argb & 0x00ffffffu));
        Assert.Equal(new[] { "dispose mask", "dispose old", "dispose new", "freeze False", "pause False 1", "reset clock" },
            host.Events.TakeLast(6));
    }
}
