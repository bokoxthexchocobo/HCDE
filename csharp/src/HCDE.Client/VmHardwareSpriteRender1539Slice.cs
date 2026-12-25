using System.Numerics;
using HCDE.Playsim;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Flat = HCDE.Client.VmHwFlat1471Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;

namespace HCDE.Client;

/// <summary>Draws hardware sprites and models with their blend, fog, and lighting state.</summary>
public sealed class VmHardwareSpriteRender1539Slice(VmHardwareSpriteRender1539Slice.Host host)
{
    public const float ClipLimit = 1e19f;
    private const float NativeFloatEpsilon = 1.1920928955078125e-7f;
    private const int FadeToBlack = 64;
    private static readonly ActorRenderStyle Add = new(ActorBlendOperation.Add, ActorAlphaFactor.Source, ActorAlphaFactor.One);
    private static readonly ActorRenderStyle ColorAdd = Add with { Source = ActorAlphaFactor.SourceColor };

    public enum SpriteType { Face, Wall, Flat, Other }
    public enum TextureMode { Normal, FogLayer }
    public enum AlphaTest { GreaterOrEqual, Greater }
    public sealed record Texture(int Id, bool Translucent, bool NoMipmap);
    public sealed record Tint(uint SpecialColor, uint AdditiveColor);
    public sealed record Actor(object Handle, SpriteType SpriteType, Tint? SectorTint, bool DecoupledAnimation = false);
    public sealed record Particle(object Handle, Tint? SectorTint);
    public sealed record LightBand(Plane Plane, Flat.PlaneLight Light, bool HasCaster);

    public sealed record Sprite
    {
        public ActorRenderStyle Style { get; set; }
        public Colormap Colormap { get; set; }
        public IReadOnlyList<LightBand>? Lights { get; set; }
        public int FogLevel { get; set; }
        public int VertexIndex { get; set; } = -1;
        public int DynamicLightIndex { get; set; } = -1;
        public int LightLevel { get; init; }
        public float Alpha { get; init; } = 1;
        public bool Fullbright { get; init; }
        public bool NoAlphaTest { get; init; }
        public bool PolygonOffset { get; set; }
        public uint ThingColor { get; init; } = 0xffffffff;
        public float TopClip { get; init; } = ClipLimit;
        public float BottomClip { get; init; } = -ClipLimit;
        public Texture? Texture { get; init; }
        public int Translation { get; init; }
        public int OverrideShader { get; init; }
        public Point Position { get; init; }
        public Actor? Actor { get; init; }
        public Particle? Particle { get; init; }
        public object? ModelFrame { get; init; }
    }

    public interface Host
    {
        bool UseColorBlending { get; }
        bool HasDynamicLights { get; }
        bool LightSprites { get; }
        bool LightParticles { get; }
        bool NoColoredSpriteLighting { get; }
        bool PersistentBuffers { get; }
        bool HasLightProbes { get; }
        int RelativeLight { get; }
        int LightLevelOffset { get; }
        float SpriteMaskThreshold { get; }
        void EnableBrightmap(bool enabled);
        void SetRenderStyle(ActorRenderStyle style);
        void SetTextureMode(ActorRenderStyle style);
        void SetTextureMode(TextureMode mode);
        void SetAlphaTest(AlphaTest test, float threshold);
        float GetFogDensity(Draw.DrawInfo info, int lightLevel, Colormap map);
        void SetColor(Vector4 color, byte desaturation);
        void SetDynamicLight(Vector3 color);
        Vector3 GetDynamicSpriteLight(Actor? actor, Particle? particle);
        void SetObjectColor(uint color);
        void SetAddColor(uint color);
        void SetLightingColor(Draw.DrawInfo info, int level, int relative, bool fullbright, Colormap map, float alpha);
        void SetFog(Draw.DrawInfo info, int level, int relative, bool fullbright, Colormap map, bool additive);
        void ClearFog();
        void SetMaterial(Texture texture, bool expand, bool noMipmap, int translation, int shader);
        void EnableTexture(bool enabled);
        void SetDepthBias(float factor, float units);
        void ClearDepthBias();
        void EnableSplit(bool enabled);
        void SetSplitPlanes(Vector4 top, Vector4 bottom);
        int CheckSpriteGlow(Actor actor, int level, double fraction);
        void SetNormal(Vector3 normal);
        int CreateVertices(Draw.DrawInfo info, Sprite sprite);
        void SetLightIndex(int index);
        void DrawTriangleStrip(int vertexIndex, int vertexCount);
        Vector3? FindLightProbe(Actor actor);
        void AnimateBones(Actor actor, double fraction);
        double ModifyObjectFraction(Actor? actor, double fraction);
        void RenderModel(Draw.DrawInfo info, Sprite sprite, object frame, double fraction);
        void BindSceneVertexBuffer();
    }

    public void DrawSprite(Draw.DrawInfo info, VmHardwareDrawList1529Slice.Sprite item, bool translucent,
        VmHardwareSpriteVertices1540Slice vertices)
    {
        var submission = item.RenderData as VmHardwareSpriteVertices1540Slice.Submission
            ?? throw new InvalidOperationException("The draw-list sprite has no hardware vertex submission.");
        var sprite = submission.Sprite with
        {
            VertexIndex = item.VertexIndex,
            PolygonOffset = submission.Sprite.Actor?.SpriteType == SpriteType.Flat
        };
        DrawSprite(info, sprite, translucent, () => vertices.CreateVertices(info, item).VertexIndex);
    }

    public void DrawSprite(Draw.DrawInfo info, Sprite sprite, bool translucent)
        => DrawSprite(info, sprite, translucent, createVertices: null);

    private void DrawSprite(Draw.DrawInfo info, Sprite sprite, bool translucent, Func<int>? createVertices)
    {
        var additiveFog = false;
        var fogLayer = false;
        var relative = sprite.Fullbright ? 0 : host.RelativeLight;
        var fullbrightScene = (info.FullbrightFlags & 1) != 0;
        var texture = sprite.Texture;
        var model = sprite.ModelFrame;
        if (translucent)
        {
            if (sprite.Style.Operation != ActorBlendOperation.Add)
                host.EnableBrightmap(false);
            if (sprite.Style == Add && sprite.Alpha > 1f - NativeFloatEpsilon &&
                host.UseColorBlending && !fullbrightScene && sprite.Actor is not null &&
                sprite.Fullbright && texture is { Translucent: false })
                sprite.Style = ColorAdd;
            host.SetRenderStyle(sprite.Style);
            host.SetTextureMode(sprite.Style);
            if (sprite.NoAlphaTest)
                host.SetAlphaTest(AlphaTest.GreaterOrEqual, 0);
            else if (texture is not { Translucent: true })
                host.SetAlphaTest(AlphaTest.GreaterOrEqual, host.SpriteMaskThreshold);
            else
                host.SetAlphaTest(AlphaTest.Greater, 0);

            if (sprite.Style.Operation == ActorBlendOperation.Shadow)
            {
                var alpha = .44f;
                if (!IsBlack(sprite.Colormap.Fade))
                {
                    var viewer = info.Viewpoint.Projection.Position;
                    var delta = new Vector2((float)viewer.X - (float)sprite.Position.X,
                        (float)viewer.Y - (float)sprite.Position.Y);
                    var density = (int)host.GetFogDensity(info, sprite.LightLevel, sprite.Colormap);
                    alpha *= .05f + MathF.Exp(-density * delta.Length() / 62500f);
                }
                host.SetAlphaTest(AlphaTest.GreaterOrEqual, host.SpriteMaskThreshold);
                host.SetColor(new(.2f, .2f, .2f, alpha), sprite.Colormap.Desaturation);
                additiveFog = true;
                sprite.Lights = null;
            }
            else if (sprite.Style.Operation == ActorBlendOperation.Add && sprite.Style.Destination == ActorAlphaFactor.One)
            {
                additiveFog = true;
            }
        }
        else if (model is null)
        {
            host.SetTextureMode(sprite.Style);
            host.SetDepthBias(-1, -128);
        }

        if (sprite.Style.Operation != ActorBlendOperation.Shadow)
        {
            if (host.HasDynamicLights && !fullbrightScene && !sprite.Fullbright && sprite.DynamicLightIndex == -1)
                host.SetDynamicLight(host.GetDynamicSpriteLight(host.LightSprites ? sprite.Actor : null,
                    host.LightParticles ? sprite.Particle : null));
            var tint = sprite.Actor is { } actor ? actor.SectorTint : sprite.Particle?.SectorTint;
            if (tint is not null)
            {
                host.SetObjectColor(sprite.Fullbright ? sprite.ThingColor : Modulate(sprite.ThingColor, tint.SpecialColor));
                host.SetAddColor(tint.AdditiveColor | 0xff000000);
            }
            host.SetLightingColor(info, sprite.LightLevel, relative, fullbrightScene, sprite.Colormap, sprite.Alpha);
        }

        if (IsBlack(sprite.Colormap.Fade))
            sprite.FogLevel = sprite.LightLevel;
        if ((sprite.Style.Flags & FadeToBlack) != 0)
        {
            sprite.Colormap = sprite.Colormap with { Fade = 0 };
            additiveFog = true;
        }
        if (sprite.Style.Operation is ActorBlendOperation.ReverseSubtract or ActorBlendOperation.Subtract)
        {
            if (model is not null)
                sprite.Style = sprite.Style with { Operation = ActorBlendOperation.Fuzz };
            else if (!IsBlack(sprite.Colormap.Fade))
            {
                fogLayer = true;
                host.SetAlphaTest(AlphaTest.Greater, 0);
            }
        }

        if (fogLayer)
            host.ClearFog();
        else
            host.SetFog(info, sprite.FogLevel, relative, fullbrightScene, sprite.Colormap, additiveFog);

        var spriteType = sprite.Actor?.SpriteType ?? SpriteType.Face;
        if (texture is not null)
            host.SetMaterial(texture, spriteType == SpriteType.Face, texture.NoMipmap, sprite.Translation, sprite.OverrideShader);
        else if (model is null)
            host.EnableTexture(false);

        var bands = sprite.Lights;
        var clipping = bands is not null || sprite.TopClip != ClipLimit || sprite.BottomClip != -ClipLimit;
        var top = new Plane(new(0, 0, -1), sprite.TopClip);
        var bottom = new Plane(new(0, 0, -1), sprite.BottomClip);
        if (clipping)
            host.EnableSplit(true);
        try
        {
            for (var index = 0; index < (bands?.Count ?? 1); index++)
            {
                if (bands is not null)
                    ApplyBand(info, sprite, bands, index, top, bottom, relative, fullbrightScene, additiveFog, fogLayer);
                else if (clipping)
                    host.SetSplitPlanes(Split(top), Split(bottom));

                if (model is null)
                    DrawQuad(info, sprite, fogLayer, relative, additiveFog, createVertices);
                else
                    DrawModel(info, sprite, model);
            }
        }
        finally
        {
            if (clipping)
                host.EnableSplit(false);
            if (translucent)
            {
                host.EnableBrightmap(true);
                host.SetRenderStyle(ActorRenderStyle.Translucent);
                host.SetTextureMode(TextureMode.Normal);
                if (sprite.Actor?.SpriteType == SpriteType.Flat)
                    host.ClearDepthBias();
            }
            else if (model is null)
            {
                host.ClearDepthBias();
            }

            host.SetObjectColor(0xffffffff);
            host.SetAddColor(0);
            host.EnableTexture(true);
            host.SetDynamicLight(Vector3.Zero);
        }
    }

    private void ApplyBand(Draw.DrawInfo info, Sprite sprite, IReadOnlyList<LightBand> bands, int index,
        Plane top, Plane bottom, int relative, bool fullbrightScene, bool additiveFog, bool fogLayer)
    {
        var band = bands[index];
        var bandTop = index == 0 ? top : band.Plane;
        var bandBottom = index == bands.Count - 1 ? bottom : bands[index + 1].Plane;
        var level = band.HasCaster ? Flat.RescaleLightLevel(band.Light.Level, host.LightLevelOffset) : sprite.LightLevel;
        var colorLevel = sprite.Actor is { } actor
            ? unchecked((byte)host.CheckSpriteGlow(actor, level, info.Viewpoint.TicFraction)) : level;
        var map = sprite.Colormap;
        var light = band.Light;
        if (!band.HasCaster)
            light = light with { FadeWalls = false };
        map = Flat.CopyFrom3DLight(map, light);
        if (host.NoColoredSpriteLighting)
            map = map with { Light = VmWallDecal1465Slice.Decolorize(map.Light) };
        host.SetLightingColor(info, colorLevel, relative, fullbrightScene, map, sprite.Alpha);
        if (!fogLayer)
            host.SetFog(info, level, relative, fullbrightScene, map, additiveFog);
        host.SetSplitPlanes(Split(bandTop), Split(bandBottom));
    }

    private void DrawQuad(Draw.DrawInfo info, Sprite sprite, bool fogLayer, int relative, bool additiveFog,
        Func<int>? createVertices)
    {
        host.SetNormal(Vector3.Zero);
        if (host.PersistentBuffers)
            sprite.VertexIndex = createVertices?.Invoke() ?? host.CreateVertices(info, sprite);
        if (sprite.PolygonOffset)
            host.SetDepthBias(-1, -128);
        host.SetLightIndex(-1);
        host.DrawTriangleStrip(sprite.VertexIndex, 4);
        if (!fogLayer)
            return;
        host.SetFog(info, sprite.FogLevel, relative, false, sprite.Colormap, additiveFog);
        host.SetTextureMode(TextureMode.FogLayer);
        host.SetRenderStyle(ActorRenderStyle.Translucent);
        host.DrawTriangleStrip(sprite.VertexIndex, 4);
        host.SetTextureMode(TextureMode.Normal);
    }

    private void DrawModel(Draw.DrawInfo info, Sprite sprite, object frame)
    {
        var fraction = info.Viewpoint.TicFraction;
        if (sprite.Actor is { } actor)
        {
            if (host.HasLightProbes && host.FindLightProbe(actor) is { } probe)
                host.SetDynamicLight(probe);
            if (actor.DecoupledAnimation)
                host.AnimateBones(actor, fraction);
        }
        host.RenderModel(info, sprite, frame, host.ModifyObjectFraction(sprite.Actor, fraction));
        host.BindSceneVertexBuffer();
    }

    private static Vector4 Split(Plane plane) =>
        new((float)plane.Normal.X, (float)plane.Normal.Y, (float)(-1 / plane.Normal.Z), (float)plane.D);

    private static bool IsBlack(uint color) => (color & 0xffffff) == 0;

    private static uint Modulate(uint color, uint tint)
    {
        if ((color & 0xffffff) == 0xffffff)
            return tint;
        if ((tint & 0xffffff) == 0xffffff)
            return color;
        var r = ((color >> 16) & 255) * ((tint >> 16) & 255) / 255;
        var g = ((color >> 8) & 255) * ((tint >> 8) & 255) / 255;
        var b = (color & 255) * (tint & 255) / 255;
        return (tint & 0xff000000) | (r << 16) | (g << 8) | b;
    }
}
