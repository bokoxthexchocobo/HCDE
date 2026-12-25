using System.Numerics;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Portals = HCDE.Client.VmHardwarePortalStencil1532Slice;
using Render = HCDE.Client.VmHardwareSceneRender1527Slice;

namespace HCDE.Client.Tests;

public class VmHardwarePortalStencil1532SliceTests
{
    [Fact]
    public void FrameResetsStacksOnlyAtRootAndDrainsPortalsBackToFront()
    {
        var host = new Recorder();
        var frames = new Portals(host) { InSkybox = true };
        var outer = CreateInfo(false);
        frames.RequestDiagnostics();
        frames.StartFrame();
        Assert.False(frames.InSkybox);
        frames.InSkybox = true;
        frames.StartFrame();
        Assert.True(frames.InSkybox);
        Assert.Equal(1, host.StackResets);
        frames.EndFrame(outer, [CreatePortal(host, "nested")]);
        var first = CreatePortal(host, "first");
        var second = CreatePortal(host, "second");
        var empty = CreatePortal(host, "empty", lines: []);
        var list = new List<Portals.Portal?> { first, second, empty };
        frames.EndFrame(outer, list);
        Assert.Empty(list);
        Assert.Equal(0, frames.RenderDepth);
        Assert.Equal(new[] { ("nested", true), ("second", true), ("first", true) }, host.Rendered);
        Assert.Contains("  Processing nested, depth = 2", host.Log);
        var lines = host.Log.Count;
        host.PortalsEnabled = false;
        frames.StartFrame();
        frames.EndFrame(outer, [first]);
        Assert.Equal(3, host.Rendered.Count);
        Assert.Equal(lines, host.Log.Count);
    }

    [Fact]
    public void SkyContainingOffsetCameraWinsAndTemporarilyUsesPerspectiveAndScaledFog()
    {
        var host = new Recorder();
        var frames = new Portals(host);
        var info = CreateInfo(true);
        var original = info.ViewUniforms;
        var containing = CreatePortal(host, "Skybox", new(4, 3, 6, 5), depth: false);
        var larger = CreatePortal(host, "Sky", new(18, 18, 20, 20), depth: false, lines: [new(1, 4), new(5, 4)]);
        var nestedDepth = CreatePortal(host, "DepthSky", new(4, 3, 6, 5));
        var list = new List<Portals.Portal?> { containing, larger, nestedDepth };
        Assert.True(frames.RenderFirstSkyPortal(1, info, list));
        Assert.Equal(("Skybox", true), Assert.Single(host.Rendered));
        Assert.Equal(new Portals.Portal?[] { larger, nestedDepth }, list);
        Assert.Equal(info.SecondaryProjection, host.SkyUniforms!.Projection);
        Assert.Equal(10, host.SkyUniforms.ThickFogDistance);
        Assert.Equal(32, host.SkyUniforms.ThickFogMultiplier);
        Assert.Equal(original, info.ViewUniforms);
    }

    [Fact]
    public void LargestEligibleSkyIsChosenWhenCameraIsOutsideEveryPortal()
    {
        var host = new Recorder();
        var frames = new Portals(host);
        var info = CreateInfo(false);
        var larger = CreatePortal(host, "large", new(18, 18, 20, 20), lines: [new(1, 4), new(5, 4)]);
        var smaller = CreatePortal(host, "small", new(18, 18, 20, 20));
        var list = new List<Portals.Portal?> { larger, smaller };
        Assert.True(frames.RenderFirstSkyPortal(0, info, list));
        Assert.Equal(("large", false), Assert.Single(host.Rendered));
        Assert.Equal(info.ViewUniforms.Projection, host.SkyUniforms!.Projection);
    }

    [Fact]
    public void DepthStencilClearsAndRestoresWithCachedCapsAndMirrorView()
    {
        var host = new Recorder { IsVulkan = true };
        var portal = new Portals.Portal(new("mirror", new(-3, -2, 5, 4), [new(1, 3), new(5, 4)], true, true,
            Portals.CapPlanes.Floor | Portals.CapPlanes.Ceiling, MirrorSide: -1, ZShift: 2), host, _ => false, _ => { });
        var info = CreateInfo(false);
        host.Camera.RenderFlags = 0x02000001;
        portal.SetupStencil(info, true);
        Assert.Equal(1, host.StencilValue);
        Assert.Equal(1, host.RenderedPortals);
        host.Camera.RenderFlags = 4;
        portal.RemoveStencil(info, true);
        Assert.Equal(0x02000004u, host.Camera.RenderFlags);
        Assert.Equal(0, host.StencilValue);
        Assert.Equal(new[] { (0, Portals.StencilOperation.Increment), (1, Portals.StencilOperation.Keep),
            (0, Portals.StencilOperation.Decrement), (0, Portals.StencilOperation.Keep) }, host.Stencil);
        Assert.Equal(1, host.VertexMaps);
        Assert.Equal(1, host.VertexUnmaps);
        Assert.Equal(16, host.Primitives.Count);
        Assert.Equal((Portals.Primitive.TriangleFan, 1, 3, true), host.Primitives[0]);
        Assert.Equal((Portals.Primitive.TriangleFan, 5, 4, false), host.Primitives[1]);
        Assert.Equal((Portals.Primitive.TriangleStrip, 9, 4, true), host.Primitives[2]);
        Assert.Equal(new Vector3(-3, -32767, -2), host.Caps[0][0]);
        Assert.Equal(new Vector3(5, 32767, 4), host.Caps[1][3]);
        Assert.Equal(new[] { 2f, 0f, 2f, 0f }, host.Uploads.Select(x => x.ViewMatrix.M42));
        Assert.Equal(Matrix4x4.Identity, info.ViewUniforms.ViewMatrix);
        Assert.Equal((0f, 1f), host.DepthRanges[^1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnstenciledDepthRestoreMarksAlphaAndLeavesNormalDrawingState(bool depth)
    {
        var host = new Recorder();
        var portal = CreatePortal(host, "Sky", depth: depth);
        var info = CreateInfo(false);
        portal.SetupStencil(info, false);
        portal.RemoveStencil(info, false);
        Assert.Empty(host.Stencil);
        Assert.Equal(depth ? 1 : 0, host.DepthClears);
        if (!depth)
        {
            Assert.Equal(new[] { false, true }, host.DepthTests);
            Assert.Equal(new[] { false, true }, host.DepthMasks);
        }
        Assert.Equal(new[] { Portals.ColorMask.Alpha, Portals.ColorMask.All }, host.Masks);
        Assert.Equal(new[] { true, false }, host.Effects);
        Assert.Equal(Portals.DepthFunction.Less, host.DepthFunctions[^1]);
        Assert.Single(host.Primitives);
    }

    private static Draw.DrawInfo CreateInfo(bool outOfBounds) => new()
    {
        Viewpoint = new(new(new(0, 0, 1), new(5, 4, 1), 0, 0, 1, 0, 1, 0), default, outOfBounds),
        ViewUniforms = new() { ThickFogDistance = 160, ThickFogMultiplier = 2 },
        SecondaryProjection = Matrix4x4.CreateScale(2)
    };

    private static Portals.Portal CreatePortal(Recorder host, string name, Portals.Bounds bounds = default,
        bool depth = true, IReadOnlyList<Portals.Boundary>? lines = null)
        => new(new(name, bounds, lines ?? [new(1, 4)], depth, false, 0), host, _ => true, _ => { });

    private sealed class Recorder : Portals.FrameHost, Portals.StencilHost
    {
        public bool PortalsEnabled { get; set; } = true;
        public bool IsVulkan { get; init; }
        public int StackResets { get; private set; }
        public int VertexMaps { get; private set; }
        public int VertexUnmaps { get; private set; }
        public int StencilValue { get; private set; }
        public int RenderedPortals { get; private set; }
        public int DepthClears { get; private set; }
        public Render.Camera Camera { get; } = new();
        public Draw.Uniforms? SkyUniforms { get; private set; }
        public List<(string, bool)> Rendered { get; } = [];
        public List<string> Log { get; } = [];
        public List<Draw.Uniforms> Uploads { get; } = [];
        public List<(int, Portals.StencilOperation)> Stencil { get; } = [];
        public List<Portals.ColorMask> Masks { get; } = [];
        public List<bool> Effects { get; } = [];
        public List<bool> DepthTests { get; } = [];
        public List<bool> DepthMasks { get; } = [];
        public List<Portals.DepthFunction> DepthFunctions { get; } = [];
        public List<(float, float)> DepthRanges { get; } = [];
        public List<Vector3[]> Caps { get; } = [];
        public List<(Portals.Primitive, int, int, bool)> Primitives { get; } = [];
        public void ResetSectorStacks() => StackResets++;
        public void LogPortal(string message) => Log.Add(message);
        public void RenderPortal(Draw.DrawInfo outer, Portals.Portal portal, bool useStencil)
        {
            Rendered.Add((portal.Geometry.Name, useStencil));
            SkyUniforms = outer.ViewUniforms;
        }
        public Render.Camera? FindCamera(Draw.DrawInfo info) => Camera;
        public void SetPortalTiming(bool start) { }
        public void IncrementRenderedPortals() => RenderedPortals++;
        public void UploadViewpoint(Draw.Uniforms uniforms) => Uploads.Add(uniforms);
        public void SetStencil(int offset, Portals.StencilOperation operation) => Stencil.Add((offset, operation));
        public void AdjustStencilValue(int delta) => StencilValue += delta;
        public void SetColorMask(Portals.ColorMask mask) => Masks.Add(mask);
        public void SetStencilEffect(bool enabled) => Effects.Add(enabled);
        public void EnableTexture(bool enabled) { }
        public void ResetColor() { }
        public void SetDepthFunction(Portals.DepthFunction function) => DepthFunctions.Add(function);
        public void SetDepthMask(bool enabled) => DepthMasks.Add(enabled);
        public void EnableDepthTest(bool enabled) => DepthTests.Add(enabled);
        public void SetDepthRange(float near, float far) => DepthRanges.Add((near, far));
        public void ClearDepth() => DepthClears++;
        public void SetSourceStyle() { }
        public void MapVertices() => VertexMaps++;
        public void UnmapVertices() => VertexUnmaps++;
        public int AllocateCap(ReadOnlySpan<Vector3> vertices) { Caps.Add(vertices.ToArray()); return 5 + Caps.Count * 4; }
        public void DrawPrimitive(Portals.Primitive primitive, int start, int count, bool applyState)
            => Primitives.Add((primitive, start, count, applyState));
    }
}
