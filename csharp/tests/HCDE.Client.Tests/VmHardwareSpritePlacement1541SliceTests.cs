using HCDE.Playsim;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Flat = HCDE.Client.VmHwFlat1470Slice;
using List = HCDE.Client.VmHardwareDrawList1529Slice;
using Placement = HCDE.Client.VmHardwareSpritePlacement1541Slice;
using Render = HCDE.Client.VmHardwareSpriteRender1539Slice;
using Vertices = HCDE.Client.VmHardwareSpriteVertices1540Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;

namespace HCDE.Client.Tests;

public class VmHardwareSpritePlacement1541SliceTests
{
    private static readonly Colormap Fog = new(0xffffff, 0x112233, 0, 0, 4);
    private static readonly Fake.Sector Geometry = MakeGeometry();
    private static readonly Vertices.Options QuadOptions = new(1, 270, 0);
    private static readonly Placement.ParticleSettings Settings = new(QuadOptions, 0, false, false, false, 0, 8, 9, 120, 2);

    [Fact]
    public void LightBandSplitPreservesFogAndInterpolatesSuccessiveUVs()
    {
        var host = new Recorder();
        var placement = new Placement(new(host), host);
        var info = CreateInfo();
        var item = new List.Sprite(default, new(2, 0), 12, 2, 0, 1, false);
        var sprite = new Render.Sprite
        {
            Actor = new(new(), Render.SpriteType.Face, null), Colormap = Fog, ThingColor = 0xff80ff80
        };
        var submission = new Vertices.Submission(sprite, new(default, default, 0, 0, 0), QuadOptions);
        var sector = new Placement.Sector(Geometry, 120,
            [Band(12, 200, 0xff8040), Band(7, 100, 0x4080ff)]);
        var remainder = placement.SplitSprite(info, item, submission, sector, default, false, 0, false);
        var list = info.DrawLists[(int)Draw.DrawListKind.Translucent].Items;
        Assert.Equal(2, list.Count);
        var high = Assert.IsType<List.Sprite>(list[0]);
        var low = Assert.IsType<List.Sprite>(list[1]);
        Assert.Equal((12f, 7f, 0f, .5f), (high.Z1, high.Z2, high.VTop, high.VBottom));
        Assert.Equal((7f, 2f, .5f, 1f), (low.Z1, low.Z2, low.VTop, low.VBottom));
        var highRender = Assert.IsType<Vertices.Submission>(high.RenderData).Sprite;
        Assert.Equal(200, highRender.LightLevel);
        Assert.Equal(0x7f7f20u, highRender.Colormap.Light);
        Assert.Equal(Fog.Fade, highRender.Colormap.Fade);
        Assert.Equal((2f, 1f), (remainder.Z1, remainder.VTop));
    }

    [Fact]
    public void SpriteClippingUsesThreeDFloorAndAllowsLargerCorrectionOnlyForLivingGroundMonster()
    {
        var item = new List.Sprite(default, default, 2, -8, 0, 1, false);
        var volume = new Placement.ClipVolume(new(new(0, 0, 1), -6), new(new(0, 0, -1), 10), false);
        var actor = new Placement.ClipActor(default, Geometry, [volume], 6, 10, Monster: true);
        var settings = new Placement.ClipSettings(2, 10, 1.8f);
        var moved = Placement.PerformSpriteClipAdjustment(item, actor, default, 10, settings);
        Assert.Equal((15f, 5f), (moved.Z1, moved.Z2));
        var corpse = Placement.PerformSpriteClipAdjustment(item, actor with { Corpse = true }, default, 10, settings);
        Assert.Same(item.RenderData, corpse.RenderData);
        Assert.Equal((2f, -8f), (corpse.Z1, corpse.Z2));
        var bob = Placement.PerformSpriteClipAdjustment(item, actor with { FloatBob = true }, default, 10, settings);
        Assert.Same(item, bob);
    }

    [Fact]
    public void SmartClippingAdjustsCeilingWhenFloorIsClear()
    {
        var item = new List.Sprite(default, default, 24, 14, 0, 1, false);
        var actor = new Placement.ClipActor(default, Geometry, [], 0, 20);
        var result = Placement.PerformSpriteClipAdjustment(item, actor, default, 10, new(3, 10, 1.8f));
        Assert.Equal((22.5f, 12.5f), (result.Z1, result.Z2));
    }

    [Fact]
    public void AnimatedParticleUsesFrozenFractionAndPreparesLitSmoothQuad()
    {
        var host = new Recorder();
        var placement = new Placement(new(host), host);
        var particle = new Placement.Particle(new(new(), null), new(2, 3, 6), new(8, 9, 10), .8f, 7,
            default, 0x445566, 17, Placement.ParticleTraits.LocalAnimation | Placement.ParticleTraits.AllowShaders,
            Vertices.ParticleFlags.Roll, 20, 8, AnimationValid: true);
        var sector = new Placement.Sector(Geometry, 120, [Band(12, 210, 0x887766)]);
        var info = CreateInfo();
        var item = placement.ProcessParticle(info, particle, sector, null, Settings with { Frozen = true })!;
        Assert.Equal(120, host.AnimatedAt);
        Assert.Equal((40, false), Assert.Single(host.TextureRequests));
        Assert.Equal(new System.Numerics.Vector2(2, 3), item.Center);
        Assert.Equal((3.5f, 8.5f), (item.Z1, item.Z2));
        Assert.Equal(4f, item.Depth);
        var data = Assert.IsType<Vertices.Submission>(item.RenderData);
        Assert.Equal(210, data.Sprite.LightLevel);
        Assert.Equal(0x887766u, data.Sprite.Colormap.Light);
        Assert.Equal(0xff445566u, data.Sprite.ThingColor);
        Assert.Equal(-1, data.Sprite.OverrideShader);
        Assert.Equal(40, data.Sprite.Texture!.Id);
        Assert.Equal(20, data.Geometry.Roll);
        Assert.True(data.Sprite.NoAlphaTest);
        Assert.Same(item, Assert.Single(info.DrawLists[(int)Draw.DrawListKind.Translucent].Items));
        Assert.Equal(1, placement.RenderedSprites);
    }

    [Fact]
    public void FullbrightUntexturedParticleUsesUpdatedPositionAndRetainsFog()
    {
        var host = new Recorder();
        var placement = new Placement(new(host), host);
        var particle = new Placement.Particle(new(new(), null), new(2, 3, 6), new(8, 0, 0), 1, 7,
            default, 0x445566, Traits: Placement.ParticleTraits.Fullbright | Placement.ParticleTraits.IgnoreTimeFreeze);
        var sector = new Placement.Sector(Geometry, 120, []);
        var item = placement.ProcessParticle(CreateInfo(), particle, sector, null, Settings with { Frozen = true })!;
        var data = Assert.IsType<Vertices.Submission>(item.RenderData);
        Assert.Equal(6f, data.Geometry.Position.X);
        Assert.Equal(255, data.Sprite.LightLevel);
        Assert.Equal(Fog.Fade, data.Sprite.Colormap.Fade);
        Assert.Null(data.Sprite.Lights);
        Assert.Null(data.Sprite.Texture);
        Assert.False(data.Sprite.NoAlphaTest);
        Assert.Empty(host.TextureRequests);
    }

    [Fact]
    public void VisualThinkerAdjustmentRunsOnlyForValidNonparticleVisuals()
    {
        var host = new Recorder();
        var placement = new Placement(new(host), host);
        var info = CreateInfo();
        var particle = new Placement.Particle(new(new(), null), default, default, 1, 6, default, 0xffffff);
        var visual = new Placement.Visual(new(), true, false, 73, 7);
        var sector = new Placement.Sector(Geometry, 120, []);
        Assert.Null(placement.ProcessParticle(info, particle with { Alpha = 0 }, sector, visual, Settings));
        Assert.Null(placement.ProcessParticle(info, particle, sector, visual with { ValidTexture = false }, Settings));
        var item = placement.ProcessParticle(info, particle, sector, visual, Settings)!;
        var data = Assert.IsType<Vertices.Submission>(item.RenderData);
        Assert.Equal(73, data.Sprite.LightLevel);
        Assert.Equal(1, host.Adjusted);
        Assert.True(data.Sprite.NoAlphaTest);
        Assert.Equal(1, placement.RenderedSprites);
    }

    private static Draw.DrawInfo CreateInfo() => new()
    {
        Viewpoint = new(new(default, default, 0, 0, 1, 0, 1, 0), default, false) { TicFraction = .5 }
    };

    private static Fake.Sector MakeGeometry()
    {
        var source = VmHardwareSubsector1523SliceTests.CreateSub().Sector!.Geometry;
        return source with
        {
            Colormap = Fog,
            Floor = source.Floor with { Plane = new(new(0, 0, 1), 0) },
            Ceiling = source.Ceiling with { Plane = new(new(0, 0, -1), 20) }
        };
    }

    private static Render.LightBand Band(float height, int level, uint color)
        => new(new(new(0, 0, -1), height), new(level, new(color, 0xaabbcc, 0, 0, 0), false), true);

    private sealed class Recorder : Placement.Host, Vertices.Host
    {
        public bool LightSprites => true;
        public bool HasDynamicLights => true;
        public bool PersistentBuffers => true;
        public int Adjusted { get; private set; }
        public double? AnimatedAt { get; private set; }
        public List<(int, bool)> TextureRequests { get; } = [];
        public int UploadModelLights(Render.Actor actor) => throw new InvalidOperationException("No model was submitted.");
        public int AllocateVertices(ReadOnlySpan<Flat.Vertex> vertices) => throw new InvalidOperationException("Buffers are persistent.");
        public Render.Texture? FindTexture(int id, bool allowReplacement)
        {
            TextureRequests.Add((id, allowReplacement));
            return new(id, true, false);
        }
        public int? AnimateParticleTexture(Placement.Particle particle, double time) { AnimatedAt = time; return 40; }
        public double ModifyParticleFraction(Placement.Particle particle, double fraction) => fraction;
        public Placement.PreparedParticle AdjustVisualThinker(Draw.DrawInfo info, Placement.Visual visual,
            Placement.Sector sector, Placement.PreparedParticle initial)
        {
            Adjusted++;
            return initial with { Item = initial.Item with { Z1 = 4 } };
        }
    }
}
