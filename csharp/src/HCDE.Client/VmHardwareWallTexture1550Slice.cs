using System.Numerics;
using HCDE.Playsim;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Quad = HCDE.Client.VmHardwareDrawList1529Slice.Quad;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;
using Split = HCDE.Client.VmHardwareWallSplit1549Slice;
using Submission = HCDE.Client.VmHardwareWallSubmission1547Slice;
using Portals = HCDE.Client.VmHardwareWallPortal1548Slice;

namespace HCDE.Client;

/// <summary>Builds hardware wall quads, applies texture pegging, and submits the visible surface.</summary>
public sealed class VmHardwareWallTexture1550Slice(Submission submission, Split splitter, Portals portals)
{
    private const int ClampU = 1;
    private const int ClampV = 2;

    public sealed record Material(Render.Texture Texture, int TexelWidth, int TexelHeight,
        Vector2 Scale, bool HardwareCanvas = false, bool WorldPanning = false);
    public readonly record struct TextureInfo(float Width, float Height, Vector2 Scale, bool WorldPanning, bool HardwareCanvas)
    {
        public float U(float value) => value / Width;
        public float V(float value) => value / Height;
        public float TextureOffset(float offset) => WorldPanning ? offset : offset / MathF.Abs(Scale.X);
        public float RowOffset(float offset) => WorldPanning ? offset : offset / MathF.Abs(Scale.Y);
    }

    public readonly record struct Part(Vector2 Scale, Vector2 Offset);
    public readonly record struct Lightmap(int Index, Quad Uv);
    public sealed record Side(float TexelLength, Part Top, Part Middle, Part Bottom, bool ForceWorldPanning,
        IReadOnlyList<Lightmap?>? Lightmaps);
    public sealed record Surface(Vector2 Top, Vector2 Bottom, float CeilingReference, float FloorReference,
        bool Peg, float VerticalOffset, float Skew);
    public sealed record Scene(bool FrontIsSkybox, bool Fullbright, bool MirrorsEnabled, bool DisableMirrors,
        object? MirrorLine, IReadOnlyList<Split.Band> FrontLights, IReadOnlyList<Split.Band>? SectionLights = null);

    public void DoTexture(Render.Wall wall, Submission.Segment segment, VmDynLight1252 lights, Render.Kind kind,
        Material material, Side side, Surface surface, Scene scene)
    {
        if (surface.Top.X <= surface.Bottom.X && surface.Top.Y <= surface.Bottom.Y)
            return;

        Part part = kind switch
        {
            Render.Kind.Top => side.Top,
            Render.Kind.Bottom => side.Bottom,
            _ => side.Middle
        };
        TextureInfo info = GetTexCoordInfo(material, part, side.ForceWorldPanning);
        Lightmap? lightmap = null;
        int lightmapSlot = (int)kind - (int)Render.Kind.Top;
        if (kind is >= Render.Kind.Top and <= Render.Kind.Bottom && side.Lightmaps is { } maps && lightmapSlot < maps.Count)
            lightmap = maps[lightmapSlot];

        float reference = surface.CeilingReference + info.RowOffset(part.Offset.Y);
        if (surface.Peg)
            reference += info.Height - (surface.CeilingReference - surface.FloorReference) - surface.VerticalOffset;
        var projected = SetWallCoordinates(wall with { Type = kind, Texture = material.Texture }, info, side.TexelLength,
            lightmap, surface.Top, surface.Bottom, reference, part.Offset.X, surface.Skew);
        if (kind == Render.Kind.SingleSided && scene.MirrorLine is { } line && scene.MirrorsEnabled && !scene.DisableMirrors)
        {
            portals.PutPortal(projected, Portals.Kind.Mirror, new Portals.Source(MirrorLine: line));
            return;
        }

        projected = CheckTexturePosition(projected, info, scene.FrontIsSkybox);
        var bands = scene.SectionLights ?? scene.FrontLights;
        if (bands.Count == 0 || scene.Fullbright)
            submission.PutWall(projected, segment, lights, false);
        else
            splitter.SplitWall(projected, segment, lights, bands, false);
    }

    public static TextureInfo GetTexCoordInfo(Material material, Part part, bool forceWorldPanning)
    {
        Vector2 scale = part.Scale * material.Scale;
        float width = part.Scale.X == 1
            ? MathF.Floor(material.Texture.DisplayWidth + 0.5f)
            : MathF.Ceiling(material.TexelWidth / scale.X);
        float height = part.Scale.Y == 1
            ? MathF.Floor(material.Texture.DisplayHeight + 0.5f)
            : MathF.Ceiling(material.TexelHeight / scale.Y);
        if (material.HardwareCanvas)
        {
            scale.Y = -scale.Y;
            height = -height;
        }
        return new TextureInfo(width, height, scale, material.WorldPanning || forceWorldPanning, material.HardwareCanvas);
    }

    public static Render.Wall SetWallCoordinates(Render.Wall wall, TextureInfo? texture, float? sideLength, Lightmap? lightmap,
        Vector2 top, Vector2 bottom, float textureTop, float textureOffset, float skew)
    {
        Point start = wall.Start;
        Point end = wall.End;
        float left = wall.Coordinates.LeftFraction;
        float right = wall.Coordinates.RightFraction;
        float textureU = 0;
        float lengthU = 0;
        if (wall.Texture is null)
            texture = null;
        if (texture is TextureInfo info)
        {
            float length = sideLength ?? Vector2.Distance(new((float)start.X, (float)start.Y), new((float)end.X, (float)end.Y));
            textureU = info.U(info.TextureOffset(textureOffset));
            lengthU = info.U(length);
        }

        Quad source = lightmap?.Uv ?? default;
        Quad uv = wall.Coordinates.Texture;
        float lightTopLeft = source.UpperLeft.Y;
        float lightBottomLeft = source.LowerLeft.Y;
        float lightTopRight = source.UpperRight.Y;
        float lightBottomRight = source.LowerRight.Y;
        float topDelta = top.Y - top.X;
        float bottomDelta = bottom.Y - bottom.X;
        if (top.X < bottom.X)
        {
            left = (bottom.X - top.X) / (topDelta - bottomDelta);
            start = InterpolatePoint(start, end, left);
            top.X += left * topDelta;
            bottom.X = top.X;
            lightTopLeft += left * (source.UpperRight.Y - source.UpperLeft.Y);
            lightBottomLeft += left * (source.LowerRight.Y - source.LowerLeft.Y);
        }
        if (top.Y < bottom.Y)
        {
            right = (bottom.X - top.X) / (topDelta - bottomDelta);
            end = InterpolatePoint(start, end, right);
            top.Y = top.X + right * topDelta;
            bottom.Y = top.Y;
            lightTopRight += right * (source.UpperRight.Y - source.UpperLeft.Y);
            lightBottomRight += right * (source.LowerRight.Y - source.LowerLeft.Y);
        }

        Vector2 topV = new(uv.UpperLeft.Y, uv.UpperRight.Y);
        Vector2 bottomV = new(uv.LowerLeft.Y, uv.LowerRight.Y);
        if (texture is TextureInfo mapped)
        {
            topV = new Vector2(mapped.V(-top.X + textureTop), mapped.V(-top.Y + textureTop + skew));
            bottomV = new Vector2(mapped.V(-bottom.X + textureTop), mapped.V(-bottom.Y + textureTop + skew));
            bool clamp = wall.ClampY || (wall.MaterialClamp & ClampV) != 0;
            if (mapped.HardwareCanvas || (clamp && (topV.X > bottomV.X || topV.Y > bottomV.Y)))
            {
                topV += Vector2.One;
                bottomV += Vector2.One;
            }
        }
        float leftU = textureU + lengthU * left;
        float rightU = textureU + lengthU * right;
        uv = new Quad(new(leftU, bottomV.X), new(leftU, topV.X), new(rightU, topV.Y), new(rightU, bottomV.Y));
        var lightUv = new Quad(
            new(Lerp(source.LowerLeft.X, source.LowerRight.X, left), lightBottomLeft),
            new(Lerp(source.UpperLeft.X, source.UpperRight.X, left), lightTopLeft),
            new(Lerp(source.UpperLeft.X, source.UpperRight.X, right), lightTopRight),
            new(Lerp(source.LowerLeft.X, source.LowerRight.X, right), lightBottomRight));
        return wall with
        {
            Start = start, End = end, Top = top, Bottom = bottom, LightmapIndex = lightmap?.Index ?? -1,
            Coordinates = wall.Coordinates with { LeftFraction = left, RightFraction = right, Texture = uv, Lightmap = lightUv }
        };
    }

    public static Render.Wall CheckTexturePosition(Render.Wall wall, TextureInfo info, bool frontIsSkybox)
    {
        if (info.HardwareCanvas)
            return wall;

        Quad uv = wall.Coordinates.Texture;
        float vOffset = MathF.Floor(info.Scale.Y > 0
            ? MathF.Min(uv.UpperLeft.Y, uv.UpperRight.Y)
            : MathF.Min(uv.LowerLeft.Y, uv.LowerRight.Y));
        float uOffset = frontIsSkybox ? MathF.Floor(uv.UpperLeft.X) : 0;
        Vector2 offset = new(uOffset, vOffset);
        uv = new Quad(uv.LowerLeft - offset, uv.UpperLeft - offset, uv.UpperRight - offset, uv.LowerRight - offset);
        bool clampY = info.Scale.Y > 0
            ? CanClamp(uv.UpperLeft.Y, uv.UpperRight.Y, uv.LowerLeft.Y, uv.LowerRight.Y)
            : CanClamp(uv.LowerLeft.Y, uv.LowerRight.Y, uv.UpperLeft.Y, uv.UpperRight.Y);
        bool clampX = frontIsSkybox && CanClamp(uv.UpperLeft.X, uv.LowerLeft.X, uv.UpperRight.X, uv.LowerRight.X);
        return wall with
        {
            MaterialClamp = wall.MaterialClamp | (clampX ? ClampU : 0) | (clampY ? ClampV : 0),
            ClampY = wall.ClampY || clampY,
            Coordinates = wall.Coordinates with { Texture = uv }
        };
    }

    private static bool CanClamp(float first, float second, float oppositeFirst, float oppositeSecond) =>
        (first == 0 && second == 0 && oppositeFirst <= 1 && oppositeSecond <= 1) ||
        (first >= 0 && second >= 0 && oppositeFirst == 1 && oppositeSecond == 1);

    private static Point InterpolatePoint(Point start, Point end, float fraction) =>
        new(Lerp((float)start.X, (float)end.X, fraction), Lerp((float)start.Y, (float)end.Y, fraction), start.Z);

    private static float Lerp(float first, float second, float fraction) => first + fraction * (second - first);
}
