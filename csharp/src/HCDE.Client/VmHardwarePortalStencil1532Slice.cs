using System.Numerics;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Render = HCDE.Client.VmHardwareSceneRender1527Slice;

namespace HCDE.Client;

/// <summary>Schedules hardware portals and renders their stencil and depth passes.</summary>
public sealed class VmHardwarePortalStencil1532Slice(VmHardwarePortalStencil1532Slice.FrameHost frameHost)
{
    [Flags]
    public enum CapPlanes { Floor = 1, Ceiling = 2 }
    public enum StencilPass { Stencil, DepthClear, DepthRestore, AllInOne }
    public enum StencilOperation { Keep, Increment, Decrement }
    public enum DepthFunction { Less, LessOrEqual, Always }
    public enum ColorMask { None, Alpha, All }
    public enum Primitive { TriangleFan, TriangleStrip }
    public readonly record struct Boundary(int VertexIndex, int VertexCount);
    public readonly record struct Bounds(double Left, double Top, double Right, double Bottom);
    public sealed record Surface(string Name, Bounds Bounds, IReadOnlyList<Boundary> Lines,
        bool NeedsDepth, bool NeedsCap, CapPlanes Planes, int MirrorSide = 0, float ZShift = .1f);

    public interface FrameHost
    {
        bool PortalsEnabled { get; }
        void ResetSectorStacks();
        void LogPortal(string message);
        void RenderPortal(Draw.DrawInfo outer, Portal portal, bool useStencil);
    }

    public interface StencilHost
    {
        bool IsVulkan { get; }
        Render.Camera? FindCamera(Draw.DrawInfo info);
        void SetPortalTiming(bool start);
        void IncrementRenderedPortals();
        void UploadViewpoint(Draw.Uniforms uniforms);
        void SetStencil(int offset, StencilOperation operation);
        void AdjustStencilValue(int delta);
        void SetColorMask(ColorMask mask);
        void SetStencilEffect(bool enabled);
        void EnableTexture(bool enabled);
        void ResetColor();
        void SetDepthFunction(DepthFunction function);
        void SetDepthMask(bool enabled);
        void EnableDepthTest(bool enabled);
        void SetDepthRange(float near, float far);
        void ClearDepth();
        void SetSourceStyle();
        void MapVertices();
        void UnmapVertices();
        int AllocateCap(ReadOnlySpan<Vector3> vertices);
        void DrawPrimitive(Primitive primitive, int start, int count, bool applyState);
    }

    private bool _logPortals;
    private int _indent;
    public int RenderDepth { get; private set; }
    public bool InSkybox { get; set; }
    public int MirrorFlags { get; internal set; }
    public int PlaneMirrorFlags { get; set; }
    public bool OuterViewAllowsOutOfBounds { get; internal set; }
    public int SkyboxRecursion { get; internal set; }
    public int PlaneMirrorMode { get; internal set; }
    public int FloorStackDepth { get; internal set; }
    public int CeilingStackDepth { get; internal set; }

    public void RequestDiagnostics() => _logPortals = true;

    public void StartFrame()
    {
        if (RenderDepth == 0)
        {
            InSkybox = false;
            FloorStackDepth = CeilingStackDepth = 0;
            frameHost.ResetSectorStacks();
        }
        RenderDepth++;
    }

    public void EndFrame(Draw.DrawInfo outer, List<Portal?> portals)
    {
        var log = _logPortals;
        if (log)
        {
            Log($"{portals.Count} portals, depth = {RenderDepth}");
            Log("{");
            _indent += 2;
        }

        try
        {
            while (portals.Count > 0)
            {
                var portal = portals[^1];
                portals.RemoveAt(portals.Count - 1);
                if (portal is null)
                    break;
                if (log)
                    Log($"Processing {portal.Geometry.Name}, depth = {RenderDepth}");
                if (portal.Geometry.Lines.Count > 0)
                    RenderPortal(outer, portal, useStencil: true);
            }
        }
        finally
        {
            RenderDepth--;
            if (log)
            {
                _indent -= 2;
                Log("}");
                if (_indent == 0)
                    _logPortals = false;
            }
        }
    }

    public bool RenderFirstSkyPortal(int recursion, Draw.DrawInfo outer, List<Portal?> portals)
    {
        var useStencil = outer.Viewpoint.OutOfBounds;
        var viewpoint = outer.Viewpoint.Projection;
        var point = useStencil ? viewpoint.OffsetPosition : viewpoint.Position;
        Portal? best = null;
        var bestIndex = -1;
        for (var index = portals.Count - 1; index >= 0; index--)
        {
            if (portals[index] is not { } portal || portal.Geometry.Lines.Count == 0 || !portal.IsSky(outer) ||
                (recursion != 0 && portal.Geometry.NeedsDepth))
                continue;
            if (best is null || portal.Geometry.Lines.Count > best.Geometry.Lines.Count)
            {
                best = portal;
                bestIndex = index;
            }
            var bounds = portal.Geometry.Bounds;
            if (point.X >= bounds.Left && point.X <= bounds.Right && point.Y >= bounds.Top && point.Y <= bounds.Bottom)
            {
                best = portal;
                bestIndex = index;
                break;
            }
        }

        if (best is null)
            return false;
        portals.RemoveAt(bestIndex);
        var original = outer.ViewUniforms;
        var perspectiveSky = useStencil && best.Geometry.Name is "Sky" or "Skybox";
        outer.ViewUniforms = original with
        {
            Projection = perspectiveSky ? outer.SecondaryProjection : original.Projection,
            ThickFogDistance = original.ThickFogDistance / 16,
            ThickFogMultiplier = original.ThickFogMultiplier * 16
        };
        try
        {
            RenderPortal(outer, best, useStencil);
        }
        finally
        {
            outer.ViewUniforms = outer.ViewUniforms with
            {
                Projection = perspectiveSky ? original.Projection : outer.ViewUniforms.Projection,
                ThickFogDistance = original.ThickFogDistance,
                ThickFogMultiplier = original.ThickFogMultiplier
            };
        }
        return true;
    }

    private void RenderPortal(Draw.DrawInfo outer, Portal portal, bool useStencil)
    {
        if (frameHost.PortalsEnabled)
            frameHost.RenderPortal(outer, portal, useStencil);
    }

    private void Log(string message) => frameHost.LogPortal(new string(' ', _indent) + message);

    public class Portal(Surface geometry, StencilHost host, Func<Draw.DrawInfo, bool> isSky,
        Action<Draw.DrawInfo> drawContents, bool allowAmbientOcclusion = true) : Render.Portal
    {
        private const uint MaybeInvisible = 0x02000000;
        private Boundary[]? _primitives;
        private int? _bottomCap;
        private int? _topCap;
        private uint _savedVisibility;

        public Surface Geometry { get; } = geometry;
        public bool AllowAmbientOcclusion { get; } = allowAmbientOcclusion;
        public bool IsSky(Draw.DrawInfo info) => isSky(info);
        public virtual void DrawContents(Draw.DrawInfo inner) => drawContents(inner);

        public virtual void DrawPortalStencil(StencilPass pass)
        {
            if (_primitives is null)
            {
                var primitives = Geometry.Lines.ToArray();
                if (HasCaps && Geometry.Planes != 0)
                {
                    host.MapVertices();
                    try
                    {
                        if ((Geometry.Planes & CapPlanes.Floor) != 0)
                            _bottomCap = AllocateCap(-32767);
                        if ((Geometry.Planes & CapPlanes.Ceiling) != 0)
                            _topCap = AllocateCap(32767);
                    }
                    finally
                    {
                        host.UnmapVertices();
                    }
                }
                _primitives = primitives;
            }

            for (var index = 0; index < _primitives.Length; index++)
            {
                var boundary = _primitives[index];
                host.DrawPrimitive(Primitive.TriangleFan, boundary.VertexIndex, boundary.VertexCount, index == 0);
            }
            if (!HasCaps)
                return;
            var restore = pass == StencilPass.DepthRestore;
            if (restore)
                host.SetDepthRange(1, 1);
            try
            {
                if (_bottomCap is { } bottom)
                    host.DrawPrimitive(Primitive.TriangleStrip, bottom, 4, host.IsVulkan);
                if (_topCap is { } top)
                    host.DrawPrimitive(Primitive.TriangleStrip, top, 4, host.IsVulkan);
            }
            finally
            {
                if (restore)
                    host.SetDepthRange(0, 1);
            }
        }

        public void SetupStencil(Draw.DrawInfo outer, bool useStencil)
        {
            host.SetPortalTiming(true);
            try
            {
                host.IncrementRenderedPortals();
                if (useStencil)
                {
                    WithMirrorOffset(outer, () => SetupStencilPasses());
                }
                else if (!Geometry.NeedsDepth)
                {
                    host.SetDepthMask(false);
                    host.EnableDepthTest(false);
                }

                _savedVisibility = (host.FindCamera(outer)?.RenderFlags ?? 0) & MaybeInvisible;
            }
            finally
            {
                host.SetPortalTiming(false);
            }
        }

        private void SetupStencilPasses()
        {
            host.SetStencil(0, StencilOperation.Increment);
            host.SetColorMask(ColorMask.None);
            host.SetStencilEffect(true);
            host.EnableTexture(false);
            host.ResetColor();
            host.SetDepthFunction(DepthFunction.Less);

            if (Geometry.NeedsDepth)
            {
                host.SetDepthMask(false);
                DrawPortalStencil(StencilPass.Stencil);
                host.SetStencil(1, StencilOperation.Keep);
                host.SetDepthMask(true);
                host.SetDepthRange(1, 1);
                host.SetDepthFunction(DepthFunction.Always);
                DrawPortalStencil(StencilPass.DepthClear);
                host.EnableTexture(true);
                host.SetDepthRange(0, 1);
                host.SetDepthFunction(DepthFunction.Less);
                host.SetColorMask(ColorMask.All);
                host.SetStencilEffect(false);
            }
            else
            {
                host.SetDepthMask(true);
                DrawPortalStencil(StencilPass.AllInOne);
                host.SetStencil(1, StencilOperation.Keep);
                host.EnableTexture(true);
                host.SetColorMask(ColorMask.All);
                host.SetStencilEffect(false);
                host.EnableDepthTest(false);
                host.SetDepthMask(false);
            }
            host.AdjustStencilValue(1);
        }

        public void RemoveStencil(Draw.DrawInfo outer, bool useStencil)
        {
            host.SetPortalTiming(true);
            try
            {
                if (host.FindCamera(outer) is { } camera)
                    camera.RenderFlags = (camera.RenderFlags & ~MaybeInvisible) | _savedVisibility;

                if (useStencil)
                    WithMirrorOffset(outer, RemoveStencilPasses);
                else
                    RestoreDepthWithoutStencil();
            }
            finally
            {
                host.SetPortalTiming(false);
            }
        }

        private void RemoveStencilPasses()
        {
            host.SetColorMask(ColorMask.None);
            host.SetStencilEffect(false);
            host.ResetColor();
            host.EnableTexture(false);
            if (Geometry.NeedsDepth)
            {
                host.SetDepthRange(1, 1);
                host.SetDepthFunction(DepthFunction.Always);
                DrawPortalStencil(StencilPass.DepthClear);
            }
            else
            {
                host.EnableDepthTest(true);
            }

            host.SetDepthFunction(DepthFunction.LessOrEqual);
            host.SetDepthRange(0, 1);
            host.SetStencil(0, StencilOperation.Decrement);
            DrawPortalStencil(StencilPass.DepthRestore);
            host.SetDepthFunction(DepthFunction.Less);
            host.EnableTexture(true);
            host.SetStencilEffect(false);
            host.SetColorMask(ColorMask.All);
            host.AdjustStencilValue(-1);
            host.SetStencil(0, StencilOperation.Keep);
        }

        private void RestoreDepthWithoutStencil()
        {
            if (Geometry.NeedsDepth)
            {
                host.ClearDepth();
            }
            else
            {
                host.EnableDepthTest(true);
                host.SetDepthMask(true);
            }
            host.ResetColor();
            host.SetDepthFunction(DepthFunction.LessOrEqual);
            host.SetDepthRange(0, 1);
            host.SetColorMask(ColorMask.Alpha);
            host.SetStencilEffect(true);
            host.EnableTexture(false);
            host.SetSourceStyle();
            DrawPortalStencil(StencilPass.DepthRestore);
            host.SetStencilEffect(false);
            host.EnableTexture(true);
            host.SetColorMask(ColorMask.All);
            host.SetDepthFunction(DepthFunction.Less);
        }

        private bool HasCaps => Geometry.NeedsCap && Geometry.Lines.Count > 1;

        private int AllocateCap(float height)
        {
            var box = Geometry.Bounds;
            Span<Vector3> vertices =
            [
                new((float)box.Left, height, (float)box.Top), new((float)box.Right, height, (float)box.Top),
                new((float)box.Left, height, (float)box.Bottom), new((float)box.Right, height, (float)box.Bottom)
            ];
            return host.AllocateCap(vertices);
        }

        private void WithMirrorOffset(Draw.DrawInfo outer, Action draw)
        {
            if (Geometry.MirrorSide == 0)
            {
                draw();
                return;
            }
            var view = outer.ViewUniforms.ViewMatrix;
            var offset = Matrix4x4.CreateTranslation(0, -Geometry.ZShift * Geometry.MirrorSide, 0);
            outer.ViewUniforms = outer.ViewUniforms with { ViewMatrix = offset * view };
            try
            {
                host.UploadViewpoint(outer.ViewUniforms);
                draw();
            }
            finally
            {
                outer.ViewUniforms = outer.ViewUniforms with { ViewMatrix = view };
                host.UploadViewpoint(outer.ViewUniforms);
            }
        }
    }
}
