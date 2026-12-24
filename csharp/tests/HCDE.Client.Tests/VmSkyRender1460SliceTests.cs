using System.Numerics;
using Geo = HCDE.Client.VmSkyGeometry1459Slice;
using Sky = HCDE.Client.VmSkyRender1460Slice;

namespace HCDE.Client.Tests;

public class VmSkyRender1460SliceTests
{
    private sealed class Buffer : Geo.VertexBuffer
    {
        public void SetFormat(int bindingCount, int stride, ReadOnlySpan<Geo.Attribute> attributes) => Assert.Equal(36, stride);
        public void UploadStatic(ReadOnlySpan<Geo.Vertex> vertices) => Assert.Equal(4690, vertices.Length);
        public void Dispose() { }
    }

    private sealed class Host : Sky.Host
    {
        public VmVsMatrix ModelMatrix { get; } = new();
        public VmVsMatrix TextureMatrix { get; } = new();
        public Sky.Bitmap? Bitmap { get; set; }
        public int Reads { get; private set; }
        public List<(Sky.Primitive, int, int)> Draws { get; } = [];
        public List<(int?, Sky.Clamp)> Materials { get; } = [];
        public List<bool> Model { get; } = [];
        public List<bool> Mapping { get; } = [];
        public List<bool> Texturing { get; } = [];
        public List<uint> Colors { get; } = [];
        public Sky.Bitmap? ReadBitmap(Sky.Texture texture) { Reads++; return Bitmap; }
        public void SetMaterial(Sky.Texture? texture, Sky.Clamp clamp) => Materials.Add((texture?.Id, clamp));
        public void SetObjectColor(uint argb) => Colors.Add(argb);
        public void EnableTexture(bool enabled) => Texturing.Add(enabled);
        public void EnableModelMatrix(bool enabled) => Model.Add(enabled);
        public void EnableTextureMatrix(bool enabled) => Mapping.Add(enabled);
        public void Draw(Sky.Primitive primitive, int start, int count) => Draws.Add((primitive, start, count));
    }

    [Theory]
    [InlineData(64, true, -1995, 1.404f, 3.75f, 0)]
    [InlineData(64, false, -1250, 128f / 230, 2, 0)]
    [InlineData(160, false, -1250, 160f / 230, 1, 0)]
    [InlineData(220, false, -855, 1.117f, 1, 0)]
    [InlineData(300, false, -1995, 1.404f, .8f, 0)]
    [InlineData(64, false, -1995, 1.404f, 2, 2)]
    public void MatrixSetupPreservesNativeHeightRegimes(
        float height, bool tiled, float modelY, float modelScale, float textureScale, float explicitScale)
    {
        using var geometry = new Geo(() => new Buffer());
        var host = new Host();
        var renderer = new Sky(geometry, host) { SkyOffset = 2 };
        renderer.SetupMatrices(new(1, 256, height, 3), 180, height / 4, true, tiled, yScale: explicitScale);
        Assert.Equal(modelY, host.ModelMatrix.Matrix[13], 3);
        Assert.Equal(modelScale, host.ModelMatrix.Matrix[5], 5);
        Assert.Equal(-4f, host.TextureMatrix.Matrix[0]);
        Assert.Equal(textureScale, host.TextureMatrix.Matrix[5], 5);
        Assert.Equal(-4f, host.TextureMatrix.Matrix[12]);
        Assert.Equal(textureScale / 4, host.TextureMatrix.Matrix[13], 5);
    }

    [Fact]
    public void DomeCachesCapRowsAndSubmitsFanAndStripDrawsByLayer()
    {
        using var geometry = new Geo(() => new Buffer());
        var pixels = Enumerable.Repeat(0xffff8040u, 30).Concat(Enumerable.Repeat(0xff4080ffu, 30)).ToArray();
        var host = new Host { Bitmap = new(1, 60, pixels) };
        var renderer = new Sky(geometry, host);
        var texture = new Sky.Texture(7, 256, 64);
        Assert.Equal(new Sky.CapColors(0xffff8040, 0xff4080ff), renderer.GetCapColors(texture));
        Assert.Equal(renderer.GetCapColors(texture), renderer.GetCapColors(texture with { Width = 128 }));
        const uint tint = 0xff80ff80;
        renderer.RenderDome(texture, 180, 0, false, Sky.Layer.Main, false, 0, 0, tint);
        Assert.Equal(1, host.Reads);
        Assert.Equal(new[] { 0xff808020u, 0xff208080u, tint }, host.Colors);
        Assert.Equal(new[] { (Sky.Primitive.TriangleFan, 12, 128), (Sky.Primitive.TriangleFan, 1172, 128),
            (Sky.Primitive.TriangleStrip, 140, 258), (Sky.Primitive.TriangleStrip, 1300, 258) }, host.Draws.Take(4));
        Assert.Equal(10, host.Draws.Count);
        Assert.Equal(new[] { false, true }, host.Texturing);
        Assert.Equal(new[] { true, false }, host.Model);
        Assert.Equal(new[] { true, false }, host.Mapping);

        host.Draws.Clear();
        renderer.DrawDome(texture, Sky.Layer.Fog, build: true);
        Assert.Equal((7, Sky.Clamp.XY), host.Materials[^1]);
        Assert.Equal(8, host.Draws.Count);
        Assert.Equal((Sky.Primitive.TriangleStrip, 2460, 258), host.Draws[0]);
    }

    [Fact]
    public void InvalidBitmapIsRejectedWithoutCachingCapColors()
    {
        using var geometry = new Geo(() => new Buffer());
        var host = new Host { Bitmap = new(2, 60, new uint[60]) };
        var renderer = new Sky(geometry, host);
        var texture = new Sky.Texture(7, 2, 60);
        Assert.Throws<InvalidOperationException>(() => renderer.GetCapColors(texture));
        host.Bitmap = new(1, 1, new uint[] { 0xff123456 });
        Assert.Equal(new Sky.CapColors(0xff123456, 0xff123456), renderer.GetCapColors(texture));
        Assert.Equal(2, host.Reads);
    }

    [Fact]
    public void SkyboxesChooseSeparateFacesOrWrappedSidesAndFlipOnlyTheTop()
    {
        using var geometry = new Geo(() => new Buffer());
        var host = new Host();
        var renderer = new Sky(geometry, host);
        var faces = Enumerable.Range(0, 6).Select(id => new Sky.Texture(id, 256, 256)).ToArray();
        renderer.RenderBox(new(faces, FlipTop: true), 270, true, 2, Vector3.UnitX, Vector3.UnitZ, 0xff123456);
        Assert.Equal(new[] { 4662, 4666, 4670, 4674, 4686, 4678 }, host.Draws.Select(draw => draw.Item2));
        Assert.All(host.Draws, draw => Assert.Equal(4, draw.Item3));
        Assert.Equal(Enumerable.Range(0, 6), host.Materials.Select(material => material.Item1!.Value));
        Assert.Equal(new[] { 0xff123456u, 0xffffffffu }, host.Colors);
        Assert.Equal(.5f, host.ModelMatrix.Matrix[5], 5);
        Assert.Equal(-1f, host.ModelMatrix.Matrix[2], 5);

        host.Draws.Clear();
        renderer.RenderBox(new(faces[..3]), 180, false, 1, Vector3.UnitY, Vector3.UnitZ, 0xffffffff);
        Assert.Equal(new[] { (4652, 10), (4682, 4), (4678, 4) },
            host.Draws.Select(draw => (draw.Item2, draw.Item3)));
    }
}
