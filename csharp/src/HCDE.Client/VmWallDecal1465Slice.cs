using System.Numerics;

namespace HCDE.Client;

/// <summary>Clips decals to wall fragments and prepares their static draw data.</summary>
public sealed class VmWallDecal1465Slice(VmWallDecal1465Slice.Host host)
{
    public enum WallType { Upper, Lower, Middle, FloorBlock, Mirror, Other }
    public enum Placement { Invalid, Upper, Lower, Middle }

    public sealed record Texture(int Id, float Width, float Height, float LeftOffset, float TopOffset);
    public sealed record Sector(double FloorTextureZ, double CeilingTextureZ);
    public sealed record Decal(int TextureId, Placement Placement, double Z, double LeftDistance,
        double ScaleX = 1, double ScaleY = 1, float Alpha = 1)
    {
        public bool Invisible { get; init; }
        public bool FlipX { get; init; }
        public bool FlipY { get; init; }
        public bool FullBright { get; init; }
        public Sector? MidClipSector { get; init; }
    }

    public readonly record struct Endpoint(float X, float Y, float Top, float Bottom);
    public readonly record struct Vertex(float X, float Y, float Z, float U, float V);
    public readonly record struct FlatVertex(float X, float Z, float Y, float U, float V,
        float LightU = 0, float LightV = 0, float LightIndex = -1);
    public readonly record struct Colormap(uint Light, uint Fade, byte Desaturation, byte BlendFactor, ushort FogDensity);
    public sealed record LightBand(Vector4 Plane, int LightLevel, Colormap Colormap, bool HasCaster);
    public sealed record Lighting(int Level, int Relative, int Extra, int DynamicIndex, Colormap Colormap,
        IReadOnlyList<LightBand>? LightBands = null);

    public sealed record Wall(WallType Type, Endpoint First, Endpoint Second, float LeftFraction, float RightFraction,
        int TexelLength, Sector Front, Sector? Back, Lighting Lighting)
    {
        public bool Masked { get; init; }
        public bool DontPegTop { get; init; }
        public bool DontPegBottom { get; init; }
    }

    public sealed record DrawDecal(Decal Source, Texture Texture, bool Mirror, int VertexIndex,
        IReadOnlyList<Vertex> Vertices, int LightLevel, int RelativeLight, int DynamicLightIndex, Colormap Colormap,
        float Alpha, float ZCenter, Sector Front, Vector3 Normal, IReadOnlyList<LightBand>? LightBands);

    public interface Host
    {
        bool NoColoredSpriteLighting { get; }
        Texture? FindTexture(int id);
        int UploadVertices(ReadOnlySpan<FlatVertex> vertices);
        void Submit(DrawDecal decal);
    }

    public void ProcessDecals(Wall? wall, IEnumerable<Decal>? decals, Func<Vector3> wallNormal)
    {
        if (wall is null || decals is null) return;
        using var items = decals.GetEnumerator();
        if (!items.MoveNext()) return;
        var normal = wallNormal();
        do
        {
            ProcessDecal(wall, items.Current, normal);
        } while (items.MoveNext());
    }

    public void ProcessDecal(Wall? wall, Decal decal, Vector3 normal)
    {
        if (wall is null || decal.Invisible || (wall.Type == WallType.FloorBlock && wall.Masked)) return;
        if (host.FindTexture(decal.TextureId) is not { } texture) return;
        var front = decal.MidClipSector ?? wall.Front;
        var origin = decal.Placement switch
        {
            Placement.Upper when wall.Type == WallType.Upper =>
                wall.DontPegTop ? front.CeilingTextureZ : wall.Back?.CeilingTextureZ,
            Placement.Lower when wall.Type == WallType.Lower =>
                wall.DontPegBottom ? front.CeilingTextureZ : wall.Back?.FloorTextureZ,
            Placement.Middle when wall.Type is not (WallType.Upper or WallType.Lower) =>
                wall.DontPegBottom ? front.FloorTextureZ : front.CeilingTextureZ,
            _ => null
        };
        if (origin is null) return;
        var z = (float)(decal.Z + origin.Value);

        var width = (float)(texture.Width * decal.ScaleX);
        var height = (float)(texture.Height * decal.ScaleY);
        var leftOffset = (float)(texture.LeftOffset * decal.ScaleX);
        var topOffset = (float)(texture.TopOffset * decal.ScaleY);
        var leftEdge = wall.LeftFraction * wall.TexelLength;
        var length = wall.RightFraction * wall.TexelLength - leftEdge;
        if (!float.IsFinite(width) || !float.IsFinite(height) || !float.IsFinite(length) ||
            !float.IsFinite(z) || !float.IsFinite(leftOffset) || !float.IsFinite(topOffset))
            throw new ArgumentException("Wall decal dimensions and offsets must be finite.", nameof(decal));
        if (!(width > 0 && height > 0 && length > 0)) return;
        var pixel = (float)(wall.TexelLength * decal.LeftDistance - (decal.FlipX ? width - leftOffset : leftOffset) - leftEdge);
        if (!float.IsFinite(pixel))
            throw new ArgumentException("Wall decal placement must be finite.", nameof(decal));
        var left = Math.Max(0, pixel);
        var right = Math.Min(length, pixel + width);
        if (right <= left) return;

        var unitX = (wall.Second.X - wall.First.X) / length;
        var unitY = (wall.Second.Y - wall.First.Y) / length;
        var x1 = wall.First.X + unitX * left;
        var y1 = wall.First.Y + unitY * left;
        var x2 = wall.First.X + unitX * right;
        var y2 = wall.First.Y + unitY * right;
        z += decal.FlipY ? height - topOffset : topOffset;
        var leftU = Math.Max(0, -pixel) / width;
        var rightU = (pixel + width > length ? length - pixel : width) / width;

        var lowerLeft = new Vertex(x1, y1, z - height, leftU, 1);
        var upperLeft = new Vertex(x1, y1, z, leftU, 0);
        var lowerRight = new Vertex(x2, y2, z - height, rightU, 1);
        var upperRight = new Vertex(x2, y2, z, rightU, 0);

        var topSlope = (wall.Second.Top - wall.First.Top) / length;
        var topLeft = wall.First.Top + topSlope * left;
        var topRight = wall.First.Top + topSlope * right;
        if (topLeft < lowerLeft.Z && topRight < lowerRight.Z) return;
        if (topLeft < upperLeft.Z || topRight < upperRight.Z)
        {
            upperLeft = upperLeft with { Z = topLeft, V = (z - topLeft) / (z - lowerLeft.Z) };
            upperRight = upperRight with { Z = topRight, V = (z - topRight) / (z - lowerRight.Z) };
        }

        var bottomSlope = (wall.Second.Bottom - wall.First.Bottom) / length;
        var bottomLeft = wall.First.Bottom + bottomSlope * left;
        var bottomRight = wall.First.Bottom + bottomSlope * right;
        if (bottomLeft > upperLeft.Z && bottomRight > upperRight.Z) return;
        if (bottomLeft > lowerLeft.Z || bottomRight > lowerRight.Z)
        {
            lowerLeft = ClipLowerVertex(lowerLeft, upperLeft, bottomLeft, z, height);
            lowerRight = ClipLowerVertex(lowerRight, upperRight, bottomRight, z, height);
        }

        Vertex[] vertices = [lowerLeft, upperLeft, lowerRight, upperRight];
        Span<FlatVertex> upload = stackalloc FlatVertex[4];
        for (var index = 0; index < vertices.Length; index++)
        {
            var vertex = vertices[index];
            vertex = vertex with { U = decal.FlipX ? 1 - vertex.U : vertex.U, V = decal.FlipY ? 1 - vertex.V : vertex.V };
            vertices[index] = vertex;
            upload[index] = new(vertex.X, vertex.Z, vertex.Y, vertex.U, vertex.V);
        }

        var light = wall.Lighting;
        var colormap = light.Colormap;
        if (host.NoColoredSpriteLighting)
            colormap = colormap with { Light = Decolorize(colormap.Light) };
        var indexInBuffer = host.UploadVertices(upload);
        host.Submit(new(decal, texture, wall.Type == WallType.Mirror, indexInBuffer, Array.AsReadOnly(vertices),
            decal.FullBright ? 255 : light.Level, decal.FullBright ? 0 : light.Relative + light.Extra,
            decal.FullBright ? -1 : light.DynamicIndex, colormap, decal.Alpha, z - height * .5f, front, normal,
            light.LightBands));
    }

    private static Vertex ClipLowerVertex(Vertex lower, Vertex upper, float bottom, float originalTop, float height)
    {
        var span = upper.Z - lower.Z;
        var v = span == 0 ? (originalTop - bottom) / height
            : (upper.Z - bottom) / span * (lower.V - upper.V) + upper.V;
        return lower with { Z = bottom, V = v };
    }

    internal static uint Decolorize(uint argb)
    {
        var sum = ((argb >> 16) & 255) + ((argb >> 8) & 255) + (argb & 255);
        var value = (255 * 3 + 2 * sum) / 9;
        return (argb & 0xff000000) | (value << 16) | (value << 8) | value;
    }
}
