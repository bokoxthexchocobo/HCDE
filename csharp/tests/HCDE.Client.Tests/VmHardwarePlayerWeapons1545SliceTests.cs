using System.Numerics;
using HCDE.Playsim;
using static HCDE.Client.VmHardwarePlayerWeapons1545Slice;
using Area = HCDE.Client.VmHardwareFakeFlat1466Slice.Area;
using Bob = HCDE.Client.VmHardwareWeaponBob1542Slice;
using Geometry = HCDE.Client.VmHardwareWeaponGeometry1544Slice;
using Lighting = HCDE.Client.VmHardwareWeaponLighting1543Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Vertex = HCDE.Client.VmHwFlat1470Slice.Vertex;

namespace HCDE.Client.Tests;

public class VmHardwarePlayerWeapons1545SliceTests
{
    [Fact]
    public void FlatPreparationSkipsModelsAppliesLayerBobAndQueuesTargeterForDrawing()
    {
        var host = new Host();
        var engine = new VmHardwarePlayerWeapons1545Slice(host, new());
        var frame = MakeFrame();
        var queue = engine.PreparePlayerSprites(frame);
        Assert.Equal(new[] { 1, int.MaxValue - 2 }, queue.Select(s => s.Layer.Geometry.Sprite.Id));
        Assert.All(queue, item => Assert.Null(item.Model));
        Assert.Equal(new Vector3(1, 2, 3), queue[0].DynamicLight);
        Assert.Equal(Vector3.Zero, queue[1].DynamicLight);
        Assert.Contains((1, VmLighting1277.Doom), host.StyleModes);
        Assert.Equal(1, host.FlatHookCalls);
        Assert.Equal(VmLighting1277.DoomSoftware, host.LightMode);

        var draw = new DrawState();
        engine.DrawPlayerSprites(queue, frame, false, draw, 0.5f);
        Assert.Equal(new[] { 9, 11 }, draw.Translations);
        Assert.Equal(2, draw.Strips);
        Assert.Equal(0.5f, draw.AlphaThreshold);
        Assert.Equal(0xffffffffu, draw.ObjectColor);
        Assert.Equal(VmLighting1277.Doom, draw.Mode);
        Assert.Equal(VmLighting1277.DoomSoftware, host.LightMode);
    }

    [Fact]
    public void SpatialPreparationAppliesModelHooksAndDrawsOnlyTheModelPass()
    {
        var host = new Host { ModelPass = true };
        var engine = new VmHardwarePlayerWeapons1545Slice(host, new());
        var frame = MakeFrame();
        var queue = engine.PreparePlayerSprites(frame);
        Submission model = Assert.Single(queue, sprite => sprite.Model is not null);
        Assert.Equal(2, model.Layer.Geometry.Sprite.Id);
        Assert.Equal(7, model.LightIndex);
        Assert.Equal(new Vector3(4, 5, 6), model.DynamicLight);
        Assert.Equal(new Vector3(2, 0, 0), model.Transform.Translation);
        Assert.Equal(new Vector3(3, 0, 0), model.Transform.Pivot);

        var draw = new DrawState();
        engine.DrawPlayerSprites(queue, frame, true, draw, 0.6f);
        Assert.Equal(0, draw.Strips);
        Assert.Equal(1, draw.RestoredBuffers);
        Assert.Equal(new Vector3(41, -17, 0), Assert.Single(draw.ModelRotations));
        Assert.Equal(VmLighting1277.DoomSoftware, draw.Mode);
        Assert.Equal(-1, draw.LightIndex);
    }

    [Fact]
    public void VisibilityAndOwnerLightingFlagsGatePreparation()
    {
        var host = new Host { ModelPass = true };
        var frame = MakeFrame();
        var engine = new VmHardwarePlayerWeapons1545Slice(host, new());
        Assert.Empty(engine.PreparePlayerSprites(frame with { Targeter = frame.Targeter with { ChaseCamera = true } }));
        Assert.Empty(host.StyleModes);
        var model = Assert.Single(engine.PreparePlayerSprites(frame with { NoDynamicOwnerLighting = true }), s => s.Model is not null);
        Assert.Equal(-1, model.LightIndex);
        Assert.Equal(Vector3.Zero, model.DynamicLight);
    }

    private static Frame MakeFrame() =>
        new(new Geometry.TargeterState(new object(), true, true, true, false, false, 100, false),
            new Geometry.Viewport(320, 200, 0, 0, 320, 200, 4f / 3, 11),
            new Lighting.Sector(150, new(0xffffff, 0, 0, 0, 0), new(new Point(0, 0, 1), 0), false, [], 0xffffff),
            new Lighting.Owner(ActorRenderStyle.Normal, 0), default, default, Area.Normal, 0.5, default, false,
            true, true, false, 9, 0x112233);

    private static Layer MakeLayer(int id) =>
        new(new Geometry.Layer(new Bob.Layer
        {
            Id = id, StateFullbright = false, Caller = new object(), X = 160, Y = 100, FirstTic = true,
            Flags = Bob.LayerFlags.AddBob
        }, (1, 1.2), (1, 1), (0, 0), 0, default, default, new Vector2[4], 0), default, 4, true);

    private sealed class Host : IHost
    {
        private readonly Layer[] layers = [MakeLayer(1), MakeLayer(2), MakeLayer(int.MaxValue - 2)];
        public bool ModelPass { get; init; }
        public int LightMode { get; set; } = VmLighting1277.DoomSoftware;
        public int FlatHookCalls { get; private set; }
        public List<(int Id, int Mode)> StyleModes { get; } = [];
        public bool HasHudModel(Frame frame) => ModelPass;
        public IEnumerable<Layer> PlayerLayers() => layers;
        public object? FindModel(Bob.Layer layer) => layer.Id == 2 ? this : null;
        public BobHooks GetBobOverrides(object caller) => new(
            (bob, id, fraction) => { FlatHookCalls++; return bob + new Vector2(id, 0); },
            (translation, rotation, id, fraction) => (new Vector3(id, 0, 0), new Vector3(1, 0, 0)),
            (pivot, id, fraction) => new Vector3(id + 1, 0, 0));
        public (int Translation, bool PlayerTranslated) GetTargeterTranslation(Bob.Layer layer) => (11, false);
        public Vector3 GetSpriteLight(object owner) => new(1, 2, 3);
        public int UploadModelLights(object owner) => 7;
        public Vector3? FindOwnerLightProbe(object owner) => new Vector3(4, 5, 6);
        public bool IsTextureTranslucent(Geometry.Texture texture) => false;
        public Lighting.Sector ResolveFakeFlat(Lighting.Sector sector, Area area) => sector;
        public int CheckSpriteGlow(Lighting.Sector sector, int level, Point playerPosition) => level;
        public (ActorRenderStyle Style, float Alpha) GetLayerStyle(Bob.Layer layer, Lighting.Owner owner, double fraction)
        {
            StyleModes.Add((layer.Id, LightMode));
            return (owner.Style, 1);
        }
        public Lighting.VisualStyle AlterWeaponSprite(Lighting.Owner owner, Lighting.VisualStyle visual) => visual;
        public void SetBobMode(Bob.BobMode mode) { }
        public double ModifyFraction(double fraction) => fraction / 2;
        public double ModifyLayerFraction(Bob.Layer layer, double fraction) => fraction;
        public Vector2 InterpolateFlatBob(double fraction) => default;
        public (Vector3 Translation, Vector3 Rotation) InterpolateSpatialBob(double fraction) => default;
        public Bob.Layer? FindWeaponLayer() => layers[0].Geometry.Sprite;
        public Vector3? GetWeaponBobPivot(object caller) => null;
        public Bob.TextureBrightness? FindFrameBrightness(int sprite, int frame) => null;
        public (int TextureId, bool Mirror)? FindSpriteFrame(int sprite, int frame) => (1, false);
        public Geometry.Texture? FindTexture(int textureId) => new(1, true, 0, 0, 16, 16, 0, 1, 0, 1);
        public float GetYAdjust(Bob.Layer layer, bool fullscreen) => 0;
        public int UploadVertices(ReadOnlySpan<Vertex> vertices) => 5;
        public IEnumerable<Geometry.Layer> LayersFromTargetCenter() => [layers[2].Geometry];
        public void AddHudSprite(Geometry.HudSprite sprite) => throw new InvalidOperationException();
    }

    private sealed class DrawState : IDrawState
    {
        public int Mode { get; private set; }
        public int Strips { get; private set; }
        public int RestoredBuffers { get; private set; }
        public int LightIndex { get; private set; }
        public float AlphaThreshold { get; private set; }
        public uint ObjectColor { get; private set; }
        public List<int> Translations { get; } = [];
        public List<Vector3> ModelRotations { get; } = [];
        public void SetShadowColor(Vector4 color, byte desaturation) { }
        public void SetWeaponColor(int mode, Lighting.WeaponLighting lighting, float alpha, bool fullbrightScene) => Mode = mode;
        public void SetLightIndex(int index) => LightIndex = index;
        public void SetRenderStyle(ActorRenderStyle style) { }
        public void SetTextureMode(ActorRenderStyle? style) { }
        public void SetObjectColor(uint color) => ObjectColor = color;
        public void SetAddColor(uint color) { }
        public void SetDynamicLight(Vector3 color) { }
        public void EnableBrightmap(bool enabled) { }
        public void SetAlphaThreshold(float threshold) => AlphaThreshold = threshold;
        public void DrawModel(object model, Bob.Layer layer, Bob.SpatialBob transform, int lightIndex, double fraction) =>
            ModelRotations.Add(transform.Rotation);
        public void RestoreSpriteVertexBuffer() => RestoredBuffers++;
        public void SetSpriteMaterial(Geometry.Texture texture, int translation, int overrideShader) => Translations.Add(translation);
        public void DrawTriangleStrip(int vertexIndex, int count) => Strips++;
    }
}
