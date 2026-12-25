using System.Numerics;
using HCDE.Playsim;
using static HCDE.Client.VmHardwareWallRender1546Slice;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Dither = HCDE.Client.VmHardwareDither1528Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;

namespace HCDE.Client.Tests;

public class VmHardwareWallRender1546SliceTests
{
    private static readonly Surface Front = new(At(40), At(0));
    private static readonly Texture Material = new(9, false, false, 64, 48);
    private static readonly Colormap Fog = new(0xffffff, 0x111111, 0, 0, 5);

    [Fact]
    public void DitherUpdatesSharedSideFlagsAndCountsDrawnVertices()
    {
        var host = new Recorder();
        var renderer = new VmHardwareWallRender1546Slice(host);
        var side = MakeSide();
        side.Flags = Dither.WallFlags.Top | Dither.WallFlags.Middle;
        side.DitherCount = 1;
        var top = new Wall { Type = Kind.Top, Front = Front, Side = side, Vertices = new(5, 4), LightIndex = 2 };
        var mid = new Wall { Type = Kind.Middle, Front = Front, Side = side, Vertices = new(9, 5) };
        renderer.RenderWall(top);
        Assert.Equal(Dither.WallFlags.Middle, side.Flags);
        Assert.Equal(1, side.DitherCount);
        renderer.RenderWall(mid);
        Assert.Equal(Dither.WallFlags.Middle, side.Flags);
        renderer.RenderWall(mid);
        Assert.Equal(0, (int)side.Flags);
        Assert.Equal(14, renderer.DrawnVertices);
        Assert.Equal(new[] { Effect.DitherTransparency, Effect.None, Effect.DitherTransparency, Effect.None,
            Effect.DitherTransparency, Effect.None }, host.Effects);
    }

    [Fact]
    public void SplitTexturedWallUsesBandFogAndBackGradientPlanes()
    {
        var tint = new Tint(0x110000, 0x220000, 0x330000, true, new object());
        var host = new Recorder { Tint = tint, EmulateNpot = true, PersistentBuffers = true, HasDynamicLights = true };
        var renderer = new VmHardwareWallRender1546Slice(host);
        var bandFog = Fog with { Fade = 0x222222, FogDensity = 9 };
        var wall = new Wall
        {
            Type = Kind.Middle, Texture = Material, Front = Front, Back = new(At(35), At(5)), Side = MakeSide(),
            Top = new(25), Bottom = new(5), Glow = true, Map = Fog, LightLevel = 100, ClampY = true,
            Alpha = -0.5f, RelativeLight = 3, TranslucentGeometry = true,
            Lights = [new(At(40), new(200, bandFog, false), false), new(At(15), new(150, bandFog, true), true)]
        };
        renderer.DrawWall(wall, false);
        Assert.Equal(new[] { (100, 7, Fog, 0.5f), (150, 7, bandFog, 0.5f) }, host.Colors);
        Assert.Equal(new[] { Fog, bandFog }, host.Fogs.Select(f => f.Map!.Value));
        Assert.Equal((new Vector4(0, 0, -1, -35), new Vector4(0, 0, -1, -5)), host.Gradient);
        Assert.Equal((new Vector4(0, 0, -1, -40), new Vector4(0, 0, -1, 0)), host.GlowPlanes);
        Assert.Equal(2, host.SplitPlanes.Count);
        Assert.Equal(new[] { true, false }, host.Split);
        Assert.Equal(new[] { true, false }, host.Clamp);
        Assert.Equal(new[] { (64f / 48, 1f / 64), (0f, 0f) }, host.Npot);
        Assert.Equal((0xffffffffu, 0u, 0u), host.ObjectColors);
        Assert.True(host.MadeTranslucent);
        Assert.Equal(8, wall.LightIndex);
        Assert.Equal(8, renderer.DrawnVertices);
    }

    [Fact]
    public void MirrorAndFogBoundaryRestoreStateAndRespectSceneFlags()
    {
        var host = new Recorder { MirrorTexture = Material };
        var renderer = new VmHardwareWallRender1546Slice(host);
        var wall = new Wall { Type = Kind.Mirror, Front = Front, Vertices = new(5, 4), Glow = true, HasAttachedDecals = true };
        renderer.DrawWall(wall, true);
        Assert.False(wall.Glow);
        Assert.Equal(new[] { true, false }, host.Depth);
        Assert.Equal(new[] { true, false }, host.Matrix);
        Assert.Equal(1, host.Decals);
        Assert.Equal(ActorRenderStyle.Translucent, host.Style);
        Assert.Equal(new[] { Effect.SphereMap, Effect.None }, host.Effects);

        var fog = new Wall { Type = Kind.FogBoundary, Front = Front, Vertices = new(9, 4), RelativeLight = 3 };
        host.FullbrightScene = true;
        renderer.DrawWall(fog, true);
        Assert.Empty(host.Attachments);
        host.FullbrightScene = false;
        renderer.DrawWall(fog, true);
        Assert.Equal(new[] { false, true }, host.Attachments);
        Assert.Equal(7, host.Fogs[^1].Relative);
        Assert.Equal((0f, 0f), host.Bias);
    }

    [Fact]
    public void NoFogMiddleAndUntexturedTranslucentWallUseTheirOwnState()
    {
        var host = new Recorder();
        var renderer = new VmHardwareWallRender1546Slice(host);
        renderer.DrawWall(new Wall { Type = Kind.MiddleNoFog, Texture = Material, Front = Front, Vertices = new(0, 4) }, true);
        Assert.Equal((255, 0, null), Assert.Single(host.Fogs));
        Assert.Equal((false, 0.6f), host.Alpha);
        renderer.DrawWall(new Wall { Type = Kind.Color, Front = Front, Vertices = new(4, 4), Map = Fog, Alpha = -0.4f }, true);
        Assert.Equal(new[] { false, true }, host.TextureEnable);
        Assert.Equal((0, 0, Fog, 0.4f), host.Colors[^1]);
    }

    private static Plane At(double z) => new(new(0, 0, 1), -z);
    private static Dither.Side MakeSide() => new(new Dither.Sector(null, new(At(0)), new(At(40)), []));

    private sealed class Recorder : Host
    {
        public bool FullbrightScene { get; set; }
        public bool FogEnabled => true;
        public bool PersistentBuffers { get; init; }
        public bool HasDrawInfo => true;
        public bool HasDynamicLights { get; init; }
        public bool EmulateNpot { get; init; }
        public int ExtraLight => 4;
        public int LightLevelOffset => 0;
        public float SpriteMaskThreshold => 0.5f;
        public float WallMaskThreshold => 0.6f;
        public int TextureMode { get; set; }
        public Texture? MirrorTexture { get; init; }
        public Tint? Tint { get; init; }
        public bool MadeTranslucent { get; private set; }
        public int Decals { get; private set; }
        public ActorRenderStyle Style { get; private set; }
        public (float Factor, float Units) Bias { get; private set; }
        public (bool Greater, float Threshold) Alpha { get; private set; }
        public (Vector4, Vector4) Gradient { get; private set; }
        public (Vector4, Vector4) GlowPlanes { get; private set; }
        public (uint, uint, uint) ObjectColors { get; private set; }
        public List<Effect> Effects { get; } = [];
        public List<bool> Attachments { get; } = [];
        public List<bool> Depth { get; } = [];
        public List<bool> Matrix { get; } = [];
        public List<bool> Split { get; } = [];
        public List<bool> Clamp { get; } = [];
        public List<bool> TextureEnable { get; } = [];
        public List<(float, float)> Npot { get; } = [];
        public List<(Vector4, Vector4)> SplitPlanes { get; } = [];
        public List<(int Level, int Relative, Colormap? Map)> Fogs { get; } = [];
        public List<(int Level, int Relative, Colormap Map, float Alpha)> Colors { get; } = [];
        public Tint? GetExtendedTint(Wall wall, Tier tier) => Tint;
        public int SetupLights(Wall wall) => 8;
        public Geometry MakeVertices(Wall wall, bool translucent)
        {
            MadeTranslucent = translucent;
            return new Geometry(5, 4);
        }
        public void SetNormal(Vector3 normal) { }
        public void SetEffect(Effect effect) => Effects.Add(effect);
        public void SetLightIndex(int index) { }
        public void DrawTriangleFan(Geometry geometry) { }
        public void SetDrawBufferAttachments(bool enabled) => Attachments.Add(enabled);
        public void SetFog(int level, int relative, bool fullbright, Colormap? map, bool additive) => Fogs.Add((level, relative, map));
        public void SetColor(int level, int relative, bool fullbright, Colormap map, float alpha) => Colors.Add((level, relative, map, alpha));
        public void SetAlphaTest(bool greater, float threshold) => Alpha = (greater, threshold);
        public void SetDepthBias(float factor, float units) => Bias = (factor, units);
        public void ClearDepthBias() => Bias = default;
        public void SetDepthLessOrEqual(bool enabled) => Depth.Add(enabled);
        public void EnableTextureMatrix(bool enabled) => Matrix.Add(enabled);
        public void SetStyle(ActorRenderStyle style) => Style = style;
        public void SetMaterial(Texture texture, bool wallUsage, int clamp) { }
        public void DrawMirrorDecals(Wall wall) => Decals++;
        public void EnableGlow(bool enabled) { }
        public void SetGlowParams(Vector4 top, Vector4 bottom) { }
        public void SetGlowPlanes(Vector4 top, Vector4 bottom) => GlowPlanes = (top, bottom);
        public void SetGradientPlanes(Vector4 top, Vector4 bottom) => Gradient = (top, bottom);
        public void SetSplitPlanes(Vector4 top, Vector4 bottom) => SplitPlanes.Add((top, bottom));
        public void SetNpotEmulation(float scale, float offset) => Npot.Add((scale, offset));
        public void SetTextureClamp(bool enabled) => Clamp.Add(enabled);
        public void SetObjectColors(uint primary, uint secondary, uint additive) => ObjectColors = (primary, secondary, additive);
        public void ApplyTextureManipulation(object? manipulation) { }
        public void EnableGradient(bool enabled) { }
        public void EnableSplit(bool enabled) => Split.Add(enabled);
        public void EnableTexture(bool enabled) => TextureEnable.Add(enabled);
    }
}
