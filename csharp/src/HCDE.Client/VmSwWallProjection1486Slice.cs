using System.Numerics;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Wall = HCDE.Client.VmSwMaskedSprite1482Slice.Wall;

namespace HCDE.Client;

/// <summary>Projects software wall endpoints and silhouette clips into viewport columns.</summary>
public static class VmSwWallProjection1486Slice
{
    private const double TooCloseZ = 32.0 / (1 << 12);

    public enum Cull { Visible, OutsideAbove, OutsideBelow }

    public readonly record struct View(double Sin, double Cos, double TanSin, double TanCos,
        double CenterX, double CenterY, double InverseZScale, int Width, int Height, double Z);
    public readonly record struct Segment(Point First, Point Second, Point LineOrigin, Point LineDelta, bool ReverseSide);
    public readonly record struct Coords(Wall Projection, Vector2 Left, Vector2 Right);

    public static Coords? ProjectEndpoints(View view, Point first, Point second, bool mirrorX, Segment? segment = null)
    {
        var left = Rotate(view, first);
        var right = Rotate(view, second);
        if (mirrorX)
            (left, right) = (new(-right.X, right.Y), new(-left.X, left.Y));

        float screenLeft;
        float depthLeft;
        float uLeft;
        if (left.X >= -left.Y)
        {
            if (left.X > left.Y || left.Y == 0)
                return null;

            screenLeft = (float)(view.CenterX + left.X * view.CenterX / left.Y);
            depthLeft = left.Y;
            uLeft = 0;
        }
        else
        {
            var divisor = left.X - right.X - right.Y + left.Y;
            if (right.X < -right.Y || divisor == 0)
                return null;

            screenLeft = 0;
            uLeft = (left.X + left.Y) / divisor;
            depthLeft = left.Y + (right.Y - left.Y) * uLeft;
        }
        if (depthLeft < TooCloseZ)
            return null;

        float screenRight;
        float depthRight;
        float uRight;
        if (right.X <= right.Y)
        {
            if (right.X < -right.Y || right.Y == 0)
                return null;

            screenRight = (float)(view.CenterX + right.X * view.CenterX / right.Y);
            depthRight = right.Y;
            uRight = 1;
        }
        else
        {
            var divisor = right.Y - left.Y - right.X + left.X;
            if (left.X > left.Y || divisor == 0)
                return null;

            screenRight = view.Width;
            uRight = (left.X - left.Y) / divisor;
            depthRight = left.Y + (right.Y - left.Y) * uRight;
        }
        if (depthRight < TooCloseZ)
            return null;

        var firstColumn = unchecked((short)HalfUp(screenLeft));
        var lastColumn = unchecked((short)HalfUp(screenRight));
        if (lastColumn <= firstColumn)
            return null;

        if (segment is { } seg)
        {
            var projectionX = Math.Abs(seg.LineDelta.X) > Math.Abs(seg.LineDelta.Y);
            var begin = (float)LineFraction(seg.First);
            var end = (float)LineFraction(seg.Second);
            if (seg.ReverseSide)
            {
                begin = 1 - begin;
                end = 1 - end;
            }
            uLeft = begin + uLeft * (end - begin);
            uRight = begin + uRight * (end - begin);

            double LineFraction(Point point) => projectionX
                ? (point.X - seg.LineOrigin.X) / seg.LineDelta.X
                : (point.Y - seg.LineOrigin.Y) / seg.LineDelta.Y;
        }

        var width = screenRight - screenLeft;
        var fractionLeft = (firstColumn + 0.5f - screenLeft) / width;
        var fractionRight = (lastColumn + 0.5f - screenLeft) / width;
        var inverseLeft = 1f / depthLeft;
        var inverseRight = 1f / depthRight;
        var correctedLeft = 1f / (inverseLeft * (1 - fractionLeft) + inverseRight * fractionLeft);
        var correctedRight = 1f / (inverseLeft * (1 - fractionRight) + inverseRight * fractionRight);
        var nearU = uLeft * inverseLeft;
        var farU = uRight * inverseRight;
        uLeft = (nearU * (1 - fractionLeft) + farU * fractionLeft) * correctedLeft;
        uRight = (nearU * (1 - fractionRight) + farU * fractionRight) * correctedRight;
        return new Coords(new(firstColumn, lastColumn, correctedLeft, correctedRight, uLeft, uRight), left, right);
    }

    public static Cull ProjectHeight(View view, double z, Wall wall, Span<short> screenY) =>
        ProjectHeight(view, z, z, wall, screenY);

    public static Cull ProjectHeight(View view, double z1, double z2, Wall wall, Span<short> screenY)
    {
        var y1 = (float)(view.CenterY - z1 * view.InverseZScale / wall.Depth1);
        var y2 = (float)(view.CenterY - z2 * view.InverseZScale / wall.Depth2);
        if (wall.X2 < wall.X1)
            return Cull.Visible;

        var columns = screenY.Slice(wall.X1, wall.X2 - wall.X1);
        if (y1 < 0 && y2 < 0)
        {
            columns.Clear();
            return Cull.OutsideAbove;
        }
        if (y1 > view.Height && y2 > view.Height)
        {
            columns.Fill((short)view.Height);
            return Cull.OutsideBelow;
        }

        if (columns.IsEmpty)
            return Cull.Visible;

        var inverseWidth = 1f / columns.Length;
        var clamp = y1 < 0 || y2 < 0 || HalfUp(y1) > view.Height || HalfUp(y2) > view.Height;
        for (var index = 0; index < columns.Length; index++)
        {
            var fraction = index * inverseWidth;
            var y = HalfUp(y1 * (1 - fraction) + y2 * fraction);
            columns[index] = (short)(clamp ? Math.Clamp(y, 0, view.Height) : y);
        }
        return Cull.Visible;
    }

    public static Cull ProjectPlane(View view, Plane plane, Coords coords, Point first, Point second,
        bool mirrorX, Span<short> screenY)
    {
        var wall = coords.Projection;
        var inverseZ = -1.0 / plane.Normal.Z;
        if (plane.Normal.X == 0 && plane.Normal.Y == 0)
            return ProjectHeight(view, inverseZ * plane.D - view.Z, wall, screenY);

        var (left, right) = mirrorX ? (second, first) : (first, second);
        var l = coords.Left;
        var r = coords.Right;
        var leftDenominator = l.X - r.X + l.Y - r.Y;
        if (wall.X1 == 0 && leftDenominator != 0)
        {
            var fraction = (l.Y + l.X) / (double)leftDenominator;
            left = MoveToward(left, right, fraction, subtract: mirrorX);
        }

        var z1 = PlaneHeight(left);
        var z2 = z1;
        if (wall.X2 > wall.X1 + 1)
        {
            var rightDenominator = l.X - r.X - l.Y + r.Y;
            if (wall.X2 == view.Width && rightDenominator != 0)
            {
                var fraction = (r.Y - r.X) / (double)rightDenominator;
                right = MoveToward(right, mirrorX ? second : first, fraction, subtract: !mirrorX);
            }
            z2 = PlaneHeight(right);
        }
        return ProjectHeight(view, z1, z2, wall, screenY);

        double PlaneHeight(Point point) =>
            (plane.D + plane.Normal.X * point.X + plane.Normal.Y * point.Y) * inverseZ - view.Z;
    }

    public static void ClipTop(int start, int end, Span<short> screenY, ReadOnlySpan<short> ceiling)
    {
        for (var x = start; x < end; x++)
            screenY[x] = Math.Max(screenY[x], ceiling[x]);
    }

    public static void ClipBottom(int start, int end, Span<short> screenY, ReadOnlySpan<short> floor)
    {
        for (var x = start; x < end; x++)
            screenY[x] = Math.Min(screenY[x], floor[x]);
    }

    private static Point MoveToward(Point from, Point to, double fraction, bool subtract) => subtract
        ? new(from.X - fraction * (from.X - to.X), from.Y - fraction * (from.Y - to.Y), from.Z)
        : new(from.X + fraction * (to.X - from.X), from.Y + fraction * (to.Y - from.Y), from.Z);

    private static Vector2 Rotate(View view, Point point) => new(
        (float)(point.X * view.Sin - point.Y * view.Cos),
        (float)(point.X * view.TanCos + point.Y * view.TanSin));

    private static int HalfUp(float value) => (int)Math.Floor((double)value + 0.5);
}
