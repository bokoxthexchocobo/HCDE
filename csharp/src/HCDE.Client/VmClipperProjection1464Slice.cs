using System.Runtime.Intrinsics.X86;

namespace HCDE.Client;

/// <summary>Perspective and orthographic pseudoangles for BSP visibility checks.</summary>
public sealed class VmClipperProjection1464Slice(VmVisibilityClipper1463Slice clipper)
{
    public readonly record struct Point(double X, double Y, double Z);
    public readonly record struct Box(double Top, double Bottom, double Left, double Right);
    public sealed record View(Point Position, Point OffsetPosition, double Yaw, double Pitch,
        double YawCos, double YawSin, double PitchCos, double PitchSin)
    {
        public bool Orthographic { get; init; }
        public bool Radar { get; init; }
        public double CameraOffsetLength { get; init; }
        public double CameraZ { get; init; }
        public uint FrustumAngle { get; init; }
        public double FieldOfView { get; init; }
        public double ScreenProjectionX { get; init; }
        public double ScreenProjection { get; init; }
    }

    private const uint HalfTurn = 0x80000000;
    private const double FixedScale = 0x40000000;
    private const double RadiansPerDegree = Math.PI / 180;
    private static readonly byte[,] BoxCorners =
    {
        { 3, 0, 2, 1 }, { 3, 0, 2, 0 }, { 3, 1, 2, 0 }, { 0, 0, 0, 0 },
        { 2, 0, 2, 1 }, { 0, 0, 0, 0 }, { 3, 1, 3, 0 }, { 0, 0, 0, 0 },
        { 2, 0, 3, 1 }, { 2, 1, 3, 1 }, { 2, 1, 3, 0 }
    };

    public bool SinglePrecisionPitch { get; init; } = Sse2.IsSupported;

    public static uint AngleToPseudo(uint angle)
    {
        var radians = angle * Math.PI / HalfTurn;
        return DirectionToPseudo(Math.Cos(radians), Math.Sin(radians));
    }

    public static uint PitchToPseudo(double pitch) => AngleToPseudo(BinaryAngle(90 - pitch));

    public uint PointToPseudoAngle(View view, double x, double y)
    {
        var origin = view.Radar ? view.OffsetPosition : view.Position;
        var dx = x - origin.X;
        var dy = y - origin.Y;
        if (dx == 0 && dy == 0) return 0;
        return view.Orthographic && !view.Radar ? PointToOrthoAngle(view, x, y) : DirectionToPseudo(dx, dy);
    }

    public uint PointToPseudoPitch(View view, double x, double y, double z)
    {
        var dx = x - view.Position.X;
        var dy = y - view.Position.Y;
        var dz = z - view.Position.Z;
        if (dx == 0 && dy == 0 && dz == 0) return 0;
        if (view.Orthographic) return PointToOrthoPitch(view, x, y, z);
        double result;
        if (SinglePrecisionPitch)
        {
            var fx = (float)dx;
            var fy = (float)dy;
            var fz = (float)dz;
            result = fz / (MathF.Sqrt(fx * fx + fy * fy) + MathF.Abs(fz));
        }
        else
        {
            result = dz / (Math.Sqrt(dx * dx + dy * dy) + Math.Abs(dz));
        }
        if (dx * view.YawCos + dy * view.YawSin <= 0)
            result = 2 - result;
        return Fixed(result + 1);
    }

    private static uint PointToOrthoAngle(View view, double x, double y)
    {
        var yaw = BinaryAngle(view.Yaw);
        if (view.CameraOffsetLength == 0) return AngleToPseudo(yaw);
        var dx = x - view.OffsetPosition.X;
        var dy = y - view.OffsetPosition.Y;
        var delta = view.Yaw * RadiansPerDegree - Math.Atan2(dy, dx);
        var projected = Math.Sqrt(dx * dx + dy * dy) * Math.Sin(delta) * view.ScreenProjectionX;
        if (Math.Abs(projected) < 1.13)
            return AngleToPseudo(unchecked((uint)(long)(yaw - projected * .5 * view.FrustumAngle)));
        return AngleToPseudo(unchecked(projected > 0 ? yaw - view.FrustumAngle : yaw + view.FrustumAngle));
    }

    private static uint PointToOrthoPitch(View view, double x, double y, double z)
    {
        if (view.CameraOffsetLength <= 0) return PitchToPseudo(view.Pitch);
        var dx = x - view.OffsetPosition.X;
        var dy = y - view.OffsetPosition.Y;
        var dz = z - view.OffsetPosition.Z;
        var delta = view.Yaw * RadiansPerDegree - Math.Atan2(dy, dx);
        var projected = (view.PitchSin * Math.Sqrt(dx * dx + dy * dy) * Math.Cos(delta) + view.PitchCos * dz)
            * view.ScreenProjection;
        var pitch = Math.Abs(projected) <= 1.5
            ? view.Pitch - projected * .5 * view.FieldOfView
            : view.Pitch + .75 * view.FieldOfView * (projected > 0 ? -1 : 1);
        return PitchToPseudo(pitch);
    }

    public bool CheckBox(View view, Box box)
    {
        var position = view.Position;
        var column = position.X <= box.Left ? 0 : position.X < box.Right ? 1 : 2;
        var row = position.Y >= box.Top ? 0 : position.Y > box.Bottom ? 4 : 8;
        var index = column + row;
        if (index == 5) return true;
        Span<double> edges = [box.Top, box.Bottom, box.Left, box.Right];
        int x1 = BoxCorners[index, 0], y1 = BoxCorners[index, 1];
        int x2 = BoxCorners[index, 2], y2 = BoxCorners[index, 3];
        var first = PointToPseudoAngle(view, edges[x1], edges[y1]);
        var second = PointToPseudoAngle(view, edges[x2], edges[y2]);
        if (view.Orthographic)
        {
            if (first != second) return true;
            if (index is 0 or 10 && first != PointToPseudoAngle(view, edges[x2], edges[y1])) return true;
            if (index is 2 or 8 && first != PointToPseudoAngle(view, edges[x1], edges[y2])) return true;
        }
        return clipper.IsVisible(second, first);
    }

    public bool CheckBoxOrthoPitch(View view, Box box)
    {
        if (!view.Orthographic) return true;
        var padding = 1 / view.ScreenProjection / view.PitchCos;
        if (!double.IsFinite(padding)) return true;
        var low = view.CameraZ - padding;
        var high = low + 2 * padding;
        var min = PointToPseudoPitch(view, box.Left, box.Top, low);
        var max = PointToPseudoPitch(view, box.Left, box.Top, high);
        Span<double> ys = [box.Top, box.Bottom];
        Span<double> xs = [box.Left, box.Right];
        foreach (var y in ys)
        {
            foreach (var x in xs)
            {
                var a = PointToPseudoPitch(view, x, y, low);
                if (unchecked(min - a) < HalfTurn) min = a;
                var b = PointToPseudoPitch(view, x, y, high);
                if (unchecked(b - max) < HalfTurn) max = b;
            }
        }
        return min != max;
    }

    private static uint DirectionToPseudo(double x, double y)
    {
        var ratio = y / (Math.Abs(x) + Math.Abs(y));
        return Fixed(x < 0 ? 2 - ratio : ratio);
    }

    private static uint BinaryAngle(double degrees) =>
        unchecked((uint)(long)Math.Round(degrees * (FixedScale / 90), MidpointRounding.ToEven));

    private static uint Fixed(double value) =>
        unchecked((uint)(long)Math.Round(value * FixedScale, MidpointRounding.ToEven));
}
