using System.Numerics;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;

namespace HCDE.Client;

/// <summary>Prepares hardware flat geometry, dynamic lights, and draw submissions.</summary>
public sealed class VmHwFlat1470Slice(VmHwFlat1470Slice.RenderState state)
{
    public enum Primitive { Triangles, TriangleFan, TriangleStrip }
    public enum Effect { None, Stencil }
    public enum StencilOperation { Keep, Increment, Decrement }
    [Flags]
    public enum StencilFlags { AllOn = 0, ColorMaskOff = 1, DepthMaskOff = 2 }

    public interface RenderState
    {
        VmVsMatrix TextureMatrix { get; }
        void EnableTextureMatrix(bool enabled);
        void SetUnclampedMaterial(int texture);
        void SetLightIndex(int index);
        void Draw(Primitive primitive, int start, int count, bool indexed = false);
        void SetDepthBias(float factor, float units);
        void SetEffect(Effect effect);
        void EnableTexture(bool enabled);
        void SetStencil(int reference, StencilOperation operation, StencilFlags flags);
        void EnableDepthTest(bool enabled);
    }

    public readonly record struct TextureTransform(Vector2 Offset, Vector2 Scale, float Angle);
    public readonly record struct TextureSize(float Width, float Height, bool HardwareCanvas);
    public readonly record struct Line(Vector2 First, Vector2 Second);
    public readonly record struct Vertex(Vector3 Position, Vector2 Uv);
    public sealed record Light(VmSkyPortal1461Slice.Point Position, bool Active, bool DontLightMap);
    public readonly record struct PlaneDraw(int Start, int Count, int LightIndex);
    public sealed record Section(int Index, int VertexIndex, int VertexCount, int PortalGroup);
    public sealed record PlaneLists<T>(IReadOnlyDictionary<int, IReadOnlyList<T>> Floors,
        IReadOnlyDictionary<int, IReadOnlyList<T>> Ceilings);

    public int LightIndex { get; internal set; } = -1;
    public int IteratedLights { get; private set; }
    public int DrawnLights { get; private set; }
    public int FlatVertices { get; private set; }
    public int FlatPrimitives { get; private set; }

    public static bool TrySetTextureMatrix(TextureTransform transform, TextureSize texture, VmVsMatrix matrix)
    {
        if (transform.Offset == Vector2.Zero && transform.Scale == Vector2.One && transform.Angle == 0
            && texture.Width == 64 && texture.Height == 64)
            return false;

        var yScale = texture.HardwareCanvas ? 0 - transform.Scale.Y : transform.Scale.Y;
        matrix.LoadIdentity();
        matrix.Scale(transform.Scale.X, yScale, 1);
        matrix.Translate(transform.Offset.X / texture.Width, transform.Offset.Y / texture.Height, 0);
        matrix.Scale(64 / texture.Width, 64 / texture.Height, 1);
        matrix.Rotate(-transform.Angle, 0, 0, 1);
        return true;
    }

    public void SetPlaneTextureRotation(TextureTransform transform, TextureSize texture)
    {
        if (TrySetTextureMatrix(transform, texture, state.TextureMatrix))
            state.EnableTextureMatrix(true);
    }

    public static Vertex[] CreateSkyboxVertices(IReadOnlyList<Line> lines, float height, float angle)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(-float.MaxValue);
        foreach (var line in lines)
        {
            Include(line.First);
            Include(line.Second);
        }

        Vector2[] uv = [new(0, 1), new(0, 0), new(1, 0), new(1, 1)];
        var rotation = -(int)MathF.Floor(angle / 90);
        return
        [
            new(new(min.X, height, min.Y), uv[rotation & 3]),
            new(new(min.X, height, max.Y), uv[(rotation + 1) & 3]),
            new(new(max.X, height, min.Y), uv[(rotation + 3) & 3]),
            new(new(max.X, height, max.Y), uv[(rotation + 2) & 3])
        ];

        void Include(Vector2 point)
        {
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
    }

    public interface DynamicLights
    {
        void Clear();
        IReadOnlyList<IReadOnlyList<Light?>> Sections { get; }
        int Add(int portalGroup, Vector3 normal, float distance, Light light, bool checkSide);
        int Upload();
    }

    public void SetupLights(DynamicLights lights, Section section, Plane plane, bool ceiling,
        bool additive, bool lightAdditiveSurfaces)
    {
        lights.Clear();
        if (additive && !lightAdditiveSurfaces)
        {
            LightIndex = -1;
            return;
        }

        var sectionLights = section.Index < lights.Sections.Count ? lights.Sections[section.Index] : [];
        foreach (var light in sectionLights)
        {
            if (light is null || !light.Active || light.DontLightMap)
                continue;

            IteratedLights++;
            var position = light.Position;
            var height = (plane.D + plane.Normal.X * position.X + plane.Normal.Y * position.Y)
                * (-1.0 / plane.Normal.Z);
            if ((height < position.Z && ceiling) || (height > position.Z && !ceiling))
                continue;

            var normal = new Vector3((float)plane.Normal.X, (float)plane.Normal.Z, (float)plane.Normal.Y);
            DrawnLights += lights.Add(section.PortalGroup, normal, (float)plane.D, light, checkSide: false);
        }
        LightIndex = lights.Upload();
    }

    public void DrawSubsectors(Section section, int indexStart, bool hasDynamicLights,
        bool persistentBuffers, bool fullbright, DynamicLights lights, Plane plane, bool ceiling,
        bool additive, bool lightAdditiveSurfaces)
    {
        if (hasDynamicLights && persistentBuffers && !fullbright)
            SetupLights(lights, section, plane, ceiling, additive, lightAdditiveSurfaces);
        state.SetLightIndex(LightIndex);
        state.Draw(Primitive.Triangles, indexStart + section.VertexIndex, section.VertexCount, indexed: true);
        FlatVertices += section.VertexCount;
        FlatPrimitives++;
    }

    public void DrawOtherPlanes(int texture, int sector, bool floor, PlaneLists<PlaneDraw> lists)
    {
        state.SetUnclampedMaterial(texture);
        if (!(floor ? lists.Floors : lists.Ceilings).TryGetValue(sector, out var planes))
            return;

        foreach (var plane in planes)
        {
            state.SetLightIndex(plane.LightIndex);
            FlatVertices += plane.Count;
            FlatPrimitives++;
            state.Draw(Primitive.TriangleFan, plane.Start, plane.Count);
        }
    }

    public void DrawFloodPlanes(int texture, int sector, bool floor, PlaneLists<int> lists)
    {
        state.SetUnclampedMaterial(texture);
        if (!(floor ? lists.Floors : lists.Ceilings).TryGetValue(sector, out var segments))
            return;

        state.SetLightIndex(-1);
        foreach (var start in segments)
        {
            FlatVertices += 12;
            FlatPrimitives += 3;
            state.SetDepthBias(1, 128);

            state.SetEffect(Effect.Stencil);
            state.EnableTexture(false);
            state.SetStencil(0, StencilOperation.Increment, StencilFlags.ColorMaskOff);
            state.Draw(Primitive.TriangleStrip, start, 4);

            state.EnableTexture(true);
            state.SetEffect(Effect.None);
            state.SetStencil(1, StencilOperation.Keep, StencilFlags.DepthMaskOff);
            state.EnableDepthTest(false);
            state.Draw(Primitive.TriangleStrip, start + 4, 4);

            state.SetEffect(Effect.Stencil);
            state.EnableTexture(false);
            state.SetStencil(1, StencilOperation.Decrement, StencilFlags.ColorMaskOff | StencilFlags.DepthMaskOff);
            state.Draw(Primitive.TriangleStrip, start, 4);

            state.EnableTexture(true);
            state.EnableDepthTest(true);
            state.SetEffect(Effect.None);
            state.SetDepthBias(0, 0);
            state.SetStencil(0, StencilOperation.Keep, StencilFlags.AllOn);
        }
    }
}
