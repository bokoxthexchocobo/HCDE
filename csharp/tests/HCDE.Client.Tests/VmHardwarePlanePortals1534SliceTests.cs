using System.Numerics;
using Bsp = HCDE.MapLoader.VmMapLoaderLoadGlSubsectorsAndNodes;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Frames = HCDE.Client.VmHardwarePortalStencil1532Slice;
using Portals = HCDE.Client.VmHardwarePlanePortals1534Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Setup = HCDE.Client.VmHardwareSceneSetup1526Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;
using Sub = HCDE.Client.VmHardwareSubsector1523Slice;

namespace HCDE.Client.Tests;

public class VmHardwarePlanePortals1534SliceTests
{
    private static readonly Draw.Settings SceneSettings = new(480, 0, false, 0, 1, 1, -1, 0);
    private static readonly Frames.Surface Geometry = new("", new(0, 0, 8, 8), [new(1, 4)], true, false,
        Frames.CapPlanes.Floor, ZShift: .5f);
    private static readonly Fake.Sector Sector = CreateSector();
    private static readonly Portals.SubsectorSurface Source = new(0, 0, Sector, 100, 6, [1], []);
    private static readonly Portals.SubsectorSurface Target = new(1, 2, Sector, 200, 9, [], []);
    private static readonly Portals.Edge Edge = new(Source, new(new(10, 5), new(10, -5)));

    [Fact]
    public void SkyboxClampsInterpolatedViewAndRestoresRecursionFlagsAndDepthClamp()
    {
        var host = new Recorder();
        var (context, root, inner) = Create(host, outOfBounds: true);
        context.Frames.PlaneMirrorMode = -1;
        var actor = new object();
        var origin = new Portals.SkyboxOrigin(actor, new(7, 5, 4), time => new(7, 5, 30 * time), 350, 10, Sector);
        var portal = new Portals.Skybox(Geometry, context, [Edge.Line], origin);
        Assert.True(portal.SetupView(inner, inner.Radar));
        Assert.True(context.Frames.InSkybox);
        Assert.Equal(1, context.Frames.SkyboxRecursion);
        Assert.Equal(2, origin.Flags);
        Assert.Equal(0, context.Frames.PlaneMirrorMode);
        Assert.False(host.DepthClamp);
        Assert.Equal(new Projection.Point(7, 5, 12), inner.Viewpoint.Projection.Position);
        Assert.Equal(inner.Viewpoint.Projection.Position, inner.Viewpoint.Projection.OffsetPosition);
        Assert.Equal(360, inner.Viewpoint.Projection.Yaw, 5);
        Assert.Equal(0, inner.Viewpoint.ExtraLight);
        Assert.Same(actor, inner.Viewpoint.ViewActor);
        Assert.False(portal.AllowAmbientOcclusion);
        Assert.True(inner.CurrentMapSections[2]);
        portal.Shutdown();
        Assert.True(host.DepthClamp);
        Assert.False(context.Frames.InSkybox);
        Assert.Equal(0, context.Frames.SkyboxRecursion);
        Assert.Equal(0, origin.Flags);
        Assert.Equal(-1, context.Frames.PlaneMirrorMode);
        Close(context, root, inner);
    }

    [Fact]
    public void FourthSkyboxClearsScreenAndLeavesStackStateIntact()
    {
        var host = new Recorder();
        var (context, root, inner) = Create(host);
        var origin = new Portals.SkyboxOrigin(new(), default, _ => default, 0, 0, Sector);
        context.Frames.SkyboxRecursion = 3;
        var portal = new Portals.Skybox(Geometry, context, [Edge.Line], origin);
        portal.DrawContents(inner);
        Assert.Equal(1, host.ScreenClears);
        Assert.Equal(0, host.PortalScenes);
        Assert.Equal(3, context.Frames.SkyboxRecursion);
        Assert.True(host.DepthClamp);
        Close(context, root, inner);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void SectorStackPropagatesCoverageAndBlocksOnlyAnUnseenViewpoint(int location, bool blocked)
    {
        var host = new Recorder { RenderSubsectorIndex = location };
        var (context, root, inner) = Create(host, outOfBounds: true);
        var stack = new Portals.SectorStack(Geometry, context, [Edge], new(10, 20), Sky.PlaneSide.Floor);
        stack.AddSubsector(VmHardwareSubsector1523SliceTests.CreateSub());
        Assert.True(stack.IsSky(inner));
        Assert.True(stack.SetupView(inner, inner.Radar));
        Assert.Equal(new Projection.Point(11, 22, 6), inner.Viewpoint.Projection.Position);
        Assert.Equal(new Projection.Point(13, 24, 5), inner.Viewpoint.ActorPosition);
        Assert.Equal(1, context.Frames.FloorStackDepth);
        Assert.Equal(0f, inner.ViewUniforms.ClipHeight);
        Assert.Equal(-1f, inner.ViewUniforms.ClipHeightDirection);
        Assert.False(inner.CurrentMapSections[0]);
        Assert.True(inner.CurrentMapSections[2]);
        Assert.Equal(Portals.Seen, inner.SubsectorFlags[1]);
        Assert.Equal(Portals.Seen, inner.NodeFlags[0]);
        Assert.Equal(blocked, inner.Radar.Blocked);
        stack.DrawPortalStencil(Frames.StencilPass.Stencil);
        Assert.Equal((104, 6, true), Assert.Single(host.Indexed));
        Assert.Equal(new Vector3(0, 1, 0), Assert.Single(host.Normals));
        stack.Shutdown();
        Assert.Equal(0, context.Frames.FloorStackDepth);
        Close(context, root, inner);
    }

    [Fact]
    public void PlaneMirrorSwapsStackDepthReflectsZAndDrawsIndexedPlanesBeforeSealingEdges()
    {
        var host = new Recorder();
        var (context, root, inner) = Create(host);
        context.Frames.FloorStackDepth = 2;
        context.Frames.CeilingStackDepth = 3;
        context.Frames.PlaneMirrorMode = 9;
        var mirror = new Portals.PlaneMirror(Geometry with { Planes = Frames.CapPlanes.Ceiling }, context,
            [Edge, new(Target, Edge.Line)], Sector.Ceiling.Plane);
        Assert.True(mirror.SetupView(inner, inner.Horizontal));
        Assert.Equal(26, inner.Viewpoint.Projection.Position.Z);
        Assert.Equal(25, inner.Viewpoint.Projection.OffsetPosition.Z);
        Assert.True(inner.Viewpoint.ShowViewer);
        Assert.Null(inner.Viewpoint.ViewActor);
        Assert.Equal((3, 2, 1, -1), (context.Frames.FloorStackDepth, context.Frames.CeilingStackDepth,
            context.Frames.PlaneMirrorFlags, context.Frames.PlaneMirrorMode));
        Assert.Equal(16f, inner.ViewUniforms.ClipHeight);
        Assert.Equal(-1f, inner.ViewUniforms.ClipHeightDirection);
        Assert.Equal(Portals.Seen, inner.SubsectorFlags[0]);
        Assert.Equal(Portals.Seen, inner.SubsectorFlags[1]);
        mirror.DrawPortalStencil(Frames.StencilPass.DepthRestore);
        Assert.Equal(new[] { (107, 6, true), (207, 9, false) }, host.Indexed);
        Assert.Equal(new[] { "indexed", "indexed", "allocate", "allocate" }, host.DrawSequence);
        Assert.Equal((Frames.Primitive.TriangleStrip, 31, 5, false), host.Primitives[0]);
        Assert.Equal(15.5f, host.EdgeVertices[0][2].Y);
        Assert.Equal(host.EdgeVertices[0][0], host.EdgeVertices[0][4]);
        mirror.Shutdown();
        Assert.Equal((2, 3, 0, 9), (context.Frames.FloorStackDepth, context.Frames.CeilingStackDepth,
            context.Frames.PlaneMirrorFlags, context.Frames.PlaneMirrorMode));
        Close(context, root, inner);
    }

    private static (Portals.Context, Draw.DrawInfo, Draw.DrawInfo) Create(Recorder host, bool outOfBounds = false)
    {
        var pool = new Draw(host);
        var frames = new Frames(host);
        frames.StartFrame();
        var level = new Level();
        var view = new Draw.View(new(new(1, 2, 6), new(2, 3, 7), 0, 0, 1, 0, 1, 0)
            { FieldOfView = 90 }, default, outOfBounds) { ActorPosition = new(3, 4, 5), TicFraction = .5, ExtraLight = 9 };
        var root = pool.StartDrawInfo(level, view, SceneSettings);
        var inner = pool.StartDrawInfo(level, view, SceneSettings, root.ViewUniforms);
        var node = new Bsp.BspNode();
        node.Children[0] = new() { Index = 0, IsSubsector = true };
        node.Children[1] = new() { Index = 1, IsSubsector = true };
        var context = new Portals.Context(frames, pool, new(host), host,
            new(4, new(48, 4d / 3, 1), new(0, 0, 0), 1), new([node], default, [Source, Target]));
        return (context, root, inner);
    }

    private static Fake.Sector CreateSector()
    {
        var source = VmHardwareSubsector1523SliceTests.CreateSub().Sector!.Geometry;
        return source with
        {
            Floor = source.Floor with { Plane = new(new(0, 0, 1), 0), IndexBuffer = 4 },
            Ceiling = source.Ceiling with { Plane = new(new(0, 0, -1), 16), IndexBuffer = 7 }
        };
    }

    private static void Close(Portals.Context context, Draw.DrawInfo root, Draw.DrawInfo inner)
    {
        context.Pool.EndDrawInfo(inner);
        context.Pool.EndDrawInfo(root);
    }

    private sealed class Level : Draw.Level
    {
        public int MapSectionCount => 3;
        public int SectionCount => 2;
        public int SubsectorCount => 2;
        public int NodeCount => 1;
        public bool HasHeightSectors => false;
        public int LightMode => 2;
        public int LightBlendMode => 0;
        public float ThickFogDistance => -1;
        public float ThickFogMultiplier => 30;
        public Draw.RenderSubsector FindRenderSubsector(Projection.Point position) => new(position.X > 5 ? 2 : 0, Sector);
    }

    private sealed class Recorder : VmHardwarePortalStencil1532SliceTests.Recorder, Portals.Host, Setup.Host, Draw.Host
    {
        public bool DepthClamp { get; private set; } = true;
        public int RenderSubsectorIndex { get; init; }
        public int ScreenClears { get; private set; }
        public int PortalScenes { get; private set; }
        public List<Vector3> Normals { get; } = [];
        public List<(int, int, bool)> Indexed { get; } = [];
        public List<Vector3[]> EdgeVertices { get; } = [];
        public List<string> DrawSequence { get; } = [];
        public bool SetDepthClamp(bool enabled)
        {
            var old = DepthClamp;
            DepthClamp = enabled;
            return old;
        }
        public int FindRenderSubsectorIndex(Projection.Point position) => RenderSubsectorIndex;
        public Portals.SubsectorSurface GetSurface(Sub.Subsector subsector) => Source;
        public void DrawPortalScene(Draw.DrawInfo info) => PortalScenes++;
        public void ClearScreen() => ScreenClears++;
        public void SetPlaneNormal(Vector3 normal) => Normals.Add(normal);
        public void DrawIndexedTriangles(int start, int count, bool applyState)
        {
            Indexed.Add((start, count, applyState));
            DrawSequence.Add("indexed");
        }
        public int AllocatePortalVertices(ReadOnlySpan<Vector3> vertices)
        {
            EdgeVertices.Add(vertices.ToArray());
            DrawSequence.Add("allocate");
            return 30 + EdgeVertices.Count;
        }
        int Setup.Host.UploadViewpoint(Draw.Uniforms uniforms) => 0;
        public object AllocateDecal() => new();
        public void StartPortalFrame() { }
        public void SetProcessTiming(bool start) { }
        public void Map(Setup.Buffer buffer) { }
        public void Unmap(Setup.Buffer buffer) { }
        public void RenderBsp(Draw.DrawInfo info, bool drawPlayerSprites) { }
        public void HandleMissingTextures(Draw.DrawInfo info) { }
        public void HandleHackedSubsectors(Draw.DrawInfo info) { }
        public void PrepareUnhandledMissingTextures(Draw.DrawInfo info) { }
        public void DispatchRenderHacks(Draw.DrawInfo info) { }
        public double GetGlobalVisibility(double viewWindow, double visibility) => 32;
        public void ResetRenderDataAllocator() { }
    }
}
