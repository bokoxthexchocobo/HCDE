using TopologyBuilder = HCDE.Client.VmIndexedSectorVertices1467Slice;
using Vertex = HCDE.Client.VmWallDecal1465Slice.FlatVertex;

namespace HCDE.Client;

/// <summary>Sector topology assembly and static and incremental vertex buffer uploads.</summary>
public sealed class VmSectorVertexBuffer1468Slice(TopologyBuilder builder, VmSectorVertexBuffer1468Slice.Host host)
{
    public const int ReservedVertexCount = 20;
    public readonly record struct MapVertex(int Id, TopologyBuilder.Point Position);
    public sealed record Subsector(IReadOnlyList<MapVertex> Vertices, bool Hole = false);
    public sealed class Section(IReadOnlyList<Subsector> subsectors)
    {
        public IReadOnlyList<Subsector> Subsectors { get; } = subsectors;
        public int IndexStart { get; internal set; }
        public int IndexCount { get; internal set; }
    }

    public sealed record SectorInput(TopologyBuilder.Sector Sector, IReadOnlyList<Section> Sections,
        TopologyBuilder.Sector? HeightSector = null);

    public interface Host
    {
        int PipelinePosition { get; }
        IReadOnlyList<int> TriangulateHole(IReadOnlyList<TopologyBuilder.Point> polygon);
        void UploadVertices(int startVertex, ReadOnlySpan<Vertex> vertices);
        void UploadStaticIndices(ReadOnlySpan<uint> indices);
    }

    public int StaticVertexCount { get; private set; }

    public TopologyBuilder.Topology BuildTopology(IReadOnlyList<Section> sections)
    {
        var positions = new List<TopologyBuilder.Point>();
        var indices = new List<int>();
        var byVertex = new Dictionary<int, int>();
        foreach (var section in sections)
        {
            section.IndexStart = indices.Count;
            foreach (var subsector in section.Subsectors)
                AddSubsector(subsector);
            section.IndexCount = indices.Count - section.IndexStart;
        }
        return new(positions.AsReadOnly(), indices.AsReadOnly());

        int AddVertex(MapVertex vertex)
        {
            if (byVertex.TryGetValue(vertex.Id, out var index))
            {
                if (positions[index] != vertex.Position)
                    throw new ArgumentException($"Map vertex {vertex.Id} has inconsistent coordinates.", nameof(sections));
                return index;
            }
            index = positions.Count;
            positions.Add(vertex.Position);
            byVertex.Add(vertex.Id, index);
            return index;
        }

        void AddSubsector(Subsector subsector)
        {
            var points = subsector.Vertices;
            if (points.Count < 3) return;
            if (subsector.Hole && points.Count > 3)
            {
                var triangles = host.TriangulateHole(points.Select(point => point.Position).ToArray());
                if (triangles.Count % 3 != 0 || triangles.Any(index => (uint)index >= points.Count))
                    throw new InvalidOperationException("The hole triangulator returned an invalid triangle list.");
                foreach (var index in triangles)
                    indices.Add(AddVertex(points[index]));
                return;
            }

            var first = AddVertex(points[0]);
            var previous = AddVertex(points[1]);
            for (var index = 2; index < points.Count; index++)
            {
                var next = AddVertex(points[index]);
                indices.Add(first);
                indices.Add(previous);
                indices.Add(next);
                previous = next;
            }
        }
    }

    public void CreateVbo(IReadOnlyList<SectorInput> sectors, ReadOnlySpan<Vertex> reservedVertices)
    {
        if (reservedVertices.Length != ReservedVertexCount)
            throw new ArgumentException($"Expected {ReservedVertexCount} reserved flat vertices.", nameof(reservedVertices));
        builder.Reset(reservedVertices);
        foreach (var entry in sectors)
            entry.Sector.Topology = BuildTopology(entry.Sections);

        foreach (var entry in sectors)
            builder.AppendPlane(entry.Sector, TopologyBuilder.Side.Floor);
        foreach (var entry in sectors)
            builder.AppendPlane(entry.Sector, TopologyBuilder.Side.Ceiling);

        foreach (var entry in sectors)
        {
            var sector = entry.Sector;
            foreach (var floor in sector.Floors)
            {
                var topIndex = floor.Top.Side == TopologyBuilder.Side.Ceiling ? sector.Ceiling.IndexStart : sector.Floor.IndexStart;
                if (ReferenceEquals(floor.Top.Model, sector)) floor.Top.IndexStart = topIndex;
                if (ReferenceEquals(floor.Bottom.Model, sector)) floor.Bottom.IndexStart = topIndex;
            }
        }

        StaticVertexCount = builder.VertexSpan.Length;
        host.UploadVertices(0, builder.VertexSpan);
        host.UploadStaticIndices(builder.IndexSpan);
    }

    public void CheckUpdate(SectorInput input)
    {
        var pipeline = host.PipelinePosition;
        CheckPlanes(input.Sector);
        if (input.HeightSector is not null) CheckPlanes(input.HeightSector);
        foreach (var floor in input.Sector.Floors)
            CheckPlanes(floor.Model);

        void CheckPlanes(TopologyBuilder.Sector sector)
        {
            UpdatePlane(sector.Ceiling, offset: 0, pipeline);
            UpdatePlane(sector.Floor, offset: sector.TransparentDoor ? -1f : 0f, pipeline);
        }
    }

    private void UpdatePlane(TopologyBuilder.PlaneState plane, float offset, int pipeline)
    {
        if (plane.TextureZ == plane.PipelineHeights[pipeline]) return;
        var data = builder.VertexSpan.Slice(plane.VertexStart, plane.VertexCount);
        for (var index = 0; index < data.Length; index++)
        {
            var vertex = data[index];
            var z = (float)plane.Equation.HeightAt(new(vertex.X, vertex.Y, 0)) + offset;
            data[index] = vertex with { Z = z };
        }
        host.UploadVertices(plane.VertexStart, data);
        var heights = plane.PipelineHeights.ToArray();
        heights[pipeline] = plane.TextureZ;
        plane.PipelineHeights = Array.AsReadOnly(heights);
    }
}
