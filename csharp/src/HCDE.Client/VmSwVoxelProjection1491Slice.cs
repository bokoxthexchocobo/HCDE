using System.Numerics;
using Render = HCDE.Client.VmSwSpriteStyle1481Slice;
using Table = HCDE.Client.VmSwDynamicColormap1476Slice.Table;

namespace HCDE.Client;

/// <summary>Projects visible voxel instances and submits their clipped draw requests.</summary>
public static class VmSwVoxelProjection1491Slice
{
    private const int FullbrightFlag = 0x0010;
    public enum WaterSide { Normal, AboveCeiling, BelowFloor }

    public readonly record struct Position(double X, double Y, double Z)
    {
        public Vector3 ToVector3() => new((float)X, (float)Y, (float)Z);
    }

    public readonly record struct Plane(double X, double Y, double Offset)
    {
        public double HeightAt(Position position) => X * position.X + Y * position.Y + Offset;
    }

    public sealed record HeightSector(Plane Floor, Plane Ceiling, bool FakeFloorOnly);
    public sealed record View(Position Position, double TanCos, double TanSin, double Sin, double Cos,
        double Yaw, double TicFraction, double FrameMilliseconds, int PortalId, int Left, int Right, bool Mirror);
    public sealed record Actor(object Sector, HeightSector? HeightSector, double FloorClip, double Yaw, bool Dropped,
        bool Bright, Render.Style Style, uint Fill, int Translation);
    public sealed record Voxel(object Data, double Scale, double PivotZ, int SizeZ, double AngleOffset,
        int DroppedSpin, int PlacedSpin, Position Offset);
    public sealed record Projection(Position Position, double ScaleX, double ScaleY, int RenderFlags, WaterSide WaterSide,
        object? FakeFloor, object? FakeCeiling, int LightLevel, bool Foggy, Table Colormap);
    public sealed record Lighting(double Depth, int Level, bool Foggy, Table Colormap, bool Fullbright,
        bool Invert, bool FadeToBlack);
    public sealed record Sprite(Voxel Voxel, int PortalId, int X1, int X2, int XScale, float YScale, float Depth,
        float InverseDepth, double FloorClip, double Angle, Vector3 CameraPosition, float CameraYaw,
        Vector3 Position, float Bottom, float Top, float DeltaX, float DeltaY, object Sector, HeightSector? HeightSector,
        WaterSide WaterSide, object? FakeFloor, object? FakeCeiling, int RenderFlags, bool Mirror, bool Foggy,
        Render.Style Style, float Alpha, uint Fill, int Translation, Render.Light Light);
    public sealed record DrawRequest(Sprite Sprite, int YScale, bool FindExtents,
        ReadOnlyMemory<short>? ClipTop, ReadOnlyMemory<short>? ClipBottom, int MinZ, int MaxZ);

    public interface Host
    {
        Render.Style AdditiveStyle { get; }
        double InterpolatedAlpha(Actor actor, double fraction);
        Table GetSpecialLights(uint color, uint fade, int desaturation);
        Render.Light SetColormap(Lighting lighting);
        bool SetStyle(Render.Style style, float alpha, int translation, uint fill, Render.Light light);
        (int X1, int X2) DrawVoxel(DrawRequest request);
        void Push(Sprite sprite);
    }

    public static void Project(Host host, View view, Actor actor, Voxel voxel, Projection projection)
    {
        var position = projection.Position;
        var dx = position.X - view.Position.X;
        var dy = position.Y - view.Position.Y;
        var depth = dx * view.TanCos + dy * view.TanSin;
        var horizontal = dx * view.Sin - dy * view.Cos;
        if (view.Mirror)
            horizontal = -horizontal;
        if (Math.Abs(horizontal / 128) > Math.Abs(depth))
            return;

        var xScale = projection.ScaleX * voxel.Scale;
        var yScale = projection.ScaleY * voxel.Scale;
        var top = position.Z + yScale * voxel.PivotZ - actor.FloorClip;
        var bottom = position.Z + yScale * (voxel.PivotZ - voxel.SizeZ);
        if (top <= bottom || IsBehindHeightSector(actor.HeightSector, projection.WaterSide, position, top, bottom))
            return;

        var spin = actor.Dropped ? voxel.DroppedSpin : voxel.PlacedSpin;
        var angle = actor.Yaw + voxel.AngleOffset - view.FrameMilliseconds * spin / 1000;
        var renderFlags = actor.Bright ? projection.RenderFlags | FullbrightFlag : projection.RenderFlags;
        var worldPosition = (position with { Z = position.Z - actor.FloorClip }).ToVector3() + voxel.Offset.ToVector3();
        var alpha = (float)host.InterpolatedAlpha(actor, view.TicFraction);

        var styleFlags = actor.Style.Flags;
        var invert = styleFlags.HasFlag(Render.Flags.InvertOverlay) ^ styleFlags.HasFlag(Render.Flags.InvertSource);
        var fadeToBlack = styleFlags.HasFlag(Render.Flags.FadeToBlack);
        var colormap = projection.Colormap;
        if (actor.Style == host.AdditiveStyle && colormap.Fade != 0)
            colormap = host.GetSpecialLights(colormap.Color, 0, colormap.Desaturation);
        var fullbright = !projection.Foggy && (renderFlags & FullbrightFlag) != 0;
        var light = host.SetColormap(new(depth, projection.LightLevel, projection.Foggy, colormap,
            fullbright, invert, fadeToBlack));

        var sprite = new Sprite(voxel, view.PortalId, view.Left, view.Right, ToFixed(xScale), (float)yScale,
            (float)depth, (float)(1 / depth), actor.FloorClip, angle, view.Position.ToVector3(), (float)view.Yaw,
            worldPosition, (float)bottom, (float)top, (float)dx, (float)dy, actor.Sector, actor.HeightSector,
            projection.WaterSide, projection.FakeFloor, projection.FakeCeiling, renderFlags, view.Mirror,
            projection.Foggy, actor.Style, alpha, actor.Fill, actor.Translation, light);
        if (!SetStyle(host, sprite))
            return;

        var (x1, x2) = host.DrawVoxel(new(sprite, ToFixed(sprite.YScale), true, null, null, 0, 0));
        if (x1 < x2)
            host.Push(sprite with { X1 = x1, X2 = x2 });
    }

    public static void RenderVoxel(Host host, Sprite sprite, ReadOnlyMemory<short>? clipTop,
        ReadOnlyMemory<short>? clipBottom, int minZ, int maxZ)
    {
        if (SetStyle(host, sprite))
            host.DrawVoxel(new(sprite, ToFixed(sprite.YScale), false, clipTop, clipBottom, minZ, maxZ));
    }

    private static bool IsBehindHeightSector(HeightSector? sector, WaterSide side,
        Position position, double top, double bottom)
    {
        if (sector is null)
            return false;

        return side switch
        {
            WaterSide.AboveCeiling => top < sector.Ceiling.HeightAt(position),
            WaterSide.BelowFloor => bottom >= sector.Floor.HeightAt(position),
            _ => top < sector.Floor.HeightAt(position)
                || (!sector.FakeFloorOnly && bottom >= sector.Ceiling.HeightAt(position))
        };
    }

    private static bool SetStyle(Host host, Sprite sprite)
        => host.SetStyle(sprite.Style, sprite.Alpha, sprite.Translation, sprite.Fill, sprite.Light);

    private static int ToFixed(double value) => (int)Math.Round(value * 65536);
}
