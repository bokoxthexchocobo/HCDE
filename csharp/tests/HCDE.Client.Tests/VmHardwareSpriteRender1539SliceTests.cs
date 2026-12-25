using System.Numerics;
using HCDE.Playsim;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Flat = HCDE.Client.VmHwFlat1471Slice;
using Render = HCDE.Client.VmHardwareSpriteRender1539Slice;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;

namespace HCDE.Client.Tests;

public class VmHardwareSpriteRender1539SliceTests
{
    private static readonly ActorRenderStyle Add = new(ActorBlendOperation.Add, ActorAlphaFactor.Source, ActorAlphaFactor.One);
    private static readonly ActorRenderStyle Subtract = Add with { Operation = ActorBlendOperation.ReverseSubtract };
    private static readonly Colormap ColoredFog = new(0xffffff, 0x123456, 3, 0, 0);

    [Fact]
    public void FullbrightAdditiveActorUsesColorAddAndRestoresTransientState()
    {
        var host = new Recorder();
        var actor = new Render.Actor(new(), Render.SpriteType.Face, new(0x404040, 0x123456));
        var sprite = new Render.Sprite
        {
            Style = Add, Actor = actor, Texture = new(8, false, true), Fullbright = true,
            ThingColor = 0xff884422, VertexIndex = 9, Colormap = ColoredFog
        };
        new Render(host).DrawSprite(CreateInfo(), sprite, translucent: true);
        Assert.Equal(ActorAlphaFactor.SourceColor, sprite.Style.Source);
        Assert.Equal(new[] { sprite.Style, ActorRenderStyle.Translucent }, host.Styles);
        Assert.Equal((8, true, true), Assert.Single(host.Materials));
        Assert.Equal(new[] { 0xff884422u, 0xffffffffu }, host.ObjectColors);
        Assert.Equal(new[] { 0xff123456u, 0u }, host.AddColors);
        Assert.Equal((Render.AlphaTest.GreaterOrEqual, .5f), Assert.Single(host.AlphaTests));
        Assert.True(Assert.Single(host.Fog).Additive);
        Assert.Equal(9, Assert.Single(host.Strips));
    }

    [Fact]
    public void ShadowUsesFogAttenuationAndDiscardsSectorLightBands()
    {
        var host = new Recorder();
        var sprite = new Render.Sprite
        {
            Style = Add with { Operation = ActorBlendOperation.Shadow }, LightLevel = 90, Colormap = ColoredFog,
            Position = new(3, 4, 0), Lights = [new(default, new(20, ColoredFog, false), true)], VertexIndex = 5
        };
        new Render(host).DrawSprite(CreateInfo(), sprite, translucent: true);
        var color = Assert.Single(host.Colors);
        Assert.Equal(.44f * (.05f + MathF.Exp(-20 * 5 / 62500f)), color.W, 5);
        Assert.Null(sprite.Lights);
        Assert.Empty(host.Lighting);
        Assert.Empty(host.Splits);
        Assert.Equal(new[] { false, true }, host.Brightmaps);
        Assert.True(Assert.Single(host.Fog).Additive);
    }

    [Fact]
    public void ColoredFogOnSubtractiveQuadDrawsSeparateLayerAndClosesSplitState()
    {
        var host = new Recorder { PersistentBuffers = true };
        var sprite = new Render.Sprite
        {
            Style = Subtract, Texture = new(4, true, false), Colormap = ColoredFog, FogLevel = 80,
            LightLevel = 100, TopClip = 20, BottomClip = 2, PolygonOffset = true,
            Actor = new(new(), Render.SpriteType.Flat, null)
        };
        new Render(host).DrawSprite(CreateInfo(fullbright: true), sprite, translucent: true);
        Assert.Equal(new[] { 13, 13 }, host.Strips);
        Assert.Equal(new[] { Render.TextureMode.FogLayer, Render.TextureMode.Normal, Render.TextureMode.Normal }, host.TextureModes);
        Assert.Equal(1, host.FogClears);
        Assert.False(Assert.Single(host.Fog).Fullbright);
        Assert.Equal(new[] { true, false }, host.SplitState);
        Assert.Equal((new Vector4(0, 0, 1, 20), new Vector4(0, 0, 1, 2)), Assert.Single(host.Splits));
        Assert.Equal(1, host.BiasSets);
        Assert.Equal(1, host.BiasClears);
        Assert.Equal((4, false, false), Assert.Single(host.Materials));
    }

    [Fact]
    public void LightBandsSetSplitPlanesAndApplyCasterLightGlowAndDecolorization()
    {
        var host = new Recorder { NoColoredSpriteLighting = true };
        var sprite = new Render.Sprite
        {
            Style = ActorRenderStyle.Translucent, NoAlphaTest = true, VertexIndex = 7, LightLevel = 90,
            Actor = new(new(), Render.SpriteType.Face, new(0xff804020, 0x010203)), ThingColor = 0xff804020,
            Colormap = ColoredFog, TopClip = 30, BottomClip = 0,
            Lights =
            [
                new(new(new(0, 0, -1), 30), new(100, new(0xff0000, 0x0f0f0f, 0, 0, 5), true), true),
                new(new(new(0, 0, -1), 10), new(25, new(0x0000ff, 0x888888, 0, 0, 2), true), false)
            ]
        };
        new Render(host).DrawSprite(CreateInfo(), sprite, translucent: true);
        Assert.Equal((Render.AlphaTest.GreaterOrEqual, 0f), Assert.Single(host.AlphaTests));
        Assert.Equal(new[] { 90, 101, 91 }, host.Lighting.Select(value => value.Level));
        Assert.Equal(0x8d8d8du, host.Lighting[1].Map.Light);
        Assert.Equal(0x0f0f0fu, host.Lighting[1].Map.Fade);
        Assert.Equal(0x123456u, host.Lighting[2].Map.Fade);
        Assert.Equal((new Vector4(0, 0, 1, 30), new Vector4(0, 0, 1, 10)), host.Splits[0]);
        Assert.Equal((new Vector4(0, 0, 1, 10), new Vector4(0, 0, 1, 0)), host.Splits[1]);
        Assert.Equal(0xff401004u, host.ObjectColors[0]);
        Assert.Equal(new[] { 7, 7 }, host.Strips);
        Assert.Equal(new[] { new Vector3(.1f, .2f, .3f), Vector3.Zero }, host.DynamicLights);
    }

    [Fact]
    public void SubtractiveModelUsesFuzzProbeAndAdjustedAnimationFraction()
    {
        var host = new Recorder { HasLightProbes = true };
        var frame = new object();
        var sprite = new Render.Sprite
        {
            Style = Subtract, ModelFrame = frame, Colormap = ColoredFog, DynamicLightIndex = 3,
            Actor = new(new(), Render.SpriteType.Face, null, DecoupledAnimation: true)
        };
        new Render(host).DrawSprite(CreateInfo(), sprite, translucent: true);
        Assert.Equal(ActorBlendOperation.Fuzz, sprite.Style.Operation);
        Assert.Equal(new[] { new Vector3(.3f, .4f, .5f), Vector3.Zero }, host.DynamicLights);
        Assert.Equal(.25, Assert.Single(host.Animated));
        Assert.Equal((frame, .5), Assert.Single(host.Models));
        Assert.Equal(1, host.BufferBinds);
        Assert.Empty(host.Strips);
        Assert.Equal(0, host.FogClears);
    }

    private static Draw.DrawInfo CreateInfo(bool fullbright = false) => new()
    {
        Viewpoint = new(new(default, default, 0, 0, 1, 0, 1, 0), default, false) { TicFraction = .25 },
        FullbrightFlags = fullbright ? 1 : 0
    };

    internal sealed class Recorder : Render.Host
    {
        public bool UseColorBlending => true;
        public bool HasDynamicLights => true;
        public bool LightSprites => true;
        public bool LightParticles => true;
        public bool NoColoredSpriteLighting { get; init; }
        public bool PersistentBuffers { get; init; }
        public bool HasLightProbes { get; init; }
        public int RelativeLight => 3;
        public int LightLevelOffset => 0;
        public float SpriteMaskThreshold => .5f;
        public List<ActorRenderStyle> Styles { get; } = [];
        public List<Render.TextureMode> TextureModes { get; } = [];
        public List<(Render.AlphaTest, float)> AlphaTests { get; } = [];
        public List<bool> Brightmaps { get; } = [];
        public List<Vector4> Colors { get; } = [];
        public List<uint> ObjectColors { get; } = [];
        public List<uint> AddColors { get; } = [];
        public List<Vector3> DynamicLights { get; } = [];
        public List<(int Level, Colormap Map)> Lighting { get; } = [];
        public List<(bool Fullbright, bool Additive)> Fog { get; } = [];
        public List<(int, bool, bool)> Materials { get; } = [];
        public List<bool> SplitState { get; } = [];
        public List<(Vector4, Vector4)> Splits { get; } = [];
        public List<int> Strips { get; } = [];
        public List<double> Animated { get; } = [];
        public List<(object, double)> Models { get; } = [];
        public int FogClears { get; private set; }
        public int BiasSets { get; private set; }
        public int BiasClears { get; private set; }
        public int BufferBinds { get; private set; }
        public void EnableBrightmap(bool enabled) => Brightmaps.Add(enabled);
        public void SetRenderStyle(ActorRenderStyle style) => Styles.Add(style);
        public void SetTextureMode(ActorRenderStyle style) { }
        public void SetTextureMode(Render.TextureMode mode) => TextureModes.Add(mode);
        public void SetAlphaTest(Render.AlphaTest test, float threshold) => AlphaTests.Add((test, threshold));
        public float GetFogDensity(Draw.DrawInfo info, int lightLevel, Colormap map) => 20;
        public void SetColor(Vector4 color, byte desaturation) => Colors.Add(color);
        public void SetDynamicLight(Vector3 color) => DynamicLights.Add(color);
        public Vector3 GetDynamicSpriteLight(Render.Actor? actor, Render.Particle? particle) => new(.1f, .2f, .3f);
        public void SetObjectColor(uint color) => ObjectColors.Add(color);
        public void SetAddColor(uint color) => AddColors.Add(color);
        public void SetLightingColor(Draw.DrawInfo info, int level, int relative, bool fullbright, Colormap map, float alpha)
            => Lighting.Add((level, map));
        public void SetFog(Draw.DrawInfo info, int level, int relative, bool fullbright, Colormap map, bool additive)
            => Fog.Add((fullbright, additive));
        public void ClearFog() => FogClears++;
        public void SetMaterial(Render.Texture texture, bool expand, bool noMipmap, int translation, int shader)
            => Materials.Add((texture.Id, expand, noMipmap));
        public void EnableTexture(bool enabled) { }
        public void SetDepthBias(float factor, float units) => BiasSets++;
        public void ClearDepthBias() => BiasClears++;
        public void EnableSplit(bool enabled) => SplitState.Add(enabled);
        public void SetSplitPlanes(Vector4 top, Vector4 bottom) => Splits.Add((top, bottom));
        public int CheckSpriteGlow(Render.Actor actor, int level, double fraction) => level + 1;
        public void SetNormal(Vector3 normal) { }
        public int CreateVertices(Draw.DrawInfo info, Render.Sprite sprite) => 13;
        public void SetLightIndex(int index) { }
        public void DrawTriangleStrip(int vertexIndex, int vertexCount) => Strips.Add(vertexIndex);
        public Vector3? FindLightProbe(Render.Actor actor) => new(.3f, .4f, .5f);
        public void AnimateBones(Render.Actor actor, double fraction) => Animated.Add(fraction);
        public double ModifyObjectFraction(Render.Actor? actor, double fraction) => fraction * 2;
        public void RenderModel(Draw.DrawInfo info, Render.Sprite sprite, object frame, double fraction)
            => Models.Add((frame, fraction));
        public void BindSceneVertexBuffer() => BufferBinds++;
    }
}
