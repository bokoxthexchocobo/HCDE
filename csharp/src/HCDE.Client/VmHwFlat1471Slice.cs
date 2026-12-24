using System.Numerics;
using FlatDraw = HCDE.Client.VmHwFlat1470Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;

namespace HCDE.Client;

/// <summary>Prepares and submits hardware flat render passes.</summary>
public sealed class VmHwFlat1471Slice(VmHwFlat1471Slice.Host host)
{
    [Flags]
    public enum Hack { None = 0, Plane = 1, Flood = 2 }
    public enum Style { Default, Translucent, Add }

    public sealed record Texture(int Id, FlatDraw.TextureSize Size, bool Valid, bool Fullbright, bool Translucent);
    public sealed record Surface(Plane Equation, int TextureId, FlatDraw.TextureTransform Transform,
        uint Color = 0xffffff, uint AddColor = 0, object? TextureFx = null)
    {
        public bool Dither { get; set; }
    }

    public sealed record Sector(int Index, bool Skybox, IReadOnlyList<FlatDraw.Line> Lines,
        Surface Floor, Surface Ceiling);
    public sealed record PlaneRef(Plane Equation, Sector Model, bool Ceiling, int IndexStart);
    public sealed record Floor3D(PlaneRef Top, PlaneRef Bottom, byte Alpha, bool Fog, bool Additive);
    public readonly record struct PlaneLight(int Level, Colormap Map, bool FadeWalls);
    public sealed record Flat(Sector Sector, FlatDraw.Section? Section, bool Ceiling, bool RenderFloor,
        Hack Hacks, Surface Surface, int IndexStart)
    {
        public Texture? Texture { get; init; }
        public Colormap Map { get; init; } = new(0xffffff, 0, 0, 0, 0);
        public int LightLevel { get; init; }
        public int LightIndex { get; set; } = -1;
        public uint Color { get; init; } = 0xffffff;
        public uint AddColor { get; init; }
        public object? TextureFx { get; init; }
        public float Alpha { get; init; } = 1;
        public Style Style { get; init; } = Style.Translucent;
        public float Height { get; init; }
        public bool Stack { get; init; }
        public bool Render3DPlanes { get; init; }
    }

    public interface Host : FlatDraw.RenderState
    {
        bool Fullbright { get; }
        bool PersistentBuffers { get; }
        bool HasDynamicLights { get; }
        bool LightAdditiveSurfaces { get; }
        int RelativeLight { get; }
        int ExtraLight { get; }
        float MaskThreshold { get; }
        FlatDraw.DynamicLights Lights { get; }
        FlatDraw.PlaneLists<FlatDraw.PlaneDraw> OtherPlanes { get; }
        FlatDraw.PlaneLists<int> FloodSegments { get; }
        Texture? FindTexture(int textureId, bool allowReplacement);
        PlaneLight FindPlaneLight(Sector sector, Plane plane, bool underside);
        int AllocateVertices(IReadOnlyList<FlatDraw.Vertex> vertices);
        void AddFlat(Flat flat, bool fog);
        void SetNormal(Vector3 normal);
        void SetColor(int level, int relative, bool fullbright, Colormap map, float alpha);
        void SetFog(int level, int relative, bool fullbright, Colormap map, bool additive);
        void SetObjectColor(uint color);
        void SetAddColor(uint color);
        void ApplyTextureFx(object? textureFx);
        void SetDitherEffect(bool enabled);
        void SetClampedMaterial(int texture);
        void SetRenderStyle(Style style);
        void SetAlphaGreaterOrEqual(float threshold);
    }

    public int RenderedFlats { get; private set; }
    public int FlatVertices { get; private set; }
    public int FlatPrimitives { get; private set; }

    public void DrawFlat(Flat flat, bool translucent)
    {
        var draw = new FlatDraw(host) { LightIndex = flat.LightIndex };
        var plane = flat.Surface.Equation;
        var relative = host.RelativeLight;
        host.SetNormal(new((float)plane.Normal.X, (float)plane.Normal.Z, (float)plane.Normal.Y));
        host.SetColor(flat.LightLevel, relative, host.Fullbright, flat.Map, flat.Alpha);
        host.SetFog(flat.LightLevel, relative, host.Fullbright, flat.Map, additive: false);
        host.SetObjectColor(flat.Color | 0xff000000);
        host.SetAddColor(flat.AddColor | 0xff000000);
        host.ApplyTextureFx(flat.TextureFx);
        if (flat.Surface.Dither)
            host.SetDitherEffect(true);

        // Texture ID zero represents the null material in the plane-hack passes.
        if ((flat.Hacks & Hack.Plane) != 0)
            draw.DrawOtherPlanes(flat.Texture?.Id ?? 0, flat.Sector.Index, flat.RenderFloor, host.OtherPlanes);
        else if ((flat.Hacks & Hack.Flood) != 0)
            draw.DrawFloodPlanes(flat.Texture?.Id ?? 0, flat.Sector.Index, flat.RenderFloor, host.FloodSegments);
        else if (!translucent)
        {
            if (!flat.Sector.Skybox)
                DrawTextured(RequireTexture());
            else if (flat.Hacks == Hack.None)
            {
                host.SetClampedMaterial(RequireTexture().Id);
                host.SetLightIndex(flat.LightIndex);
                host.Draw(FlatDraw.Primitive.TriangleStrip, flat.IndexStart, 4);
                FlatVertices += 4;
                FlatPrimitives++;
            }
        }
        else
        {
            host.SetRenderStyle(flat.Style);
            if (flat.Texture is not { Valid: true } texture)
            {
                host.SetAlphaGreaterOrEqual(0);
                host.EnableTexture(false);
                DrawSubsectors();
                host.EnableTexture(true);
            }
            else
            {
                host.SetAlphaGreaterOrEqual(texture.Translucent ? 0 : host.MaskThreshold);
                DrawTextured(texture);
            }
            host.SetRenderStyle(Style.Default);
        }

        flat.LightIndex = draw.LightIndex;
        FlatVertices += draw.FlatVertices;
        FlatPrimitives += draw.FlatPrimitives;
        host.SetObjectColor(0xffffffff);
        host.SetAddColor(0);
        host.ApplyTextureFx(null);
        if (flat.Surface.Dither)
            host.SetDitherEffect(false);

        Texture RequireTexture() => flat.Texture
            ?? throw new InvalidOperationException("Opaque hardware flats require a texture.");

        void DrawTextured(Texture texture)
        {
            host.SetUnclampedMaterial(texture.Id);
            draw.SetPlaneTextureRotation(flat.Surface.Transform, texture.Size);
            DrawSubsectors();
            host.EnableTextureMatrix(false);
        }

        void DrawSubsectors() => draw.DrawSubsectors(RequireSection(flat), flat.IndexStart, host.HasDynamicLights,
            host.PersistentBuffers, host.Fullbright, host.Lights, plane, flat.Ceiling,
            flat.Style == Style.Add, host.LightAdditiveSurfaces);
    }

    public Flat PutFlat(Flat flat, bool fog)
    {
        if (host.Fullbright)
            flat = flat with { Map = new(0xffffff, 0, 0, 0, 0) };
        else if (!host.PersistentBuffers && host.HasDynamicLights && flat.Texture is not null
            && (flat.Hacks & (Hack.Plane | Hack.Flood)) == 0)
        {
            var draw = new FlatDraw(host) { LightIndex = flat.LightIndex };
            draw.SetupLights(host.Lights, RequireSection(flat), flat.Surface.Equation, flat.Ceiling,
                flat.Style == Style.Add, host.LightAdditiveSurfaces);
            flat = flat with { LightIndex = draw.LightIndex };
        }
        host.AddFlat(flat with { Surface = flat.Surface with { } }, fog);
        return flat;
    }

    public Flat Process(Flat flat, Sector model, bool sourceCeiling, bool fog)
    {
        var surface = (sourceCeiling ? model.Ceiling : model.Floor) with { };
        model.Ceiling.Dither = false;
        model.Floor.Dither = false;
        var plane = surface.Equation;
        if (sourceCeiling != flat.Ceiling)
        {
            var n = plane.Normal;
            plane = new(new(-n.X, -n.Y, -n.Z), -plane.D);
            surface = surface with { Equation = plane };
        }
        flat = flat with { Surface = surface };

        if (!fog)
        {
            var texture = host.FindTexture(surface.TextureId, allowReplacement: true);
            flat = flat with { Texture = texture };
            if (texture is not { Valid: true })
                return flat;
            if (texture.Fullbright)
                flat = flat with { Map = flat.Map with { Light = 0xffffff }, LightLevel = 255 };
        }
        else
            flat = flat with { Texture = null, LightLevel = Math.Abs(flat.LightLevel) };

        var height = (float)((plane.D + plane.Normal.X * 0 + plane.Normal.Y * 0) * (-1.0 / plane.Normal.Z));
        flat = flat with { Height = height };
        if (flat.Sector.Skybox)
        {
            var vertices = FlatDraw.CreateSkyboxVertices(flat.Sector.Lines, height, surface.Transform.Angle);
            flat = flat with { IndexStart = host.AllocateVertices(vertices) };
        }

        flat = PutFlat(flat, fog);
        RenderedFlats++;
        return flat;
    }

    public Flat SetFrom3DFloor(Flat flat, Floor3D floor, bool top, bool underside)
    {
        var reference = top ? floor.Top : floor.Bottom;
        var light = host.FindPlaneLight(flat.Sector, reference.Equation, underside);
        var level = RescaleLightLevel(light.Level, host.ExtraLight);
        if (floor.Fog)
        {
            flat = flat with { Map = flat.Map with { Light = light.Map.Fade },
                Color = 0xffffffff, AddColor = 0, TextureFx = null };
        }
        else
        {
            var map = CopyFrom3DLight(flat.Map, light);
            var surface = reference.Ceiling ? reference.Model.Ceiling : reference.Model.Floor;
            flat = flat with { Map = map, Color = surface.Color, AddColor = surface.AddColor, TextureFx = surface.TextureFx };
        }

        return flat with { LightLevel = level, Alpha = floor.Alpha / 255f,
            Style = floor.Additive ? Style.Add : Style.Translucent, IndexStart = reference.IndexStart };
    }

    internal static int RescaleLightLevel(int level, int extra) =>
        Math.Max((int)(Math.Clamp(level, 0, 255) / 255.0 * (255.0 - extra)) + extra, 0);

    private static FlatDraw.Section RequireSection(Flat flat) =>
        flat.Section ?? throw new InvalidOperationException("Indexed hardware flats require a section.");

    internal static Colormap CopyFrom3DLight(Colormap map, PlaneLight light)
    {
        map = map with { Light = light.Map.Light, Desaturation = light.Map.Desaturation,
            BlendFactor = light.Map.BlendFactor };
        if (light.FadeWalls && light.Map.Fade != 0)
            map = map with { Fade = light.Map.Fade, FogDensity = light.Map.FogDensity };
        return map;
    }
}
