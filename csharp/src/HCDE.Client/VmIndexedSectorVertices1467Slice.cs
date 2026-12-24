using Sky = HCDE.Client.VmSkyPortal1461Slice;
using Vertex = HCDE.Client.VmWallDecal1465Slice.FlatVertex;

namespace HCDE.Client;

/// <summary>Indexed hardware floor and ceiling vertices and their sector bindings.</summary>
public sealed class VmIndexedSectorVertices1467Slice(int pipelineCount)
{
    public enum Side { Floor, Ceiling }

    public readonly record struct Point(double X, double Y);
    public readonly record struct LightUv(float U, float V);
    public sealed record Lightmap(int Index, IReadOnlyList<LightUv> Coordinates);
    public sealed record Topology(IReadOnlyList<Point> Vertices, IReadOnlyList<int> Indices);
    public sealed record Subsector(IReadOnlyList<Point> Vertices,
        IReadOnlyDictionary<(Side Plane, int Slot), Lightmap> Lightmaps);

    public sealed class PlaneState(Sky.PlaneEquation equation, double textureZ)
    {
        public Sky.PlaneEquation Equation { get; private set; } = equation;
        public double TextureZ { get; private set; } = textureZ;
        public int VertexStart { get; internal set; }
        public int VertexCount { get; internal set; }
        public int IndexStart { get; internal set; }
        public IReadOnlyList<double> PipelineHeights { get; internal set; } = [];

        public void SetGeometry(Sky.PlaneEquation updatedEquation, double updatedTextureZ)
        {
            Equation = updatedEquation;
            TextureZ = updatedTextureZ;
        }
    }

    public sealed class Sector(PlaneState floor, PlaneState ceiling, Topology topology)
    {
        private readonly int[] fakeIndexStarts = new int[2];
        public PlaneState Floor { get; } = floor;
        public PlaneState Ceiling { get; } = ceiling;
        public Topology Topology { get; internal set; } = topology;
        public bool TransparentDoor { get; init; }
        public bool HasLightmaps { get; init; }
        public IReadOnlyList<Subsector> Subsectors { get; init; } = [];
        public IReadOnlyList<Sector> HeightDependents { get; init; } = [];
        public IReadOnlyList<Sector> AttachedFloorSectors { get; init; } = [];
        public IReadOnlyList<Floor3D> Floors { get; init; } = [];
        public int IndexCount { get; internal set; }
        public int GetFakeIndexStart(Side side) => fakeIndexStarts[(int)side];
        internal void SetFakeIndexStart(Side side, int start) => fakeIndexStarts[(int)side] = start;
    }

    public sealed class FloorPlane(Sector model, Side side)
    {
        public Sector Model { get; } = model;
        public Side Side { get; } = side;
        public int IndexStart { get; internal set; } = -1;
    }

    public sealed record Floor3D(Sector Model, FloorPlane Top, FloorPlane Bottom, bool RenderPlanes, bool Inside = false);

    private readonly List<Vertex> vertices = [];
    private readonly List<uint> indices = [];

    public IReadOnlyList<Vertex> Vertices => vertices.AsReadOnly();
    public IReadOnlyList<uint> Indices => indices.AsReadOnly();

    internal void Reset(ReadOnlySpan<Vertex> reserved)
    {
        vertices.Clear();
        foreach (var vertex in reserved) vertices.Add(vertex);
        indices.Clear();
    }

    internal Span<Vertex> VertexSpan => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vertices);
    internal ReadOnlySpan<uint> IndexSpan => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(indices);

    public int AppendPlane(Sector sector, Side side)
    {
        var plane = side == Side.Floor ? sector.Floor : sector.Ceiling;
        plane.VertexStart = vertices.Count;
        var heights = new double[pipelineCount];
        Array.Fill(heights, plane.TextureZ);
        plane.PipelineHeights = Array.AsReadOnly(heights);
        sector.IndexCount = sector.Topology.Indices.Count;
        plane.IndexStart = AppendSector(sector, plane.Equation, side, side == Side.Floor, 0);

        foreach (var dependent in sector.HeightDependents)
            dependent.SetFakeIndexStart(side, AppendSector(dependent, plane.Equation, side, false, -1));

        foreach (var attached in sector.AttachedFloorSectors)
        {
            var match = FindFloor(attached, sector);
            if (match.Floor is not { RenderPlanes: true } floor) continue;
            var top = ReferenceEquals(floor.Top.Model, sector) && floor.Top.Side == side;
            var bottom = ReferenceEquals(floor.Bottom.Model, sector) && floor.Bottom.Side == side;
            if (!top && !bottom) continue;
            var start = AppendSector(attached, plane.Equation, side, false, match.Index + 1);
            if (top) floor.Top.IndexStart = start;
            if (bottom) floor.Bottom.IndexStart = start;
        }

        plane.VertexCount = vertices.Count - plane.VertexStart;
        return plane.IndexStart;
    }

    private static (Floor3D? Floor, int Index) FindFloor(Sector target, Sector model)
    {
        for (var index = 0; index < target.Floors.Count; index++)
        {
            var floor = target.Floors[index];
            if (!floor.Inside && ReferenceEquals(floor.Model, model)) return (floor, index);
        }
        return (null, -1);
    }

    private int AppendSector(Sector sector, Sky.PlaneEquation equation, Side side, bool lower, int lightmapSlot)
    {
        var offset = sector.TransparentDoor && lower ? -1f : 0f;
        if (sector.HasLightmaps && lightmapSlot != -1)
            return AppendLightmappedSector(sector, equation, side, lightmapSlot, offset);

        if (sector.Topology.Indices.Any(index => (uint)index >= sector.Topology.Vertices.Count))
            throw new ArgumentException("Sector topology contains an out-of-range vertex index.", nameof(sector));

        var firstVertex = vertices.Count;
        foreach (var point in sector.Topology.Vertices)
            vertices.Add(MakeVertex(point, equation, offset));
        var firstIndex = indices.Count;
        foreach (var index in sector.Topology.Indices)
            indices.Add((uint)(firstVertex + index));
        return firstIndex;
    }

    private int AppendLightmappedSector(Sector sector, Sky.PlaneEquation equation, Side side, int slot, float offset)
    {
        var firstIndex = indices.Count;
        foreach (var subsector in sector.Subsectors)
        {
            var firstVertex = vertices.Count;
            subsector.Lightmaps.TryGetValue((side, slot), out var map);
            if (map is not null && map.Coordinates.Count != subsector.Vertices.Count)
                throw new InvalidOperationException("A lightmap requires one coordinate pair per subsector vertex.");
            for (var index = 0; index < subsector.Vertices.Count; index++)
            {
                var point = subsector.Vertices[index];
                var uv = map?.Coordinates[index] ?? default;
                vertices.Add(MakeVertex(point, equation, offset, uv, map?.Index ?? -1));
            }
            for (var index = 2; index < subsector.Vertices.Count; index++)
            {
                indices.Add((uint)firstVertex);
                indices.Add((uint)(firstVertex + index - 1));
                indices.Add((uint)(firstVertex + index));
            }
        }
        sector.IndexCount = indices.Count - firstIndex;
        return firstIndex;
    }

    private static Vertex MakeVertex(Point point, Sky.PlaneEquation equation, float offset,
        LightUv uv = default, int lightmap = -1) =>
        new((float)point.X, (float)equation.HeightAt(new(point.X, point.Y, 0)) + offset, (float)point.Y,
            (float)point.X / 64f, -(float)point.Y / 64f, uv.U, uv.V, lightmap);
}
