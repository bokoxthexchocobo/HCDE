using System.Numerics;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Flat = HCDE.Client.VmHwFlat1470Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;

namespace HCDE.Client;

public sealed partial class VmHardwareRenderHacks1535Slice
{
    public sealed class GapLine(Lines.Vertex first, Lines.Vertex second)
    {
        public Lines.Vertex First { get; } = first;
        public Lines.Vertex Second { get; } = second;
        public uint? ValidCount { get; set; }
    }

    public readonly record struct FloodWall(Vector2 First, Vector2 Second, float Z1, float Z2);

    public static void CreateFloodStencilPoly(FloodWall wall, Span<Flat.Vertex> vertices)
    {
        vertices[0] = new(new(wall.First.X, wall.Z1, wall.First.Y), Vector2.Zero);
        vertices[1] = new(new(wall.First.X, wall.Z2, wall.First.Y), Vector2.Zero);
        vertices[2] = new(new(wall.Second.X, wall.Z1, wall.Second.Y), Vector2.Zero);
        vertices[3] = new(new(wall.Second.X, wall.Z2, wall.Second.Y), Vector2.Zero);
    }

    public static void CreateFloodPoly(FloodWall wall, Projection.Point viewpoint, float height, Span<Flat.Vertex> vertices)
    {
        var origin = new Vector2((float)viewpoint.X, (float)viewpoint.Y);
        var viewZ = (float)viewpoint.Z;
        var firstHeightFactor = (height - viewZ) / (wall.Z1 - viewZ);
        var secondHeightFactor = (height - viewZ) / (wall.Z2 - viewZ);
        vertices[0] = Project(wall.First, firstHeightFactor);
        vertices[1] = Project(wall.First, secondHeightFactor);
        vertices[2] = Project(wall.Second, firstHeightFactor);
        vertices[3] = Project(wall.Second, secondHeightFactor);

        Flat.Vertex Project(Vector2 point, float factor)
        {
            var projected = origin + factor * (point - origin);
            return new(new(projected.X, height, projected.Y), new(projected.X / 64, -projected.Y / 64));
        }
    }

    public void PrepareUpperGap(Draw.DrawInfo info, Segment segment, int skyFlat) =>
        PrepareGap(info, segment, skyFlat, ceiling: true);

    public void PrepareLowerGap(Draw.DrawInfo info, Segment segment, int skyFlat) =>
        PrepareGap(info, segment, skyFlat, ceiling: false);

    public uint PrepareUnhandledMissingTextures(Draw.DrawInfo info, uint validCount, int skyFlat, bool noTextureFill)
    {
        if (!noTextureFill)
        {
            validCount++;
            PrepareSide(info.MissingUpperSegments, info.MissingUpperTextures, ceiling: true);
            validCount++;
            PrepareSide(info.MissingLowerSegments, info.MissingLowerTextures, ceiling: false);
        }
        info.MissingUpperTextures.Clear();
        info.MissingLowerTextures.Clear();
        info.MissingUpperSegments.Clear();
        info.MissingLowerSegments.Clear();
        return validCount;

        void PrepareSide(List<MissingSegment> segments, List<MissingTexture> textures, bool ceiling)
        {
            var viewZ = info.Viewpoint.Projection.Position.Z;
            for (var index = segments.Count - 1; index >= 0; index--)
            {
                var entry = segments[index];
                if (entry.TextureIndex >= 0 && textures[entry.TextureIndex].Segment is null)
                    continue;
                var segment = entry.Segment;
                if (segment.Line is not { } line || segment.Back is not { } back || line.ValidCount == validCount)
                    continue;
                line.ValidCount = validCount;

                var frontHeight = Surface(segment.Front.Geometry, ceiling).TextureZ;
                if (ceiling ? frontHeight < viewZ : frontHeight > viewZ)
                    continue;
                if (ceiling && segment.PartnerSubsector is { Degenerate: true })
                    continue;
                if (back.IsTransparentDoor || Surface(back.Geometry, ceiling).Texture == skyFlat ||
                    (ceiling ? back.HasCeilingPortal : back.HasFloorPortal))
                    continue;

                if (ceiling)
                    PrepareUpperGap(info, segment, skyFlat);
                else
                    PrepareLowerGap(info, segment, skyFlat);
            }
        }
    }

    private void PrepareGap(Draw.DrawInfo info, Segment segment, int skyFlat, bool ceiling)
    {
        if (segment.Line is not { } line || segment.Back is not { } back)
            return;
        var frontSector = fakeFlat.GetSector(segment.Front.Geometry, info.Area);
        var backSector = fakeFlat.GetSector(back.Geometry, info.Area, back: true);
        var backSurface = Surface(backSector, ceiling);
        var point = new VmSkyPortal1461Slice.Point(segment.First.X, segment.First.Y, 0);
        var backHeight = backSurface.Plane.HeightAt(point);
        var frontHeight = Surface(frontSector, ceiling).Plane.HeightAt(point);
        var view = info.Viewpoint.Projection.Position;
        if (backSurface.Texture == skyFlat || (ceiling ? backHeight < view.Z : backSurface.TextureZ > view.Z))
            return;

        var first = segment.FrontSide ? line.First : line.Second;
        var second = segment.FrontSide ? line.Second : line.First;
        var gap = new FloodWall(new((float)first.X, (float)first.Y), new((float)second.X, (float)second.Y),
            (float)(ceiling ? frontHeight : backHeight), (float)(ceiling ? backHeight : frontHeight));
        Span<Flat.Vertex> vertices = stackalloc Flat.Vertex[8];
        CreateFloodStencilPoly(gap, vertices[..4]);
        CreateFloodPoly(gap, view, (float)backHeight, vertices[4..]);

        var start = host.AllocateVertices(vertices);
        var slots = ceiling ? info.FloodCeilings : info.FloodFloors;
        slots.TryGetValue(backSector.Id, out var next);
        slots[backSector.Id] = new(segment, start, next);
    }
}
