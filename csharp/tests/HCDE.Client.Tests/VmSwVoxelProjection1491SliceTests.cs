using System.Numerics;
using Voxel = HCDE.Client.VmSwVoxelProjection1491Slice;
using Render = HCDE.Client.VmSwSpriteStyle1481Slice;
using Table = HCDE.Client.VmSwDynamicColormap1476Slice.Table;

namespace HCDE.Client.Tests;

public class VmSwVoxelProjection1491SliceTests
{
    private static readonly Render.Style Additive = new(Render.Operation.Add, Render.Alpha.Source,
        Render.Alpha.One, Render.Flags.InvertSource);
    private static readonly Voxel.View View = new(new(1, 2, 3), 1, 0, 0, 1, 35, 0.5, 2000, 7, 0, 80, true);
    private static readonly Voxel.Actor Actor = new(new object(), null, 2, 45, true, true, Additive, 5, 6);
    private static readonly Voxel.Voxel Model = new(new object(), 2, 5, 10, 10, 20, 30, new(1, 2, 3));
    private static readonly Voxel.Projection Input = new(new(10, 12, 15), 0.5, 1, 4,
        Voxel.WaterSide.Normal, null, null, 180, false, new(8, 9, 10, null));

    [Fact]
    public void ProjectionKeepsPortalAndVoxelGeometryAndQueuesMeasuredBounds()
    {
        var host = new RecordingHost();
        Voxel.Project(host, View, Actor, Model, Input);
        var probe = Assert.Single(host.Requests);
        var sprite = Assert.Single(host.Sprites);
        Assert.True(probe.FindExtents);
        Assert.Equal((0, 80), (probe.Sprite.X1, probe.Sprite.X2));
        Assert.Equal((7, 12, 40), (sprite.PortalId, sprite.X1, sprite.X2));
        Assert.Equal(new Vector3(11, 14, 16), sprite.Position);
        Assert.Equal((9f, 5f, 23f), (sprite.Depth, sprite.Bottom, sprite.Top));
        Assert.Equal(15, sprite.Angle);
        Assert.True(sprite.Mirror);
        Assert.Equal((65536, 131072), (sprite.XScale, probe.YScale));
        Assert.Equal(0x14, sprite.RenderFlags);
        Assert.Equal(0.5f, sprite.Alpha);
        Assert.True(host.Lighting!.Invert);
        Assert.True(host.Lighting.Fullbright);
        Assert.Equal(0u, host.Lighting.Colormap.Fade);
    }

    [Fact]
    public void ProjectionRejectsAboveCeilingVoxelAndEmptyMeasuredBounds()
    {
        var host = new RecordingHost { Bounds = (12, 12) };
        var sector = new Voxel.HeightSector(new(0, 0, 0), new(0, 0, 24), false);
        Voxel.Project(host, View, Actor with { HeightSector = sector }, Model,
            Input with { WaterSide = Voxel.WaterSide.AboveCeiling });
        Assert.Empty(host.Requests);

        Voxel.Project(host, View, Actor, Model, Input);
        Assert.Single(host.Requests);
        Assert.Empty(host.Sprites);
    }

    [Fact]
    public void DrawUsesStoredStyleAndClipBoundsAndSkipsInvisibleSprite()
    {
        var host = new RecordingHost();
        Voxel.Project(host, View, Actor, Model, Input);
        var sprite = Assert.Single(host.Sprites);
        host.Requests.Clear();
        ReadOnlyMemory<short> top = new short[] { 1, 2 };
        ReadOnlyMemory<short> bottom = new short[] { 8, 9 };
        Voxel.RenderVoxel(host, sprite, top, bottom, -2, 10);
        var draw = Assert.Single(host.Requests);
        Assert.False(draw.FindExtents);
        Assert.Same(sprite, draw.Sprite);
        Assert.Equal((top, bottom, -2, 10), (draw.ClipTop!.Value, draw.ClipBottom!.Value, draw.MinZ, draw.MaxZ));
        host.Visible = false;
        Voxel.RenderVoxel(host, sprite, top, bottom, -2, 10);
        Assert.Single(host.Requests);
    }

    private sealed class RecordingHost : Voxel.Host
    {
        public Render.Style AdditiveStyle => Additive;
        public bool Visible { get; set; } = true;
        public (int, int) Bounds { get; init; } = (12, 40);
        public List<Voxel.DrawRequest> Requests { get; } = [];
        public List<Voxel.Sprite> Sprites { get; } = [];
        public Voxel.Lighting? Lighting { get; private set; }
        public double InterpolatedAlpha(Voxel.Actor actor, double fraction) => fraction;
        public Table GetSpecialLights(uint color, uint fade, int desaturation) => new(color, fade, desaturation, null);
        public Render.Light SetColormap(Voxel.Lighting lighting)
        {
            Lighting = lighting;
            return new(lighting.Colormap.Maps, 1);
        }
        public bool SetStyle(Render.Style style, float alpha, int translation, uint fill, Render.Light light) => Visible;
        public (int X1, int X2) DrawVoxel(Voxel.DrawRequest request)
        {
            Requests.Add(request);
            return Bounds;
        }
        public void Push(Voxel.Sprite sprite) => Sprites.Add(sprite);
    }
}
