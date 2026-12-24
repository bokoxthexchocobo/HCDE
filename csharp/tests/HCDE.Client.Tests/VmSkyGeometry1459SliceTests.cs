using System.Runtime.InteropServices;
using Sky = HCDE.Client.VmSkyGeometry1459Slice;

namespace HCDE.Client.Tests;

public class VmSkyGeometry1459SliceTests
{
    private sealed class Buffer : Sky.VertexBuffer
    {
        public int Bindings { get; private set; }
        public int Stride { get; private set; }
        public Sky.Attribute[] Attributes { get; private set; } = [];
        public Sky.Vertex[] Vertices { get; private set; } = [];
        public int Disposals { get; private set; }
        public bool FailUpload { get; init; }
        public void SetFormat(int bindingCount, int stride, ReadOnlySpan<Sky.Attribute> attributes)
        {
            Bindings = bindingCount;
            Stride = stride;
            Attributes = attributes.ToArray();
        }
        public void UploadStatic(ReadOnlySpan<Sky.Vertex> vertices)
        {
            if (FailUpload) throw new InvalidOperationException("Upload failed.");
            Vertices = vertices.ToArray();
        }
        public void Dispose() => Disposals++;
    }

    [Fact]
    public void DomeGeometryPreservesPrimitiveOffsetsAndHemisphereTextureWinding()
    {
        using var sky = new Sky(() => new Buffer());
        Assert.Equal(new[] { 12, 140, 398, 656, 914, 1172, 1300, 1558, 1816, 2074, 2332 },
            sky.DoomPrimitiveStarts);
        Assert.Equal(sky.DoomPrimitiveStarts.Select(offset => offset + 2320), sky.BuildPrimitiveStarts);
        Assert.Equal(4652, sky.SideStart);
        Assert.Equal(4690, sky.Vertices.Count);
        Assert.Equal(new Sky.Vertex(1, -1, 1), sky.Vertices[0]);
        Assert.Equal(new Sky.Vertex(-5000, 8959.254f, 0, 0, 0, Color: 0x00ffffffu),
            sky.Vertices[140] with { Y = 8959.254f });
        Assert.Equal(8959.254f, sky.Vertices[140].Y, 2);
        Assert.Equal(.25f, sky.Vertices[141].V);
        Assert.Equal(1.75f, sky.Vertices[1300].V);
        Assert.Equal(2f, sky.Vertices[1301].V);
        Assert.Equal(0x00ffffffu, sky.Vertices[1301].Color);
        Assert.Equal(new Sky.Vertex(10000, 15999, 0, .5f, 0, Color: 0x00ffffffu), sky.Vertices[2460]);
        Assert.Equal(.875f, sky.Vertices[3620].V);
        Assert.Equal(1f, sky.Vertices[3621].V);
    }

    [Fact]
    public void SkyboxFacesAndUploadLayoutMatchTheNativeBuffer()
    {
        var buffer = new Buffer();
        using var sky = new Sky(() => buffer);
        Assert.Same(buffer, sky.UploadedBuffer);
        Assert.Equal(new[] { 4662, 4666, 4670, 4674, 4678, 4682, 4686 }, sky.FaceStarts);
        Assert.Equal(new Sky.Vertex(128, 128, -128, 1, 0), sky.Vertices[sky.SideStart + 8]);
        Assert.Equal(new Sky.Vertex(-128, 128, 128, 1, 0), sky.Vertices[sky.FaceStarts[1] + 1]);
        Assert.Equal(new Sky.Vertex(128, -128, 128, 0, 1), sky.Vertices[sky.FaceStarts[4] + 2]);
        Assert.Equal(new Sky.Vertex(128, 128, -128, 0, 1), sky.Vertices[sky.FaceStarts[6]]);
        Assert.Equal(new Sky.Vertex(-128, 128, 128, 1, 0), sky.Vertices[sky.FaceStarts[6] + 3]);
        Assert.Equal(1, buffer.Bindings);
        Assert.Equal(36, buffer.Stride);
        Assert.Equal(new[] { 0, 12, 32, 20 }, buffer.Attributes.Select(attribute => attribute.Offset));
        Assert.Equal(new[] { Sky.Format.Float3, Sky.Format.Float2, Sky.Format.Byte4, Sky.Format.Float3 },
            buffer.Attributes.Select(attribute => attribute.Format));
        Assert.Equal(sky.Vertices, buffer.Vertices);
        var packed = MemoryMarshal.Cast<Sky.Vertex, uint>(buffer.Vertices.AsSpan());
        Assert.Equal(0x00ffffffu, packed[140 * 9 + 8]);
        sky.Dispose();
        sky.Dispose();
        Assert.Equal(1, buffer.Disposals);
        Assert.Throws<ObjectDisposedException>(() => sky.UploadedBuffer);
    }

    [Fact]
    public void FailedUploadReleasesTheBuffer()
    {
        var buffer = new Buffer { FailUpload = true };
        Assert.Throws<InvalidOperationException>(() => new Sky(() => buffer));
        Assert.Equal(1, buffer.Disposals);
    }
}
