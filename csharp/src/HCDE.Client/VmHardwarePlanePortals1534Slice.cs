using System.Numerics;
using Bsp = HCDE.MapLoader.VmMapLoaderLoadGlSubsectorsAndNodes;
using Clip = HCDE.Client.VmVisibilityClipper1463Slice;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Frames = HCDE.Client.VmHardwarePortalStencil1532Slice;
using LinePortals = HCDE.Client.VmHardwareLinePortal1533Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Render = HCDE.Client.VmHardwareSceneRender1527Slice;
using Setup = HCDE.Client.VmHardwareSceneSetup1526Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;
using Sub = HCDE.Client.VmHardwareSubsector1523Slice;

namespace HCDE.Client;

/// <summary>Hardware skybox, stacked-sector, and plane-mirror portal setup and coverage.</summary>
public static class VmHardwarePlanePortals1534Slice
{
    public const byte Seen = 16;
    private const double BamScale = 0x40000000 / 90d;
    private const int InSkyboxFlag = 2;

    public sealed record CoverageMap(IReadOnlyList<Bsp.BspNode> Nodes, Bsp.BspChild Root,
        IReadOnlyList<SubsectorSurface> Subsectors);
    public sealed record SubsectorSurface(int Index, int MapSection, Fake.Sector Sector, int SectionVertexIndex,
        int SectionVertexCount, IReadOnlyList<int> FloorCoverage, IReadOnlyList<int> CeilingCoverage);
    public sealed record Edge(SubsectorSurface Subsector, LinePortals.Line Line);
    public sealed record Context(Frames Frames, Draw Pool, Setup Setup, Host Host, LinePortals.Settings Settings,
        CoverageMap Coverage);

    public interface Host : Frames.StencilHost
    {
        bool SetDepthClamp(bool enabled);
        int FindRenderSubsectorIndex(Projection.Point position);
        SubsectorSurface GetSurface(Sub.Subsector subsector);
        void DrawPortalScene(Draw.DrawInfo info);
        void ClearScreen();
        void SetPlaneNormal(Vector3 normal);
        void DrawIndexedTriangles(int start, int count, bool applyState);
        int AllocatePortalVertices(ReadOnlySpan<Vector3> vertices);
    }

    public sealed record SkyboxOrigin(object Actor, Projection.Point Position,
        Func<double, Projection.Point> InterpolatedPosition, double PreviousYaw, double Yaw, Fake.Sector Sector)
    {
        public int Flags { get; set; }
    }

    public abstract class ScenePortal(Frames.Surface geometry, Context context, IReadOnlyList<LinePortals.Line> aperture,
        Func<Draw.DrawInfo, bool> isSky, bool allowAmbientOcclusion)
        : Frames.Portal(geometry, context.Host, isSky, context.Host.DrawPortalScene, allowAmbientOcclusion)
    {
        protected Context Services { get; } = context;
        protected IReadOnlyList<LinePortals.Line> Aperture { get; } = aperture;
        public abstract bool SetupView(Draw.DrawInfo info, Clip clipper);
        public abstract void Shutdown();

        public override void DrawContents(Draw.DrawInfo inner)
        {
            var clipper = inner.Viewpoint.OutOfBounds ? inner.Radar : inner.Horizontal;
            if (!SetupView(inner, clipper))
            {
                Services.Host.ClearScreen();
                return;
            }

            try
            {
                base.DrawContents(inner);
            }
            finally
            {
                Shutdown();
            }
        }

        protected void UploadView(Draw.DrawInfo info)
        {
            var position = info.Viewpoint.Projection.Position;
            Services.Setup.SetupView(info, Services.Settings.Window, Services.Settings.CameraAngles,
                new((float)position.X, (float)position.Y, (float)position.Z), Services.Settings.PixelStretch,
                (Services.Frames.MirrorFlags & 1) != 0, (Services.Frames.PlaneMirrorFlags & 1) != 0);
        }

        protected void ClearClipper(Draw.DrawInfo info, Clip clipper)
            => LinePortals.ClearClipper(info, clipper, Aperture, Services.Settings, ReferenceEquals(clipper, info.Radar));
    }

    public sealed class Skybox(Frames.Surface geometry, Context context, IReadOnlyList<LinePortals.Line> aperture,
        SkyboxOrigin origin)
        : ScenePortal(geometry with { Name = "Skybox", NeedsDepth = true }, context, aperture, _ => true, false)
    {
        private int _oldMirrorMode;
        private bool _oldClamp;

        public override bool SetupView(Draw.DrawInfo info, Clip clipper)
        {
            var frames = Services.Frames;
            if (frames.SkyboxRecursion >= 3)
                return false;

            var view = info.Viewpoint;
            _oldMirrorMode = frames.PlaneMirrorMode;
            _oldClamp = Services.Host.SetDepthClamp(false);
            frames.OuterViewAllowsOutOfBounds = view.OutOfBounds;
            frames.SkyboxRecursion++;
            frames.PlaneMirrorMode = 0;
            frames.InSkybox = true;
            origin.Flags |= InSkyboxFlag;
            try
            {
                var position = origin.InterpolatedPosition(view.TicFraction);
                var sample = ToPlanePoint(origin.Position);
                var min = origin.Sector.Floor.Plane.HeightAt(sample) + 4;
                var max = origin.Sector.Ceiling.Plane.HeightAt(sample) - 4;
                var z = Math.Min(Math.Max(position.Z, min), max);
                position = position with { Z = z };
                var yawDelta = unchecked((int)(uint)(long)Math.Round((origin.Yaw - origin.PreviousYaw) * BamScale)) / BamScale;
                var yaw = view.Projection.Yaw + origin.PreviousYaw + yawDelta * view.TicFraction;
                info.Viewpoint = view with
                {
                    Projection = view.Projection with { Position = position, Yaw = yaw },
                    ActorPosition = origin.Position, ExtraLight = 0, ViewActor = origin.Actor
                };
                UploadView(info);
                info.Viewpoint = info.Viewpoint with { Projection = info.Viewpoint.Projection with { OffsetPosition = position } };
                Services.Pool.SetViewArea(info);
                ClearClipper(info, clipper);
                Services.Pool.UpdateCurrentMapSection(info);
                return true;
            }
            catch
            {
                Shutdown();
                throw;
            }
        }

        public override void Shutdown()
        {
            Services.Host.SetDepthClamp(_oldClamp);
            origin.Flags &= ~InSkyboxFlag;
            Services.Frames.InSkybox = false;
            Services.Frames.SkyboxRecursion--;
            Services.Frames.PlaneMirrorMode = _oldMirrorMode;
        }
    }

    public sealed class SectorStack(Frames.Surface geometry, Context context, IReadOnlyList<Edge> edges,
        Lines.Vertex displacement, Sky.PlaneSide? side)
        : ScenePortal(geometry with { Name = "Sectorstack", NeedsDepth = true }, context,
            edges.Select(edge => edge.Line).ToArray(), IsStackSky, true), Render.SectorStackPortal
    {
        private readonly List<SubsectorSurface> _subsectors = [];

        public void AddSubsector(Sub.Subsector subsector) => _subsectors.Add(Services.Host.GetSurface(subsector));

        public void SetupCoverage(Draw.DrawInfo info)
        {
            if (side is { } plane)
            {
                foreach (var source in _subsectors)
                {
                    var destinations = plane == Sky.PlaneSide.Floor ? source.FloorCoverage : source.CeilingCoverage;
                    foreach (var index in destinations)
                        MarkSeen(info, Services.Coverage.Subsectors[index]);
                }
            }
            SetCoverage(info, Services.Coverage, Services.Coverage.Root);
        }

        public override bool SetupView(Draw.DrawInfo info, Clip clipper)
        {
            var frames = Services.Frames;
            if (frames.RenderDepth > 100)
                return false;
            var view = info.Viewpoint;
            frames.OuterViewAllowsOutOfBounds = view.OutOfBounds;
            info.Viewpoint = view with
            {
                Projection = view.Projection with
                {
                    Position = Add(view.Projection.Position, displacement),
                    OffsetPosition = Add(view.Projection.OffsetPosition, displacement)
                },
                ActorPosition = Add(view.ActorPosition, displacement), ViewActor = null
            };
            AdjustStack(frames, side, 1);
            try
            {
                if (view.OutOfBounds && edges.Count > 0 && side is { } plane)
                {
                    var surface = SurfaceAt(edges[0].Subsector, plane);
                    var position = ToPlanePoint(info.Viewpoint.Projection.Position);
                    SetClipHeight(info, surface.Plane.HeightAt(position), surface.Plane.Normal.Z > 0 ? -1 : 1);
                }
                UploadView(info);
                SetupCoverage(info);
                ClearClipper(info, clipper);
                var projection = info.Viewpoint.Projection;
                var index = Services.Host.FindRenderSubsectorIndex(view.OutOfBounds ? projection.OffsetPosition : projection.Position);
                if ((info.SubsectorFlags[index] & Seen) == 0)
                {
                    clipper.Add(0, uint.MaxValue);
                    clipper.Blocked = true;
                }
                return true;
            }
            catch
            {
                Shutdown();
                throw;
            }
        }

        public override void DrawPortalStencil(Frames.StencilPass pass)
        {
            if (!Services.Frames.OuterViewAllowsOutOfBounds)
            {
                base.DrawPortalStencil(pass);
                return;
            }
            var plane = StencilSide(Geometry);
            for (var i = 0; i < _subsectors.Count; i++)
                DrawSurface(Services.Host, _subsectors[i], plane, i == 0);
        }

        public override void Shutdown() => AdjustStack(Services.Frames, side, -1);
    }

    public sealed class PlaneMirror(Frames.Surface geometry, Context context, IReadOnlyList<Edge> edges,
        Sky.PlaneEquation origin)
        : ScenePortal(geometry with
            {
                Name = origin.Normal.Z < 0 ? "Planemirror ceiling" : "Planemirror floor",
                NeedsDepth = true,
                MirrorSide = origin.Normal.Z < 0 ? -1 : 1
            }, context, edges.Select(edge => edge.Line).ToArray(), _ => false, true)
    {
        private int _oldMirrorMode;

        public void SetupCoverage(Draw.DrawInfo info)
        {
            foreach (var edge in edges)
                MarkSeen(info, edge.Subsector);
            SetCoverage(info, Services.Coverage, Services.Coverage.Root);
        }

        public override bool SetupView(Draw.DrawInfo info, Clip clipper)
        {
            var frames = Services.Frames;
            if (frames.RenderDepth > Services.Settings.RecursionLimit)
                return false;

            SwapStacks(frames);
            var view = info.Viewpoint;
            frames.OuterViewAllowsOutOfBounds = view.OutOfBounds;
            _oldMirrorMode = frames.PlaneMirrorMode;
            var projection = view.Projection;
            var planeZ = origin.HeightAt(ToPlanePoint(projection.Position));
            info.Viewpoint = view with
            {
                Projection = projection with
                {
                    Position = projection.Position with { Z = 2 * planeZ - projection.Position.Z },
                    OffsetPosition = projection.OffsetPosition with { Z = 2 * planeZ - projection.OffsetPosition.Z }
                },
                ShowViewer = true, ViewActor = null
            };
            frames.PlaneMirrorMode = Geometry.MirrorSide;
            frames.PlaneMirrorFlags++;
            try
            {
                SetClipHeight(info, planeZ, frames.PlaneMirrorMode < 0 ? -1 : 1);
                UploadView(info);
                SetupCoverage(info);
                ClearClipper(info, clipper);
                Services.Pool.UpdateCurrentMapSection(info);
                return true;
            }
            catch
            {
                Shutdown();
                throw;
            }
        }

        public override void DrawPortalStencil(Frames.StencilPass pass)
        {
            var plane = StencilSide(Geometry);
            for (var i = 0; i < edges.Count; i++)
                DrawSurface(Services.Host, edges[i].Subsector, plane, i == 0);

            var host = Services.Host;
            Span<Vector3> vertices = stackalloc Vector3[5];
            foreach (var edge in edges)
            {
                var surface = SurfaceAt(edge.Subsector, plane).Plane;
                var first = PlaneVertex(edge.Line.First, surface);
                var second = PlaneVertex(edge.Line.Second, surface);
                var shift = new Vector3(0, Geometry.ZShift * Geometry.MirrorSide, 0);
                vertices[0] = first;
                vertices[1] = second;
                vertices[2] = second + shift;
                vertices[3] = first + shift;
                vertices[4] = first;
                host.MapVertices();
                int start;
                try
                {
                    start = host.AllocatePortalVertices(vertices);
                }
                finally
                {
                    host.UnmapVertices();
                }
                host.DrawPrimitive(Frames.Primitive.TriangleStrip, start, vertices.Length, host.IsVulkan);
            }
        }

        public override void Shutdown()
        {
            var frames = Services.Frames;
            frames.PlaneMirrorFlags--;
            frames.PlaneMirrorMode = _oldMirrorMode;
            SwapStacks(frames);
        }
    }

    private static byte SetCoverage(Draw.DrawInfo info, CoverageMap coverage, Bsp.BspChild child)
    {
        if (coverage.Nodes.Count == 0)
            return 0;
        if (child.IsSubsector)
            return (byte)(info.SubsectorFlags[child.Index] & Seen);
        var node = coverage.Nodes[child.Index];
        var flags = (byte)(SetCoverage(info, coverage, node.Children[0]) | SetCoverage(info, coverage, node.Children[1]));
        info.NodeFlags[child.Index] = flags;
        return flags;
    }

    private static void MarkSeen(Draw.DrawInfo info, SubsectorSurface surface)
    {
        info.CurrentMapSections[surface.MapSection] = true;
        info.SubsectorFlags[surface.Index] |= Seen;
    }

    private static bool IsStackSky(Draw.DrawInfo info) => info.Level?.ThickFogDistance <= 0;

    private static void AdjustStack(Frames frames, Sky.PlaneSide? side, int delta)
    {
        if (side == Sky.PlaneSide.Floor)
            frames.FloorStackDepth += delta;
        else if (side == Sky.PlaneSide.Ceiling)
            frames.CeilingStackDepth += delta;
    }

    private static void SwapStacks(Frames frames) =>
        (frames.FloorStackDepth, frames.CeilingStackDepth) = (frames.CeilingStackDepth, frames.FloorStackDepth);

    private static void SetClipHeight(Draw.DrawInfo info, double height, float direction)
        => info.ViewUniforms = info.ViewUniforms with
        {
            ClipHeight = (float)height,
            ClipHeightDirection = direction,
            ClipLine = info.ViewUniforms.ClipLine with { X = -1000001f }
        };

    private static Sky.PlaneSide StencilSide(Frames.Surface geometry) =>
        (geometry.Planes & Frames.CapPlanes.Ceiling) != 0 ? Sky.PlaneSide.Ceiling : Sky.PlaneSide.Floor;

    private static Fake.Surface SurfaceAt(SubsectorSurface subsector, Sky.PlaneSide side) =>
        side == Sky.PlaneSide.Floor ? subsector.Sector.Floor : subsector.Sector.Ceiling;

    private static void DrawSurface(Host host, SubsectorSurface subsector, Sky.PlaneSide side, bool applyState)
    {
        var surface = SurfaceAt(subsector, side);
        var normal = surface.Plane.Normal;
        host.SetPlaneNormal(new((float)normal.X, (float)normal.Z, (float)normal.Y));
        host.DrawIndexedTriangles(surface.IndexBuffer + subsector.SectionVertexIndex, subsector.SectionVertexCount, applyState);
    }

    private static Vector3 PlaneVertex(Lines.Vertex point, Sky.PlaneEquation plane) =>
        new((float)point.X, (float)plane.HeightAt(new(point.X, point.Y, 0)), (float)point.Y);

    private static Sky.Point ToPlanePoint(Projection.Point point) => new(point.X, point.Y, point.Z);

    private static Projection.Point Add(Projection.Point point, Lines.Vertex displacement) =>
        point with { X = point.X + displacement.X, Y = point.Y + displacement.Y };
}
