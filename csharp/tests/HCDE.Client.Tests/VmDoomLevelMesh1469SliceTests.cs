using System.Numerics;
using Mesh = HCDE.Client.VmDoomLevelMesh1469Slice;

namespace HCDE.Client.Tests;

public class VmDoomLevelMesh1469SliceTests
{
    private const int Sky = 17;
    private static Mesh.Sector Sector(int floor, int ceiling, int texture = 1) =>
        new(new(new(0, 0, 1), -floor), new(new(0, 0, -1), ceiling), texture);

    [Fact]
    public void OneSidedWallsEmitNativeQuadOrderPlaneAndTriangleIndices()
    {
        var front = Sector(0, 16);
        var side = new Mesh.Side(4, front, front, null, new(2, 3), new(10, 3), 0, 0);
        var mesh = new Mesh(Sky, _ => false).Build([side], []);
        var surface = Assert.Single(mesh.Surfaces);
        Assert.Equal(Mesh.SurfaceKind.MiddleWall, surface.Kind);
        Assert.Equal((4, 0, 4), (surface.TypeIndex, surface.VertexStart, surface.VertexCount));
        Assert.Equal(new[] { new Vector3(2, 3, 0), new Vector3(10, 3, 0), new Vector3(2, 3, 16), new Vector3(10, 3, 16) },
            mesh.Vertices);
        Assert.Equal(-1, surface.Plane.Normal.Y);
        Assert.Equal(-3, surface.Plane.D);
        Assert.Equal(new[] { 0, 1, 2, 3, 2, 1 }, mesh.Elements);
        Assert.Equal(new[] { 0, 0 }, mesh.TriangleSurfaces);
        Assert.Equal(new[] { 0, 1, 2, 3 }, mesh.UvIndices);
    }

    [Fact]
    public void WallPlaneUsesTheNativeDoubleReciprocalBeforeRounding()
    {
        var sector = Sector(0, 1);
        var side = new Mesh.Side(0, sector, sector, null, Vector2.Zero, new(4, 1), 0, 0);
        var surface = Assert.Single(new Mesh(Sky, _ => false).Build([side], []).Surfaces);
        var reciprocal = (float)(1 / Math.Sqrt(17));
        Assert.Equal((double)reciprocal, surface.Plane.Normal.X);
        Assert.Equal((double)(-4 * reciprocal), surface.Plane.Normal.Y);
    }

    [Fact]
    public void TwoSidedWallsOmitSharedFloorSidesAndKeepSkyUpperWallsWithoutTextures()
    {
        var shared = new Mesh.Floor3D(Sector(8, 12));
        var local = new Mesh.Floor3D(Sector(20, 28));
        var front = Sector(0, 80, Sky) with { Floors = [shared, local] };
        var back = Sector(16, 64, Sky) with { Floors = [shared] };
        var queries = new List<int>();
        var builder = new Mesh(Sky, id => { queries.Add(id); return id == 9; });
        var mesh = builder.Build([new(1, front, back, front, new(0, 0), new(16, 0), 0, 9)], []);
        Assert.Equal(new[] { Mesh.SurfaceKind.MiddleWall, Mesh.SurfaceKind.LowerWall, Mesh.SurfaceKind.UpperWall },
            mesh.Surfaces.Select(surface => surface.Kind));
        Assert.Same(local.Model, mesh.Surfaces[0].Control);
        Assert.Equal(new Vector3(16, 0, 20), mesh.Vertices[0]);
        Assert.Equal(new Vector3(0, 0, 20), mesh.Vertices[1]);
        Assert.Equal(new Vector3(0, 0, 16), mesh.Vertices[6]);
        Assert.True(mesh.Surfaces[2].IsSky);
        Assert.Equal(new[] { 9 }, queries);

        queries.Clear();
        var ordinary = front with { CeilingTexture = 1 };
        var ordinaryMesh = builder.Build([new(1, ordinary, ordinary, back, new(0, 0), new(16, 0), 9, 0)], []);
        var upper = Assert.Single(ordinaryMesh.Surfaces, surface => surface.Kind == Mesh.SurfaceKind.UpperWall);
        Assert.False(upper.IsSky);
        Assert.Equal(new[] { 0, 9 }, queries);
    }

    [Fact]
    public void SubsectorPlanesKeepWindingAndFlipTheControlPlanes()
    {
        var control = Sector(8, 20, Sky);
        var front = Sector(0, 64) with { Floors = [new(control)] };
        Vector2[] points = [new(0, 0), new(8, 0), new(8, 8), new(0, 8)];
        var mesh = new Mesh(Sky, _ => false).Build([], [new(null, points), new(front, points)]);
        Assert.Equal(new[] { Mesh.SurfaceKind.Floor, Mesh.SurfaceKind.Ceiling, Mesh.SurfaceKind.Floor, Mesh.SurfaceKind.Ceiling },
            mesh.Surfaces.Select(surface => surface.Kind));
        Assert.All(mesh.Surfaces, surface => Assert.Equal(1, surface.TypeIndex));
        Assert.Equal(new Vector3(0, 8, 0), mesh.Vertices[0]);
        Assert.Equal(new Vector3(0, 0, 64), mesh.Vertices[4]);
        Assert.Equal(new Vector3(0, 8, 20), mesh.Vertices[8]);
        Assert.Equal(new Vector3(0, 0, 8), mesh.Vertices[12]);
        Assert.Equal(1, mesh.Surfaces[2].Plane.Normal.Z);
        Assert.Equal(-1, mesh.Surfaces[3].Plane.Normal.Z);
        Assert.Same(control, mesh.Surfaces[3].Control);
        Assert.True(mesh.Surfaces[3].IsSky);
        Assert.Equal(24, mesh.Elements.Count);
        Assert.Equal(new[] { 0, 0, 1, 1, 2, 2, 3, 3 }, mesh.TriangleSurfaces);
    }

    [Fact]
    public void DegenerateWallTrianglesAreSkippedWithoutChangingSurfaceOffsets()
    {
        var front = Sector(0, 16) with { Ceiling = new(new(1, 0, -1), 0) };
        var mesh = new Mesh(Sky, _ => false).Build([new(1, front, front, null, new(0, 0), new(16, 0), 0, 0)], []);
        Assert.Equal(4, Assert.Single(mesh.Surfaces).VertexCount);
        Assert.Equal(new[] { 3, 2, 1 }, mesh.Elements);
        Assert.Equal(0, Assert.Single(mesh.TriangleSurfaces));
        Assert.Equal(0, mesh.Surfaces[0].Plane.Normal.Y);
    }
}
