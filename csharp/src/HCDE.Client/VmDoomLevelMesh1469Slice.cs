using System.Numerics;
using Sky = HCDE.Client.VmSkyPortal1461Slice;

namespace HCDE.Client;

/// <summary>Builds walls and subsector planes for the hardware level mesh.</summary>
public sealed class VmDoomLevelMesh1469Slice(int skyFlat, Func<int, bool> isTextureVisible)
{
    public enum SurfaceKind
    {
        Floor,
        Ceiling,
        MiddleWall,
        UpperWall,
        LowerWall
    }

    public sealed record Sector(Sky.PlaneEquation Floor, Sky.PlaneEquation Ceiling, int CeilingTexture)
    {
        public IReadOnlyList<Floor3D> Floors { get; init; } = [];
    }
    public sealed record Floor3D(Sector Model);
    public sealed record Side(int Index, Sector Sector, Sector LineFront, Sector? LineBack,
        Vector2 First, Vector2 Second, int UpperTexture, int LowerTexture);
    public sealed record Subsector(Sector? Sector, IReadOnlyList<Vector2> EdgeStarts);
    public sealed record Surface(
        SurfaceKind Kind,
        int TypeIndex,
        int VertexStart,
        int VertexCount,
        Sky.PlaneEquation Plane,
        Sector? Control,
        bool IsSky);
    public sealed record Mesh(
        IReadOnlyList<Vector3> Vertices,
        IReadOnlyList<Surface> Surfaces,
        IReadOnlyList<int> UvIndices,
        IReadOnlyList<int> Elements,
        IReadOnlyList<int> TriangleSurfaces);

    public Mesh Build(IReadOnlyList<Side> sides, IReadOnlyList<Subsector> subsectors)
    {
        var vertices = new List<Vector3>();
        var surfaces = new List<Surface>();
        foreach (var side in sides)
            CreateSideSurfaces(side, vertices, surfaces);
        for (var index = 0; index < subsectors.Count; index++)
        {
            var subsector = subsectors[index];
            if (subsector.EdgeStarts.Count < 3 || subsector.Sector is not { } sector) continue;
            AddPlanes(sector, is3DFloor: false);
            foreach (var floor in sector.Floors)
                AddPlanes(floor.Model, is3DFloor: true);

            void AddPlanes(Sector model, bool is3DFloor)
            {
                AddHorizontalSurface(subsector, model, index, is3DFloor, ceiling: false, vertices, surfaces);
                AddHorizontalSurface(subsector, model, index, is3DFloor, ceiling: true, vertices, surfaces);
            }
        }

        var uvIndices = new List<int>();
        var elements = new List<int>();
        var triangleSurfaces = new List<int>();
        for (var index = 0; index < surfaces.Count; index++)
        {
            var surface = surfaces[index];
            var start = surface.VertexStart;
            for (var local = 0; local < surface.VertexCount; local++)
                uvIndices.Add(local);
            if (surface.Kind is SurfaceKind.Floor or SurfaceKind.Ceiling)
            {
                for (var local = 2; local < surface.VertexCount; local++)
                    AddTriangle(start, start + local - 1, start + local);
            }
            else
            {
                AddTriangle(start, start + 1, start + 2);
                AddTriangle(start + 1, start + 2, start + 3, reverse: true);
            }

            void AddTriangle(int first, int second, int third, bool reverse = false)
            {
                if (IsDegenerate(vertices[first], vertices[second], vertices[third]))
                    return;
                elements.Add(reverse ? third : first);
                elements.Add(second);
                elements.Add(reverse ? first : third);
                triangleSurfaces.Add(index);
            }
        }
        return new(vertices.AsReadOnly(), surfaces.AsReadOnly(), uvIndices.AsReadOnly(),
            elements.AsReadOnly(), triangleSurfaces.AsReadOnly());
    }

    private void CreateSideSurfaces(Side side, List<Vector3> vertices, List<Surface> surfaces)
    {
        var front = side.Sector;
        var back = ReferenceEquals(front, side.LineFront) ? side.LineBack : side.LineFront;
        var a = side.First;
        var b = side.Second;
        var frontLow = Heights(front.Floor, a, b);
        var frontHigh = Heights(front.Ceiling, a, b);
        if (back is null)
        {
            AddWall(SurfaceKind.MiddleWall, a, b, frontLow, frontHigh);
            return;
        }

        foreach (var floor in front.Floors)
        {
            if (back.Floors.Any(other => ReferenceEquals(other, floor))) continue;
            var model = floor.Model;
            AddWall(SurfaceKind.MiddleWall, b, a, Heights(model.Floor, b, a), Heights(model.Ceiling, b, a), model);
        }

        var backLow = Heights(back.Floor, a, b);
        var backHigh = Heights(back.Ceiling, a, b);
        if (frontLow.X < backLow.X || frontLow.Y < backLow.Y)
        {
            if (isTextureVisible(side.LowerTexture))
                AddWall(SurfaceKind.LowerWall, a, b, frontLow, backLow);
        }
        if (frontHigh.X > backHigh.X || frontHigh.Y > backHigh.Y)
        {
            var sky = IsSky(front) && IsSky(back);
            if (sky || isTextureVisible(side.UpperTexture))
                AddWall(SurfaceKind.UpperWall, a, b, backHigh, frontHigh, sky: sky);
        }

        void AddWall(SurfaceKind kind, Vector2 left, Vector2 right, Vector2 low, Vector2 high,
            Sector? control = null, bool sky = false)
        {
            var start = vertices.Count;
            var v0 = new Vector3(left, low.X);
            var v1 = new Vector3(right, low.Y);
            var v2 = new Vector3(left, high.X);
            var v3 = new Vector3(right, high.Y);
            vertices.AddRange([v0, v1, v2, v3]);
            surfaces.Add(new(kind, side.Index, start, 4, ToWallPlane(v0, v1, v2), control, sky));
        }
    }

    private void AddHorizontalSurface(Subsector subsector, Sector sector, int typeIndex, bool is3DFloor,
        bool ceiling, List<Vector3> vertices, List<Surface> surfaces)
    {
        var plane = ceiling != is3DFloor ? sector.Ceiling : sector.Floor;
        if (is3DFloor)
            plane = new(new(-plane.Normal.X, -plane.Normal.Y, -plane.Normal.Z), -plane.D);
        var start = vertices.Count;
        var count = subsector.EdgeStarts.Count;
        for (var local = 0; local < count; local++)
        {
            var point = subsector.EdgeStarts[ceiling ? local : count - 1 - local];
            vertices.Add(new(point, HeightAt(plane, point)));
        }
        surfaces.Add(new(ceiling ? SurfaceKind.Ceiling : SurfaceKind.Floor, typeIndex, start, count, plane,
            is3DFloor ? sector : null, ceiling && IsSky(sector)));
    }

    private static bool IsDegenerate(Vector3 first, Vector3 second, Vector3 third)
    {
        var ax = second.X - first.X;
        var ay = second.Y - first.Y;
        var az = second.Z - first.Z;
        var bx = third.X - first.X;
        var by = third.Y - first.Y;
        var bz = third.Z - first.Z;
        var x = ay * bz - az * by;
        var y = az * bx - ax * bz;
        var z = ax * by - ay * bx;
        return x * x + y * y + z * z <= 1e-6f;
    }

    private static Sky.PlaneEquation ToWallPlane(Vector3 first, Vector3 second, Vector3 third)
    {
        var normal = Vector3.Cross(second - first, third - second);
        var length = Math.Sqrt(normal.X * normal.X + normal.Y * normal.Y + normal.Z * normal.Z);
        if (length != 0) normal *= (float)(1 / length);
        var distance = first.X * normal.X + first.Y * normal.Y + first.Z * normal.Z;
        return new(new(normal.X, normal.Y, normal.Z), distance);
    }

    private bool IsSky(Sector sector) => sector.CeilingTexture == skyFlat;

    private static Vector2 Heights(Sky.PlaneEquation plane, Vector2 a, Vector2 b) =>
        new(HeightAt(plane, a), HeightAt(plane, b));

    private static float HeightAt(Sky.PlaneEquation plane, Vector2 point) =>
        (float)((plane.D + plane.Normal.X * point.X + plane.Normal.Y * point.Y) * (-1.0 / plane.Normal.Z));
}
