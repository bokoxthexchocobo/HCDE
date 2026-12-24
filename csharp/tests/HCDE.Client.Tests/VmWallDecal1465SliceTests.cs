using System.Numerics;
using Decals = HCDE.Client.VmWallDecal1465Slice;

namespace HCDE.Client.Tests;

public class VmWallDecal1465SliceTests
{
    private sealed class Host : Decals.Host
    {
        public bool NoColoredSpriteLighting { get; init; }
        public List<Decals.DrawDecal> Draws { get; } = [];
        public Decals.FlatVertex[] Vertices { get; private set; } = [];
        public Decals.Texture? FindTexture(int id) => id == 1 ? new(1, 20, 10, 5, 0) : null;
        public int UploadVertices(ReadOnlySpan<Decals.FlatVertex> vertices)
        {
            Vertices = vertices.ToArray();
            return 99;
        }
        public void Submit(Decals.DrawDecal decal) => Draws.Add(decal);
    }

    private static Decals.Wall MakeWall(Decals.WallType type = Decals.WallType.Middle) =>
        new(type, new(0, 7, 8, 4), new(100, 7, 8, 4), 0, 1, 100, new(0, 0), new(10, 20),
            new(144, 2, 3, 7, new(0xff102030, 0x00445566, 9, 10, 11)));

    [Fact]
    public void ClippingPreservesUvCoordinatesAndUploadsRendererAxisOrder()
    {
        var host = new Host();
        var renderer = new Decals(host);
        renderer.ProcessDecal(MakeWall(), new(1, Decals.Placement.Middle, 10, 0), Vector3.UnitY);
        var draw = Assert.Single(host.Draws);
        Assert.Equal(new Decals.Vertex[] { new(0, 7, 4, .25f, .6f), new(0, 7, 8, .25f, .2f),
            new(15, 7, 4, 1, .6f), new(15, 7, 8, 1, .2f) },
            draw.Vertices.Select(vertex => vertex with { V = MathF.Round(vertex.V, 5) }));
        Assert.Equal(99, draw.VertexIndex);
        Assert.Equal(draw.Vertices.Select(vertex => new Decals.FlatVertex(vertex.X, vertex.Z, vertex.Y, vertex.U, vertex.V)),
            host.Vertices);
        Assert.Equal((144, 5, 7), (draw.LightLevel, draw.RelativeLight, draw.DynamicLightIndex));
        Assert.Equal(5, draw.ZCenter);
    }

    [Fact]
    public void PeggingAndFlipsUseTheSelectedSectorAndPreserveMirrorLighting()
    {
        var host = new Host { NoColoredSpriteLighting = true };
        var renderer = new Decals(host);
        var wall = MakeWall(Decals.WallType.Mirror) with
        {
            First = new(0, 0, 40, -40), Second = new(100, 0, 40, -40), DontPegBottom = true
        };
        var model = new Decals.Sector(10, 15);
        var decal = new Decals.Decal(1, Decals.Placement.Middle, 0, .5, Alpha: .5f)
        {
            MidClipSector = model, FullBright = true, FlipX = true, FlipY = true
        };
        renderer.ProcessDecal(wall, decal, Vector3.UnitX);
        var draw = Assert.Single(host.Draws);
        Assert.True(draw.Mirror);
        Assert.Same(model, draw.Front);
        Assert.Equal(new Decals.Vertex(35, 0, 10, 1, 0), draw.Vertices[0]);
        Assert.Equal(new Decals.Vertex(55, 0, 20, 0, 1), draw.Vertices[3]);
        Assert.Equal((255, 0, -1), (draw.LightLevel, draw.RelativeLight, draw.DynamicLightIndex));
        Assert.Equal(0xff6a6a6au, draw.Colormap.Light);
        Assert.Equal(0x00445566u, draw.Colormap.Fade);
        Assert.Equal(.5f, draw.Alpha);
    }

    [Fact]
    public void NonFiniteScaleOrPositionCannotReachVertexUpload()
    {
        var host = new Host();
        var renderer = new Decals(host);
        var decal = new Decals.Decal(1, Decals.Placement.Middle, 10, 0);
        Assert.Throws<ArgumentException>(() => renderer.ProcessDecal(
            MakeWall(), decal with { ScaleY = double.PositiveInfinity }, Vector3.UnitY));
        Assert.Throws<ArgumentException>(() => renderer.ProcessDecal(
            MakeWall(), decal with { LeftDistance = double.NaN }, Vector3.UnitY));
        Assert.Empty(host.Vertices);
        Assert.Empty(host.Draws);
    }

    [Fact]
    public void BatchComputesOneNormalAndRejectsUnmatchedOrInvisibleDecals()
    {
        var host = new Host();
        var renderer = new Decals(host);
        var wall = MakeWall(Decals.WallType.Upper) with { First = new(0, 0, 30, 0), Second = new(100, 0, 30, 0) };
        var upper = new Decals.Decal(1, Decals.Placement.Upper, 0, .5);
        var normals = 0;
        Vector3 Normal() { normals++; return Vector3.UnitZ; }
        renderer.ProcessDecals(wall, [], Normal);
        Assert.Equal(0, normals);
        renderer.ProcessDecals(wall, [upper with { Invisible = true }, upper with { TextureId = 2 },
            upper with { Placement = Decals.Placement.Lower }, upper, upper with { LeftDistance = .8 }], Normal);
        Assert.Equal(1, normals);
        Assert.Equal(2, host.Draws.Count);
        Assert.All(host.Draws, draw =>
        {
            Assert.Equal(Vector3.UnitZ, draw.Normal);
            Assert.Equal(15, draw.ZCenter);
        });
    }
}
