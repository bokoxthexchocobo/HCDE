using System.Numerics;
using HCDE.Gamedata;
using HCDE.Playsim;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Quad = HCDE.Client.VmHardwareDrawList1529Slice.Quad;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;
using Split = HCDE.Client.VmHardwareWallSplit1549Slice;
using Submission = HCDE.Client.VmHardwareWallSubmission1547Slice;
using Texture = HCDE.Client.VmHardwareWallTexture1550Slice;

namespace HCDE.Client;

/// <summary>Builds and clips the visible side walls of 3D floors.</summary>
public sealed class VmHardwareFloorWallBlocks1552Slice(Submission submission, Split splitter, VmHardwareFloorWallBlocks1552Slice.Host host)
{
    [Flags]
    public enum FloorFlags
    {
        Exists = 0x1, RenderSides = 0x4, Swimmable = 0x10, Translucent = 0x800, Fog = 0x1000,
        AllSides = 0x4000, InvertSides = 0x8000, UpperTexture = 0x20000, LowerTexture = 0x40000,
        Additive = 0x10000000, ThisInside = 0x40000000
    }

    public readonly record struct Bounds(Vector2 Top, Vector2 Bottom);
    public sealed record Part(Texture.Material? Material, Texture.Part Coordinates);
    public sealed record Floor(FloorFlags Flags, Plane Top, Plane Bottom, float TopTextureZ, byte Alpha, Part MasterMiddle);
    public sealed record Side(Part Upper, Part Lower, Texture.Part Middle, float TexelLength, bool ForceWorldPanning,
        bool IsFirst, IReadOnlyList<Texture.Lightmap?>? FirstLightmaps, IReadOnlyList<Texture.Lightmap?>? SecondLightmaps);
    public sealed record WallContext(Render.Wall Wall, Submission.Segment Segment, Point FirstVertex, Point SecondVertex,
        Side Side, VmDynLight1252 LightData, IReadOnlyList<Split.Band> FrontLights, IReadOnlyList<Split.Band>? SectionLights = null);

    public interface Host
    {
        bool FullbrightScene { get; }
        bool FrontIsSkybox { get; }
        int LightLevelOffset { get; }
        VmHwFlat1471Slice.PlaneLight GetTopPlaneLight(Floor floor);
    }

    public void BuildFFBlock(WallContext context, Floor floor, int index, Bounds bounds)
    {
        Render.Wall wall = context.Wall with { Type = Render.Kind.FloorBlock, Top = bounds.Top, Bottom = bounds.Bottom };
        Side side = context.Side;
        if ((floor.Flags & FloorFlags.Fog) != 0)
        {
            if (host.FullbrightScene)
                return;
            var light = host.GetTopPlaneLight(floor);
            wall = wall with
            {
                Map = new Colormap(light.Map.Fade, 0, 0, 0, 0),
                LightLevel = VmHwFlat1471Slice.RescaleLightLevel(light.Level, host.LightLevelOffset),
                Texture = null
            };
        }
        else
        {
            bool useSide = (floor.Flags & (FloorFlags.UpperTexture | FloorFlags.LowerTexture)) != 0;
            Part part = (floor.Flags & FloorFlags.UpperTexture) != 0 ? side.Upper
                : (floor.Flags & FloorFlags.LowerTexture) != 0 ? side.Lower : floor.MasterMiddle;
            if (part.Material is not Texture.Material material)
                return;
            var info = Texture.GetTexCoordInfo(material, part.Coordinates, side.ForceWorldPanning);
            float uOffset = useSide ? 0 : info.TextureOffset(floor.MasterMiddle.Coordinates.Offset.X);
            float u = info.U(uOffset + info.TextureOffset(side.Middle.Offset.X));
            float length = info.U(side.TexelLength);
            float leftU = u + length * wall.Coordinates.LeftFraction;
            float rightU = u + length * wall.Coordinates.RightFraction;
            float row = useSide ? 0 : info.RowOffset(floor.MasterMiddle.Coordinates.Offset.Y);
            row += info.RowOffset(side.Middle.Offset.Y) + floor.TopTextureZ;
            var uv = new Quad(new(leftU, info.V(row - bounds.Bottom.X)), new(leftU, info.V(row - bounds.Top.X)),
                new(rightU, info.V(row - bounds.Top.Y)), new(rightU, info.V(row - bounds.Bottom.Y)));

            var opposite = side.IsFirst ? side.SecondLightmaps : side.FirstLightmaps;
            Texture.Lightmap? map = opposite is not null && 4 + index < opposite.Count ? opposite[4 + index] : null;
            Quad source = map?.Uv ?? default;
            Quad lightUv = InterpolateLightmap(source, wall.Coordinates.LeftFraction, wall.Coordinates.RightFraction);
            wall = wall with
            {
                Texture = material.Texture, LightmapIndex = map?.Index ?? -1,
                Coordinates = wall.Coordinates with { Texture = uv, Lightmap = lightUv }
            };
            wall = Texture.CheckTexturePosition(wall, info, host.FrontIsSkybox);
        }

        bool translucent = (floor.Flags & (FloorFlags.Translucent | FloorFlags.Additive | FloorFlags.Fog)) != 0;
        if (translucent)
        {
            wall = wall with
            {
                Alpha = floor.Alpha / 255f,
                Style = (floor.Flags & FloorFlags.Additive) != 0
                    ? ActorRenderStyle.FromDehacked(DehackedRenderStyle.Add) : ActorRenderStyle.Translucent,
                Type = wall.Texture is null ? Render.Kind.Color : Render.Kind.Middle
            };
        }
        else
        {
            wall = wall with { Alpha = 1, Style = ActorRenderStyle.Normal };
        }

        var lights = context.SectionLights ?? context.FrontLights;
        if (lights.Count == 0 || host.FullbrightScene)
            submission.PutWall(wall, context.Segment, context.LightData, translucent);
        else
            splitter.SplitWall(wall, context.Segment, context.LightData, lights, translucent);
    }

    public void InverseFloors(WallContext context, IReadOnlyList<Floor> front, Bounds opening)
    {
        Vector2 top = opening.Top;
        for (int index = 0; index < front.Count; index++)
        {
            Floor floor = front[index];
            if (!RendersSide(floor) || (floor.Flags & (FloorFlags.InvertSides | FloorFlags.AllSides)) == 0)
                continue;
            Vector2 floorTop = GetPlanePos(context, floor.Top);
            Vector2 floorBottom = GetPlanePos(context, floor.Bottom);
            if (Above(floorBottom, top))
                continue;
            if (Above(floorTop, top))
                floorTop = top;
            if (Above(opening.Bottom, floorBottom))
                floorBottom = opening.Bottom;
            if (floorTop.X < floorBottom.X || floorTop.Y < floorBottom.Y)
                continue;
            BuildFFBlock(context, floor, index, new Bounds(floorTop, floorBottom));
            top = floorBottom;
            if (AtOrAbove(opening.Bottom, top))
                return;
        }
    }

    public void ClipFFloors(WallContext context, Floor floor, int index, IReadOnlyList<Floor> front, Bounds opening)
    {
        const FloorFlags Match = FloorFlags.Swimmable | FloorFlags.Translucent;
        Vector2 top = opening.Top;
        Vector2 bottom = opening.Bottom;
        foreach (Floor other in front)
        {
            if (!RendersSide(other) || (other.Flags & Match) != (floor.Flags & Match))
                continue;
            Vector2 otherTop = GetPlanePos(context, other.Top);
            if (Above(bottom, otherTop))
                break;
            Vector2 otherBottom = GetPlanePos(context, other.Bottom);
            if (Above(otherBottom, top))
                continue;
            if (AtOrAbove(otherTop, top))
            {
                if (AtOrAbove(bottom, otherBottom))
                    return;
                if (Above(otherBottom, bottom))
                    top = otherBottom;
            }
            else if (AtOrAbove(top, otherTop))
            {
                BuildFFBlock(context, floor, index, new Bounds(top, otherTop));
                if (AtOrAbove(bottom, otherBottom))
                    return;
                top = otherBottom;
            }
        }
        BuildFFBlock(context, floor, index, new Bounds(top, bottom));
    }

    public void DoFFloorBlocks(WallContext context, IReadOnlyList<Floor> front, IReadOnlyList<Floor> back,
        Bounds frontOpening, Bounds backOpening)
    {
        Vector2 top = Above(backOpening.Top, frontOpening.Top) ? frontOpening.Top : backOpening.Top;
        Vector2 bottom = Above(frontOpening.Bottom, backOpening.Bottom) ? frontOpening.Bottom : backOpening.Bottom;
        bool rendered = false;
        for (int index = 0; index < back.Count; index++)
        {
            Floor floor = back[index];
            if (!RendersSide(floor) || (floor.Flags & FloorFlags.InvertSides) != 0)
                continue;
            Vector2 floorTop = GetPlanePos(context, floor.Top);
            Vector2 floorBottom = GetPlanePos(context, floor.Bottom);
            if (!rendered && Above(floorBottom, top))
                continue;
            if (Above(floorTop, top))
                floorTop = top;
            if (Above(top, floorTop))
                InverseFloors(context, front, new Bounds(top, floorTop));

            var floorBounds = new Bounds(floorTop, floorBottom);
            if ((floor.Flags & (FloorFlags.Swimmable | FloorFlags.Translucent)) != 0)
                ClipFFloors(context, floor, index, front, floorBounds);
            else
                BuildFFBlock(context, floor, index, floorBounds);

            top = floorBottom;
            rendered = true;
            if (AtOrAbove(bottom, top))
                return;
        }
        if (front.Count != 0 && (top.X > bottom.X || top.Y > bottom.Y))
            InverseFloors(context, front, new Bounds(top, bottom));
    }

    public static Vector2 GetPlanePos(WallContext context, Plane plane) =>
        new((float)plane.HeightAt(context.FirstVertex), (float)plane.HeightAt(context.SecondVertex));

    private static bool RendersSide(Floor floor) =>
        (floor.Flags & (FloorFlags.Exists | FloorFlags.RenderSides | FloorFlags.ThisInside)) ==
        (FloorFlags.Exists | FloorFlags.RenderSides);

    private static bool Above(Vector2 a, Vector2 b) => a.X > b.X && a.Y > b.Y;
    private static bool AtOrAbove(Vector2 a, Vector2 b) => a.X >= b.X && a.Y >= b.Y;

    private static Quad InterpolateLightmap(Quad uv, float left, float right)
    {
        float topWidth = uv.UpperRight.X - uv.UpperLeft.X;
        float bottomWidth = uv.LowerRight.X - uv.LowerLeft.X;
        return new Quad(new(uv.LowerLeft.X + bottomWidth * left, uv.LowerLeft.Y),
            new(uv.UpperLeft.X + topWidth * left, uv.UpperLeft.Y),
            new(uv.UpperLeft.X + topWidth * right, uv.UpperRight.Y),
            new(uv.LowerLeft.X + bottomWidth * right, uv.LowerRight.Y));
    }
}
