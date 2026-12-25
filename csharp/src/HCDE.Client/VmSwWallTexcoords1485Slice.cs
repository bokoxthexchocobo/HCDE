using System.Numerics;
using Wall = HCDE.Client.VmSwMaskedSprite1482Slice.Wall;

namespace HCDE.Client;

/// <summary>Projects software wall texture coordinates and perspective gradients.</summary>
public static class VmSwWallTexcoords1485Slice
{
    private const int FracUnit = 1 << 16;

    public enum Tier { Top, Middle, Bottom }
    public readonly record struct View(double Z, double CenterY, double InverseZScale);
    public readonly record struct Sector(double FloorTextureZ, double CeilingTextureZ, bool SkyCeiling = false);
    public readonly record struct Texture(int Width, int Height, double ScaleX, double ScaleY, bool WorldPanning = false);
    public readonly record struct Mapping(double ScaleX, double ScaleY, double OffsetX, double OffsetY);
    public sealed record Side(double TexelLength, Mapping Top, Mapping Middle, Mapping Bottom,
        bool DontPegTop = false, bool DontPegBottom = false)
    {
        public Mapping Get(Tier tier) => tier switch
        {
            Tier.Top => Top,
            Tier.Middle => Middle,
            Tier.Bottom => Bottom,
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };
    }

    public readonly record struct Floor(Side Master, double CeilingTextureZ, bool UpperTexture, bool LowerTexture);
    public readonly record struct Coordinates(float StartX, Vector3 Origin, Vector3 StepX, Vector3 StepY);
    private readonly record struct Vertex(float X, float Y, float W, float U, float V);

    public static Coordinates ProjectTop(View view, Sector front, Sector back, Side side, Wall wall, Texture texture)
    {
        const Tier tier = Tier.Top;
        var scaleY = (float)GetYScale(side, texture, tier);
        var anchor = side.DontPegTop ? front.CeilingTextureZ : back.CeilingTextureZ;
        var textureMid = (anchor - view.Z) * scaleY;
        if ((scaleY >= 0 && !side.DontPegTop) || (scaleY < 0 && side.DontPegTop))
            textureMid += texture.Height;

        return ProjectTier(view, side, wall, texture, tier, textureMid, scaleY);
    }

    public static Coordinates ProjectMid(View view, Sector front, Side side, Wall wall, Texture texture)
    {
        return ProjectMiddle(view, front.FloorTextureZ, front.CeilingTextureZ, side, wall, texture);
    }

    public static Coordinates ProjectBottom(View view, Sector front, Sector back, Side side, Wall wall, Texture texture)
    {
        const Tier tier = Tier.Bottom;
        var frontLowerTop = front.SkyCeiling && back.SkyCeiling ? back.CeilingTextureZ : front.CeilingTextureZ;
        var scaleY = (float)GetYScale(side, texture, tier);
        var anchor = side.DontPegBottom ? frontLowerTop : back.FloorTextureZ;
        var textureMid = (anchor - view.Z) * scaleY;
        if (scaleY < 0 && !side.DontPegBottom)
            textureMid += texture.Height;

        return ProjectTier(view, side, wall, texture, tier, textureMid, scaleY);
    }

    public static Coordinates ProjectTranslucent(View view, Sector front, Sector back, Side side, Wall wall, Texture texture)
    {
        var floor = Math.Max(front.FloorTextureZ, back.FloorTextureZ);
        var ceiling = Math.Min(front.CeilingTextureZ, back.CeilingTextureZ);
        return ProjectMiddle(view, floor, ceiling, side, wall, texture);
    }

    public static Coordinates Project3DFloor(View view, Floor floor, Side side, Wall wall, Texture texture)
    {
        var scaledSide = floor.UpperTexture || floor.LowerTexture ? side : floor.Master;
        var scaledTier = floor.UpperTexture ? Tier.Top : floor.LowerTexture ? Tier.Bottom : Tier.Middle;
        var xScale = GetXScale(scaledSide, texture, scaledTier);
        var yScale = (float)GetYScale(scaledSide, texture, scaledTier);
        var row = side.Middle.OffsetY + floor.Master.Middle.OffsetY;
        var xOffset = Fixed(side.Middle.OffsetX + floor.Master.Middle.OffsetX);
        if (row < 0)
            row += texture.Height;

        var textureMid = (floor.CeilingTextureZ - view.Z) * yScale;
        if (texture.WorldPanning)
        {
            textureMid += row * yScale;
            xOffset = HalfUp(xOffset * xScale);
        }
        else
            textureMid += row;

        return Project(view, side.TexelLength * xScale, wall, texture, xOffset, textureMid, yScale, flipX: false);
    }

    private static Coordinates ProjectMiddle(View view, double floor, double ceiling, Side side, Wall wall, Texture texture)
    {
        var scaleY = (float)GetYScale(side, texture, Tier.Middle);
        var anchor = side.DontPegBottom ? floor : ceiling;
        var textureMid = (anchor - view.Z) * scaleY;
        if ((scaleY >= 0 && side.DontPegBottom) || (scaleY < 0 && !side.DontPegBottom))
            textureMid += texture.Height;
        return ProjectTier(view, side, wall, texture, Tier.Middle, textureMid, scaleY);
    }

    private static Coordinates ProjectTier(View view, Side side, Wall wall, Texture texture, Tier tier,
        double textureMid, float scaleY)
    {
        textureMid += GetRowOffset(side, texture, tier);
        var xOffset = GetXOffset(side, texture, tier);
        return Project(view, side.TexelLength * GetXScale(side, texture, tier), wall, texture,
            xOffset, textureMid, scaleY, flipX: false);
    }

    public static Coordinates Project(View view, double repeat, Wall wall, Texture texture, int xOffset,
        double textureMid, float scaleY, bool flipX)
    {
        float width = texture.Width;
        float height = texture.Height;
        var u1 = (float)((double)xOffset / FracUnit) / width;
        var u2 = (float)(u1 + repeat / width);
        if (repeat < 0)
        {
            u1 += 1;
            u2 += 1;
        }
        if (flipX)
        {
            u1 = 1 - u1;
            u2 = 1 - u2;
        }
        var v = (float)(textureMid / height);

        var left = new Vertex(wall.X1 + 0.5f, 0, wall.Depth1, u1 * (1 - wall.U1) + u2 * wall.U1, v);
        var right = new Vertex(wall.X2 + 0.5f, 0, wall.Depth2, u1 * (1 - wall.U2) + u2 * wall.U2, v);
        var lower = new Vertex(left.X, left.Y - 100, left.W, left.U, left.V + scaleY * 100 / height);
        left = ToScreen(left, view);
        right = ToScreen(right, view);
        lower = ToScreen(lower, view);

        var divisorX = (right.X - lower.X) * (left.Y - lower.Y) - (left.X - lower.X) * (right.Y - lower.Y);
        var divisorY = (left.X - lower.X) * (right.Y - lower.Y) - (right.X - lower.X) * (left.Y - lower.Y);
        var l = new Vector3(left.U, left.V, 1) * left.W;
        var r = new Vector3(right.U, right.V, 1) * right.W;
        var b = new Vector3(lower.U, lower.V, 1) * lower.W;
        var stepX = ((r - b) * (left.Y - lower.Y) - (l - b) * (right.Y - lower.Y)) / divisorX;
        var stepY = ((r - b) * (left.X - lower.X) - (l - b) * (right.X - lower.X)) / divisorY;
        return new(left.X, l, stepX, stepY);
    }

    public static double GetRowOffset(Side side, Texture texture, Tier tier)
    {
        var yScale = GetYScale(side, texture, tier);
        var offset = side.Get(tier).OffsetY;
        if (yScale >= 0)
        {
            var topAtTop = tier == Tier.Top ? side.DontPegTop : !side.DontPegBottom;
            if (offset < 0 && topAtTop)
                offset += texture.Height;
        }
        else
            offset = -offset;
        return texture.WorldPanning ? offset * yScale : offset;
    }

    public static int GetXOffset(Side side, Texture texture, Tier tier)
    {
        var value = Fixed(side.Get(tier).OffsetX);
        var xScale = GetXScale(side, texture, tier);
        if (texture.WorldPanning)
            value = HalfUp(value * xScale);
        return xScale < 0 ? -value : value;
    }

    public static double GetXScale(Side side, Texture texture, Tier tier) => texture.ScaleX * side.Get(tier).ScaleX;

    public static double GetYScale(Side side, Texture texture, Tier tier) => texture.ScaleY * side.Get(tier).ScaleY;

    private static Vertex ToScreen(Vertex vertex, View view)
    {
        var w = 1f / vertex.W;
        return vertex with { W = w, Y = (float)(view.CenterY - vertex.Y * w * view.InverseZScale) };
    }

    private static int Fixed(double value) => (int)Math.Round(value * FracUnit);

    private static int HalfUp(double value) => (int)Math.Floor(value + 0.5);
}
