using System.Numerics;
using HCDE.Playsim;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Dither = HCDE.Client.VmHardwareDither1528Slice;
using LightBand = HCDE.Client.VmHardwareSpriteRender1539Slice.LightBand;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;

namespace HCDE.Client;

/// <summary>Draws hardware walls with their material, fog, and light-band state.</summary>
public sealed class VmHardwareWallRender1546Slice(VmHardwareWallRender1546Slice.Host host)
{
    public enum Kind { Default, Top, SingleSided, Middle, Bottom, FogBoundary, Mirror, MiddleNoFog, Color, FloorBlock }
    public enum Tier { None, Top, Middle, Bottom }
    public enum Effect { None, DitherTransparency, FogBoundary, SphereMap }
    public sealed record Texture(int Id, bool Translucent, bool Warped, float DisplayWidth, float DisplayHeight);
    public sealed record Surface(Plane Ceiling, Plane Floor);
    public sealed record Tint(uint Top, uint Bottom, uint Additive, bool ClampGradient, object? Manipulation);
    public readonly record struct Geometry(int Index, int Count);
    public sealed record Wall
    {
        public Kind Type { get; init; }
        public Texture? Texture { get; init; }
        public Dither.Side? Side { get; init; }
        public bool HasAttachedDecals { get; init; }
        public required Surface Front { get; init; }
        public Surface? Back { get; init; }
        public Point Start { get; init; }
        public Point End { get; init; }
        public Vector2 Top { get; init; }
        public Vector2 Bottom { get; init; }
        public VmHardwareWallSplit1549Slice.Coordinates Coordinates { get; init; } = new(0, 1, default, default);
        public Vector3 Normal { get; init; }
        public Colormap Map { get; set; }
        public int LightLevel { get; init; }
        public int RelativeLight { get; init; }
        public int LightIndex { get; set; } = -1;
        public int LightmapIndex { get; init; } = -1;
        public Geometry Vertices { get; set; }
        public bool Glow { get; set; }
        public Vector4 TopGlow { get; init; }
        public Vector4 BottomGlow { get; init; }
        public int MaterialClamp { get; init; }
        public bool ClampY { get; init; }
        public bool SkyHack { get; init; }
        public bool NoSlice { get; init; }
        public bool NoSplitVertices { get; init; }
        public bool TranslucentGeometry { get; set; }
        public float Alpha { get; init; } = 1;
        public ActorRenderStyle Style { get; init; } = ActorRenderStyle.Normal;
        public IReadOnlyList<LightBand>? Lights { get; set; }
    }

    public interface Host
    {
        bool FullbrightScene { get; }
        bool FogEnabled { get; }
        bool PersistentBuffers { get; }
        bool HasDrawInfo { get; }
        bool HasDynamicLights { get; }
        bool EmulateNpot { get; }
        int ExtraLight { get; }
        int LightLevelOffset { get; }
        float SpriteMaskThreshold { get; }
        float WallMaskThreshold { get; }
        int TextureMode { get; set; }
        Texture? MirrorTexture { get; }
        Tint? GetExtendedTint(Wall wall, Tier tier);
        int SetupLights(Wall wall);
        Geometry MakeVertices(Wall wall, bool translucent);
        void SetNormal(Vector3 normal);
        void SetEffect(Effect effect);
        void SetLightIndex(int index);
        void DrawTriangleFan(Geometry geometry);
        void SetDrawBufferAttachments(bool enabled);
        void SetFog(int level, int relative, bool fullbright, Colormap? map, bool additive);
        void SetColor(int level, int relative, bool fullbright, Colormap map, float alpha);
        void SetAlphaTest(bool greater, float threshold);
        void SetDepthBias(float factor, float units);
        void ClearDepthBias();
        void SetDepthLessOrEqual(bool enabled);
        void EnableTextureMatrix(bool enabled);
        void SetStyle(ActorRenderStyle style);
        void SetMaterial(Texture texture, bool wallUsage, int clamp);
        void DrawMirrorDecals(Wall wall);
        void EnableGlow(bool enabled);
        void SetGlowParams(Vector4 top, Vector4 bottom);
        void SetGlowPlanes(Vector4 top, Vector4 bottom);
        void SetGradientPlanes(Vector4 top, Vector4 bottom);
        void SetSplitPlanes(Vector4 top, Vector4 bottom);
        void SetNpotEmulation(float scale, float offset);
        void SetTextureClamp(bool enabled);
        void SetObjectColors(uint primary, uint secondary, uint additive);
        void ApplyTextureManipulation(object? manipulation);
        void EnableGradient(bool enabled);
        void EnableSplit(bool enabled);
        void EnableTexture(bool enabled);
    }

    private static readonly ActorRenderStyle Add = new(ActorBlendOperation.Add, ActorAlphaFactor.Source, ActorAlphaFactor.One);
    public int DrawnVertices { get; private set; }

    public void DrawWall(Wall wall, bool translucent)
    {
        if (host.PersistentBuffers)
        {
            if (host.HasDrawInfo && host.HasDynamicLights && !host.FullbrightScene && wall.Texture is not null)
                wall.LightIndex = host.SetupLights(wall);
            wall.Vertices = host.MakeVertices(wall, wall.TranslucentGeometry);
        }
        host.SetNormal(wall.Normal);

        if (!translucent)
            RenderTexturedWall(wall);
        else if (wall.Type == Kind.Mirror)
            RenderMirrorSurface(wall);
        else if (wall.Type == Kind.FogBoundary)
            RenderFogBoundary(wall);
        else
            RenderTranslucentWall(wall);
    }

    public void RenderWall(Wall wall)
    {
        if (wall.Vertices.Count <= 0)
            throw new InvalidOperationException("The wall has no vertices to draw.");

        Dither.Side? side = wall.Side;
        Dither.WallFlags tier = wall.Type switch
        {
            Kind.Top => Dither.WallFlags.Top,
            Kind.Bottom => Dither.WallFlags.Bottom,
            _ => Dither.WallFlags.Middle
        };
        bool dither = side is not null && (side.Flags & (tier | Dither.WallFlags.Middle)) != 0;
        if (dither)
            host.SetEffect(Effect.DitherTransparency);
        host.SetLightIndex(wall.LightIndex);
        host.DrawTriangleFan(wall.Vertices);
        DrawnVertices += wall.Vertices.Count;
        if (dither && side is not null)
        {
            host.SetEffect(Effect.None);
            if (tier != Dither.WallFlags.Middle || side.DitherCount-- <= 0)
                side.Flags &= ~tier;
        }
    }

    public void RenderFogBoundary(Wall wall)
    {
        if (!host.FogEnabled || host.FullbrightScene)
            return;
        host.SetDrawBufferAttachments(false);
        host.SetFog(wall.LightLevel, wall.RelativeLight + host.ExtraLight, false, wall.Map, false);
        host.SetEffect(Effect.FogBoundary);
        host.SetAlphaTest(false, 0);
        host.SetDepthBias(-1, -128);
        RenderWall(wall);
        host.ClearDepthBias();
        host.SetEffect(Effect.None);
        host.SetDrawBufferAttachments(true);
    }

    public void RenderMirrorSurface(Wall wall)
    {
        if (host.MirrorTexture is not Texture texture)
            return;
        host.SetDepthLessOrEqual(true);
        host.EnableTextureMatrix(true);
        host.SetEffect(Effect.SphereMap);
        host.SetColor(wall.LightLevel, 0, host.FullbrightScene, wall.Map, 0.1f);
        host.SetFog(wall.LightLevel, 0, host.FullbrightScene, wall.Map, true);
        host.SetStyle(Add);
        host.SetAlphaTest(true, 0);
        host.SetMaterial(texture, false, 0);
        wall.Glow = false;
        RenderWall(wall);
        host.EnableTextureMatrix(false);
        host.SetEffect(Effect.None);
        host.SetAlphaTest(false, host.SpriteMaskThreshold);
        host.SetDepthLessOrEqual(false);
        if (host.HasDrawInfo && wall.HasAttachedDecals)
            host.DrawMirrorDecals(wall);
        host.SetStyle(ActorRenderStyle.Translucent);
    }

    public void RenderTexturedWall(Wall wall)
    {
        Texture texture = wall.Texture ?? throw new InvalidOperationException("The textured wall has no material.");
        int textureMode = host.TextureMode;
        int relative = wall.RelativeLight + host.ExtraLight;
        if (wall.Glow)
        {
            host.EnableGlow(true);
            host.SetGlowParams(wall.TopGlow, wall.BottomGlow);
            host.SetGlowPlanes(ToShaderPlane(wall.Front.Ceiling), ToShaderPlane(wall.Front.Floor));
        }
        host.SetMaterial(texture, true, wall.MaterialClamp & 3);
        if (host.EmulateNpot)
        {
            var size = (uint)Math.Max(1, MathF.Round(texture.DisplayHeight));
            uint rounded = BitOperations.RoundUpToPowerOf2(size);
            if (size == rounded)
                host.SetNpotEmulation(0, 0);
            else
                host.SetNpotEmulation((float)rounded / size, 1 / texture.DisplayWidth);
        }
        bool noFog = wall.Type == Kind.MiddleNoFog;
        if (wall.ClampY && (wall.Type == Kind.Middle || noFog) && !texture.Warped)
            host.SetTextureClamp(true);
        if (noFog)
            host.SetFog(255, 0, host.FullbrightScene, null, false);
        if (wall.Type != Kind.Color && wall.Side is not null)
            ApplyTint(wall);

        float alpha = MathF.Abs(wall.Alpha);
        bool additive = wall.Style == Add;
        if (wall.Lights is not { } lights)
        {
            if (!noFog)
                host.SetFog(wall.LightLevel, relative, host.FullbrightScene, wall.Map, additive);
            host.SetColor(wall.LightLevel, relative, host.FullbrightScene, wall.Map, alpha);
            RenderWall(wall);
        }
        else
        {
            host.EnableSplit(true);
            for (int index = 0; index < lights.Count; index++)
            {
                LightBand band = lights[index];
                Plane lower = index + 1 == lights.Count ? wall.Front.Floor : lights[index + 1].Plane;
                float left = (float)lower.HeightAt(wall.Start);
                float right = (float)lower.HeightAt(wall.End);
                if (left < wall.Top.X || right < wall.Top.Y)
                {
                    Colormap map = band.Light.Map;
                    if (!band.HasCaster || !band.Light.FadeWalls || map.Fade == 0)
                        map = map with { Fade = wall.Map.Fade, FogDensity = wall.Map.FogDensity };
                    int level = band.HasCaster
                        ? VmHwFlat1471Slice.RescaleLightLevel(band.Light.Level, host.LightLevelOffset)
                        : wall.LightLevel;
                    host.SetColor(level, relative, false, map, alpha);
                    if (!noFog)
                        host.SetFog(level, relative, false, map, additive);
                    host.SetSplitPlanes(ToShaderPlane(band.Plane), ToShaderPlane(lower));
                    RenderWall(wall);
                }
                if (left <= wall.Bottom.X && right <= wall.Bottom.Y)
                    break;
            }
            host.EnableSplit(false);
        }
        host.SetNpotEmulation(0, 0);
        host.SetObjectColors(0xffffffff, 0, 0);
        host.TextureMode = textureMode;
        host.SetTextureClamp(false);
        host.EnableGlow(false);
        host.EnableGradient(false);
        host.ApplyTextureManipulation(null);
    }

    public void RenderTranslucentWall(Wall wall)
    {
        host.SetStyle(wall.Style);
        if (wall.Texture is Texture texture)
        {
            host.SetAlphaTest(false, texture.Translucent ? 0 : host.WallMaskThreshold);
            RenderTexturedWall(wall);
        }
        else
        {
            host.SetAlphaTest(false, 0);
            host.SetColor(wall.LightLevel, 0, false, wall.Map, MathF.Abs(wall.Alpha));
            host.SetFog(wall.LightLevel, 0, false, wall.Map, wall.Style == Add);
            host.EnableTexture(false);
            RenderWall(wall);
            host.EnableTexture(true);
        }
        host.SetStyle(ActorRenderStyle.Translucent);
    }

    private void ApplyTint(Wall wall)
    {
        Tier tier = wall.Type switch
        {
            Kind.Top => Tier.Top,
            Kind.Bottom => Tier.Bottom,
            Kind.SingleSided or Kind.Middle or Kind.MiddleNoFog or Kind.FloorBlock => Tier.Middle,
            _ => Tier.None
        };
        if (host.GetExtendedTint(wall, tier) is not Tint tint)
            return;
        bool gradient = tint.Top != tint.Bottom;
        host.SetObjectColors(tint.Top, gradient ? tint.Bottom : 0, tint.Additive);
        host.ApplyTextureManipulation(tint.Manipulation);
        if (!gradient)
            return;
        host.EnableGradient(true);
        Surface front = wall.Front;
        (Plane top, Plane bottom) = tint.ClampGradient && wall.Back is Surface back
            ? tier switch
            {
                Tier.Top => (front.Ceiling, back.Ceiling),
                Tier.Middle => (back.Ceiling, back.Floor),
                _ => (back.Floor, front.Floor)
            }
            : (front.Ceiling, front.Floor);
        host.SetGradientPlanes(ToShaderPlane(top), ToShaderPlane(bottom));
    }

    private static Vector4 ToShaderPlane(Plane plane) =>
        new((float)plane.Normal.X, (float)plane.Normal.Y, (float)(-1 / plane.Normal.Z), (float)plane.D);
}
