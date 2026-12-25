using System.Numerics;
using HCDE.Playsim;
using static HCDE.Client.VmHardwareWeaponGeometry1544Slice;
using Bob = HCDE.Client.VmHardwareWeaponBob1542Slice;
using Vertex = HCDE.Client.VmHwFlat1470Slice.Vertex;

namespace HCDE.Client.Tests;

public class VmHardwareWeaponGeometry1544SliceTests
{
    private const int Center = VmSwPlayerSprites1489Slice.TargetCenterLayer;
    private static readonly Viewport View = new(320, 200, 0, 0, 320, 200, 4f / 3, 11);
    private static readonly Vector2 Offset = new(160, 100);

    [Fact]
    public void MirroredFrameAndFlipCancelUvReversalAndFlipCoordinateCorrection()
    {
        var host = new Host { Mirror = true, YAdjust = 2 };
        var layer = MakeLayer(spriteFlags: Bob.LayerFlags.Mirror) with
        {
            Flags = GeometryFlags.Flip,
            Coordinates = [new(2, 3), default, default, default]
        };
        Assert.Equal(new Quad(host.Texture!, 17), GetWeaponRect(host, layer, View, Offset, 1));
        Assert.True(host.Fullscreen);
        Assert.Equal(new Vertex(new(138, 105, 0), new(0.1f, 0.2f)), host.Vertices[0]);
        Assert.Equal(new Vertex(new(160, 113, 0), new(0.9f, 0.8f)), host.Vertices[3]);
    }

    [Fact]
    public void RotationStoresCurrentCornersBeforePassingInterpolatedVerticesToHost()
    {
        var host = new Host();
        var layer = MakeLayer(firstTic: true);
        GetWeaponRect(host, layer, View, Offset, 1);
        Bob.BobWeapon2D(default, layer.Sprite, 1);
        GetWeaponRect(host, layer with { RotationDegrees = 90, Flags = GeometryFlags.Interpolate }, View, Offset, 0.5);
        Assert.InRange(layer.Sprite.Vertices[2].X, 159.999f, 160.001f);
        Assert.InRange(layer.Sprite.Vertices[2].Y, 79.999f, 80.001f);
        Assert.InRange(host.Vertices[2].Position.X, 169.999f, 170.001f);
        Assert.InRange(host.Vertices[2].Position.Y, 89.999f, 90.001f);
    }

    [Fact]
    public void DegenerateScaleUpdatesCurrentCornersWithoutAllocatingVertices()
    {
        var host = new Host();
        var layer = MakeLayer() with { Scale = (0, 1) };
        Assert.Null(GetWeaponRect(host, layer, View, Offset, 1));
        Assert.Empty(host.Vertices);
        Assert.Equal(new Vector2(160, 111), layer.Sprite.Vertices[3]);
        host.Texture = null;
        Assert.Null(GetWeaponRect(host, layer, View, Offset, 1));
    }

    [Fact]
    public void TargeterSkipsCenterWithCrosshairAndSubmitsOnlyValidVisibleLayers()
    {
        var owner = new object();
        var state = new TargeterState(owner, true, true, true, false, true, 100, true);
        var left = MakeLayer(Center + 1);
        var host = new Host { Layers = [MakeLayer(Center), left, MakeLayer(Center + 2, hasState: false)] };
        PrepareTargeterSprites(host, state with { CameraHealth = 0 }, View, 0.5);
        Assert.Empty(host.Hud);
        PrepareTargeterSprites(host, state, View, 0.5);
        HudSprite item = Assert.Single(host.Hud);
        Assert.Same(owner, item.Owner);
        Assert.Same(left.Sprite, item.Weapon);
        Assert.Equal(255, item.LightLevel);
        Assert.Equal(0xffffffffu, item.ObjectColor);
        Assert.Equal(ActorRenderStyle.Normal, item.Style);
        Assert.Equal(-1, item.OverrideShader);
        Assert.Equal(0.5, host.AdjustedFraction);
    }

    private static Layer MakeLayer(int id = 1, bool hasState = true, bool firstTic = false, Bob.LayerFlags spriteFlags = 0) =>
        new(new Bob.Layer { Id = id, StateFullbright = hasState ? false : null, X = 160, Y = 100, FirstTic = firstTic, Flags = spriteFlags },
            (1, 1.2), (1, 1), (0, 0), 0, Alignment.Start, Alignment.Start, new Vector2[4], 0);

    private sealed class Host : ITargeterHost
    {
        public bool Mirror { get; init; }
        public float YAdjust { get; init; }
        public bool Fullscreen { get; private set; }
        public double AdjustedFraction { get; private set; }
        public Layer[] Layers { get; init; } = [];
        public Vertex[] Vertices { get; private set; } = [];
        public List<HudSprite> Hud { get; } = [];
        public Texture? Texture { get; set; } = new(5, true, 0, 0, 20, 10, 0.1f, 0.9f, 0.2f, 0.8f);
        public (int TextureId, bool Mirror)? FindSpriteFrame(int sprite, int frame) => (5, Mirror);
        public Texture? FindTexture(int textureId) => Texture;
        public float GetYAdjust(Bob.Layer layer, bool fullscreen)
        {
            Fullscreen = fullscreen;
            return YAdjust;
        }
        public int UploadVertices(ReadOnlySpan<Vertex> vertices)
        {
            Vertices = vertices.ToArray();
            return 17;
        }
        public IEnumerable<Layer> LayersFromTargetCenter() => Layers;
        public double ModifyLayerFraction(Bob.Layer layer, double fraction)
        {
            AdjustedFraction = fraction;
            return fraction + 0.25;
        }
        public void AddHudSprite(HudSprite sprite) => Hud.Add(sprite);
    }
}
