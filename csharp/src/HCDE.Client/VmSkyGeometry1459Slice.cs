using System.Runtime.InteropServices;

namespace HCDE.Client;

/// <summary>Sky dome, fog, and skybox vertex geometry.</summary>
public sealed class VmSkyGeometry1459Slice : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Vertex(float X, float Y, float Z, float U = 0, float V = 0,
        float LightU = 0, float LightV = 0, float LightIndex = -1, uint Color = 0xffffffff);

    public enum Semantic { Position, TextureCoordinate, Color, LightMap }
    public enum Format { Float3, Float2, Byte4 }
    public readonly record struct Attribute(int Binding, Semantic Semantic, Format Format, int Offset);

    public interface VertexBuffer : IDisposable
    {
        void SetFormat(int bindingCount, int stride, ReadOnlySpan<Attribute> attributes);
        void UploadStatic(ReadOnlySpan<Vertex> vertices);
    }

    public const int Rows = 4;
    public const int Columns = 128;
    private const float Radius = 10_000;
    private VertexBuffer? buffer;

    public IReadOnlyList<Vertex> Vertices { get; }
    public IReadOnlyList<int> DoomPrimitiveStarts { get; }
    public IReadOnlyList<int> BuildPrimitiveStarts { get; }
    public IReadOnlyList<int> FaceStarts { get; }
    public int SideStart { get; }
    public VertexBuffer UploadedBuffer => buffer ?? throw new ObjectDisposedException(nameof(VmSkyGeometry1459Slice));

    public VmSkyGeometry1459Slice(Func<VertexBuffer> createBuffer)
    {
        var vertices = new List<Vertex>();
        AddFog(vertices);
        DoomPrimitiveStarts = AddDome(vertices, build: false);
        BuildPrimitiveStarts = AddDome(vertices, build: true);
        SideStart = vertices.Count;
        FaceStarts = AddSkyBox(vertices);
        var data = vertices.ToArray();
        Vertices = Array.AsReadOnly(data);
        var candidate = createBuffer();
        try
        {
            candidate.SetFormat(1, Marshal.SizeOf<Vertex>(),
            [
                new(0, Semantic.Position, Format.Float3, 0),
                new(0, Semantic.TextureCoordinate, Format.Float2, 12),
                new(0, Semantic.Color, Format.Byte4, 32),
                new(0, Semantic.LightMap, Format.Float3, 20)
            ]);
            candidate.UploadStatic(data);
            buffer = candidate;
        }
        catch
        {
            candidate.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        var previous = buffer;
        buffer = null;
        previous?.Dispose();
    }

    private static void AddFog(List<Vertex> vertices)
    {
        var a = new Vertex(1, -1, 1);
        var b = new Vertex(1, -1, -1);
        var c = new Vertex(-1, -1, 0);
        var d = new Vertex(0, 1, 0);
        vertices.AddRange([a, b, c, a, b, d, c, a, d, b, c, d]);
    }

    private static IReadOnlyList<int> AddDome(List<Vertex> vertices, bool build)
    {
        var starts = new List<int>();
        AddHemisphere(lower: false);
        AddHemisphere(lower: true);
        starts.Add(vertices.Count);
        return starts.AsReadOnly();

        void AddHemisphere(bool lower)
        {
            starts.Add(vertices.Count);
            for (var column = 0; column < Columns; column++)
                vertices.Add(CreateVertex(1, column, lower, build));
            var flip = lower ? 1 : 0;
            for (var row = 0; row < Rows; row++)
            {
                starts.Add(vertices.Count);
                for (var column = 0; column <= Columns; column++)
                {
                    vertices.Add(CreateVertex(row + flip, column, lower, build));
                    vertices.Add(CreateVertex(row + 1 - flip, column, lower, build));
                }
            }
        }
    }

    private static Vertex CreateVertex(int row, int column, bool lower, bool build)
    {
        var angle = (column / (float)Columns * 360f) * (Math.PI / 180);
        var color = row == 0 ? 0x00ffffffu : 0xffffffffu;
        var u = -column / (float)Columns;
        if (build)
        {
            var elevation = (Rows - row) * (lower ? -4000f : 4000f);
            var v = (lower ? Rows * 2 - row : row) / (float)(Rows * 2);
            return new(Radius * (float)Math.Cos(angle), elevation - 1, Radius * (float)Math.Sin(angle),
                .5f + u, v, Color: color);
        }

        var side = (60f * (Rows - row) / Rows) * (Math.PI / 180);
        var radius = Radius * (float)Math.Cos(side);
        var height = (lower ? -Radius : Radius) * (float)Math.Sin(side);
        if (row != 4) height += 300;
        var doomV = lower ? 1 + (Rows - row) / (float)Rows : row / (float)Rows;
        return new(-radius * (float)Math.Cos(angle), height - 1, radius * (float)Math.Sin(angle),
            u, doomV, Color: color);
    }

    private static IReadOnlyList<int> AddSkyBox(List<Vertex> vertices)
    {
        const float extent = 128;
        ReadOnlySpan<(float X, float Z)> corners =
            [(extent, -extent), (-extent, -extent), (-extent, extent), (extent, extent)];
        for (var index = 0; index <= corners.Length; index++)
        {
            var (x, z) = corners[index % corners.Length];
            var u = index / 4f;
            vertices.Add(new(x, extent, z, u, 0));
            vertices.Add(new(x, -extent, z, u, 1));
        }

        var starts = new int[7];
        for (var index = 0; index < corners.Length; index++)
        {
            starts[index] = vertices.Count;
            var (leftX, leftZ) = corners[index];
            var (rightX, rightZ) = corners[(index + 1) % corners.Length];
            vertices.Add(new(leftX, extent, leftZ, 0, 0));
            vertices.Add(new(rightX, extent, rightZ, 1, 0));
            vertices.Add(new(leftX, -extent, leftZ, 0, 1));
            vertices.Add(new(rightX, -extent, rightZ, 1, 1));
        }
        for (var index = 4; index < starts.Length; index++)
        {
            starts[index] = vertices.Count;
            var y = index == 4 ? -extent : extent;
            var v = index == 6 ? 1f : 0f;
            vertices.Add(new(extent, y, -extent, 0, v));
            vertices.Add(new(-extent, y, -extent, 1, v));
            vertices.Add(new(extent, y, extent, 0, 1 - v));
            vertices.Add(new(-extent, y, extent, 1, 1 - v));
        }
        return Array.AsReadOnly(starts);
    }
}
