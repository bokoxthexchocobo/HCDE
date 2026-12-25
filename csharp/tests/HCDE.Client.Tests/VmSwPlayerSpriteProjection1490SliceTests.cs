using Dispatch = HCDE.Client.VmSwPlayerSprites1489Slice;
using Projection = HCDE.Client.VmSwPlayerSpriteProjection1490Slice;
using Render = HCDE.Client.VmSwSpriteStyle1481Slice;
using Table = HCDE.Client.VmSwDynamicColormap1476Slice.Table;
using Texture = HCDE.Client.VmSwTexture1479Slice;

namespace HCDE.Client.Tests;

public class VmSwPlayerSpriteProjection1490SliceTests
{
    private static readonly Render.Style Normal = new(Render.Operation.Add, Render.Alpha.One,
        Render.Alpha.Zero, Render.Flags.None);
    private static readonly Projection.View View = new(320, 200, 320, 200, 160, 160, 320, 200, 1,
        false, true, false, true);

    [Fact]
    public void QueuedSpriteKeepsUnclippedOriginAndUsesInterpolatedLighting()
    {
        var host = new RecordingHost();
        var layer = new Projection.Layer(2, 0, 0, -8, 10, 1, 1,
            Projection.Flags.AddBob | Projection.Flags.AddWeapon | Projection.Flags.PlayerTranslated,
            1, false) { FirstTic = true };
        Draw(host, View, layer);

        Assert.False(layer.FirstTic);
        Assert.Equal(-8, layer.OldX);
        Assert.Equal(10, layer.OldY);
        var draw = Assert.Single(host.Accelerated);
        Assert.Equal(-5, draw.X);
        Assert.Equal(66.625, draw.TextureMid);
        Assert.Equal(65536, draw.ScaleX);
        Assert.Equal(0.625f, draw.ScaleY);
        Assert.Equal(7, draw.Translation);
        Assert.True(draw.Flip);
        Assert.Equal(0.5f, draw.Alpha);
        Assert.Equal(0x3f112233u, draw.Overlay);
        Assert.Equal(255, draw.Desaturate);
        Assert.True(host.Request!.Fullbright);
        Assert.Empty(host.Software);
    }

    [Fact]
    public void InvertedInventoryForcesSoftwareAndHonorsForcedStyleAndAlpha()
    {
        var host = new RecordingHost { Inventory = new(0.1f, default(Render.Style), true) };
        var layer = new Projection.Layer(2, 0, 0, -5, 10, 1, 1,
            Projection.Flags.ForceAlpha | Projection.Flags.ForceStyle, 6, true) { FirstTic = true };
        Draw(host, View, layer, foggy: true);

        Assert.False(host.Request!.Fullbright);
        Assert.Empty(host.Accelerated);
        var draw = Assert.Single(host.Software);
        Assert.Equal((0, 15), (draw.X1, draw.X2));
        Assert.Equal(6, draw.Translation);
        Assert.True(draw.FlipY);
        Assert.Equal(0.5f, draw.Alpha);
        Assert.Equal(Normal, draw.Style);
        Assert.Equal(host.InverseLight.Maps, draw.Light.BaseColormap);
        Assert.Equal(0, draw.Light.ColormapNumber);
    }

    [Fact]
    public void InvalidFrameLeavesFirstTicIntactAndDoesNotDraw()
    {
        var host = new RecordingHost();
        var layer = new Projection.Layer(2, 0, 1, 0, 0, 1, 1, Projection.Flags.None, 0, false)
            { FirstTic = true };
        Draw(host, View, layer);

        Assert.True(layer.FirstTic);
        Assert.Equal((0, (int?)1), host.Invalid);
        Assert.Null(host.Request);
        Assert.Empty(host.Accelerated);
        Assert.Empty(host.Software);
    }

    private static void Draw(RecordingHost host, Projection.View view, Projection.Layer layer, bool foggy = false)
        => Projection.RenderSprite(host, view, layer, new(Normal, 7, true), 1, 0, 2, 0, 0.5, 64,
            host.NormalLight, foggy);

    private sealed class RecordingHost : Projection.Host
    {
        private readonly Texture _pixels = new(new VmSwMaskedSprite1482SliceTests.Pixels(20, 4));
        public IReadOnlyList<IReadOnlyList<Projection.Frame>> Sprites { get; } = [[new(9, true)]];
        public Projection.InventoryStyle? Inventory { get; init; }
        public bool HasInventory => Inventory is not null;
        public bool HasBoomColormaps => false;
        public Table NormalLight { get; } = new(0xffabcdef, 0xff112233, 300, null);
        public Table InverseLight { get; } = new(0, 0, 0, new byte[] { 255 });
        public object? ShaderColormap => null;
        public (int Sprite, int? Frame)? Invalid { get; private set; }
        public Projection.LightRequest? Request { get; private set; }
        public List<Dispatch.AcceleratedSprite> Accelerated { get; } = [];
        public List<Dispatch.SoftwareSprite> Software { get; } = [];
        public void ReportInvalidSprite(int sprite, int? frame) => Invalid = (sprite, frame);
        public Projection.Texture? GetTexture(int id)
            => id == 9 ? new(_pixels, new(_pixels, 4, false), 0, 20, 20, 4, 1, 1, 3, true, false) : null;
        public double InterpolatedAlpha(Projection.Owner owner, double fraction) => fraction;
        public double GetYAdjust(Projection.Layer layer, bool fullscreen) => fullscreen ? 4 : 0;
        public double AspectOffset(double ratio) => 2;
        public (Render.Style Style, float Alpha) ResolveStyle(Projection.Layer layer, Render.Style style, double alpha)
            => (style, (float)alpha);
        public bool IsVisible(Render.Style style, float alpha) => true;
        public Render.Style CheckFuzz(Render.Style style) => style;
        public Projection.Light SetColormap(Projection.LightRequest request)
        {
            Request = request;
            return new(request.Base, 8);
        }
        public Projection.InventoryStyle AlterWeaponSprite(float alpha)
            => Inventory ?? throw new InvalidOperationException("Inventory was not configured.");
        public object? GetSpecialColormap(Table table) => null;
        public void Enqueue(Dispatch.AcceleratedSprite sprite) => Accelerated.Add(sprite);
        public void DrawSoftware(Dispatch.SoftwareSprite sprite) => Software.Add(sprite);
    }
}
