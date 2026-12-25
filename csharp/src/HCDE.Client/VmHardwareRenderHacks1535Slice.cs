using System.Numerics;
using HCDE.Playsim;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Flat = HCDE.Client.VmHwFlat1470Slice;
using FlatRender = HCDE.Client.VmHwFlat1471Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using SectorDraw = HCDE.Client.VmHwSectorFlats1472Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;

namespace HCDE.Client;

/// <summary>Collects missing textures and prepares extra hardware floor and ceiling geometry.</summary>
public sealed partial class VmHardwareRenderHacks1535Slice(Fake fakeFlat, VmHardwareRenderHacks1535Slice.Host host)
{
    private const uint SeeThrough = 0x02000000;
    private const int Fullbright = 1;

    public sealed record Sector(Fake.Sector Geometry, int PortalGroup = 0, double? TransparentDoorHeight = null,
        uint? FirstVolumeFlags = null)
    {
        public bool TransparentDoor { get; init; }
        public bool HasFloorPortal { get; init; }
        public bool HasCeilingPortal { get; init; }
        public bool IsTransparentDoor => TransparentDoor || TransparentDoorHeight.HasValue;
    }
    public sealed class Subsector(Sector sector, Sector renderSector, int sectionIndex)
    {
        public Sector Sector { get; } = sector;
        public Sector RenderSector { get; } = renderSector;
        public int SectionIndex { get; } = sectionIndex;
        public IReadOnlyList<Segment> Segments { get; set; } = [];
        public uint? ValidCount { get; set; }
        public bool Degenerate { get; init; }
        public int Index { get; init; }
        public int HackFlags { get; init; }
    }
    public sealed record Segment(Subsector Subsector, Lines.Vertex First, Sector Front, Sector? Back)
    {
        public Subsector? PartnerSubsector { get; init; }
        public bool HasLine { get; init; } = true;
        public int UpperTexture { get; init; }
        public int LowerTexture { get; init; }
        public GapLine? Line { get; init; }
        public bool FrontSide { get; init; } = true;
    }
    public sealed record Side(IReadOnlyList<Segment> Segments);
    public sealed record MissingTexture(Subsector Subsector, Segment? Segment, float PlaneZ);
    public sealed record MissingSegment(int TextureIndex, Segment Segment);
    public sealed record PlaneNode(Subsector Subsector, Flat.PlaneDraw Geometry, PlaneNode? Next);
    public sealed record FloodNode(Segment Segment, int VertexIndex, FloodNode? Next);

    public interface Host
    {
        bool HasDynamicLights { get; }
        Flat.DynamicLights Lights { get; }
        Fake.Sector GetSector(int index);
        bool IsTextureValid(int texture);
        int AllocateVertices(ReadOnlySpan<Flat.Vertex> vertices);
        void ProcessSector(Draw.DrawInfo info, Fake.Sector sector, SectorDraw.Pass plane, FlatRender.Hack hack);
    }

    public int IteratedLights { get; private set; }
    public int DrawnLights { get; private set; }

    public void DispatchRenderHacks(Draw.DrawInfo info)
    {
        Dispatch(info.OtherFloors.Keys, SectorDraw.Pass.Floor, FlatRender.Hack.Plane);
        Dispatch(info.OtherCeilings.Keys, SectorDraw.Pass.Ceiling, FlatRender.Hack.Plane);
        Dispatch(info.FloodFloors.Keys, SectorDraw.Pass.Floor, FlatRender.Hack.Flood);
        Dispatch(info.FloodCeilings.Keys, SectorDraw.Pass.Ceiling, FlatRender.Hack.Flood);

        void Dispatch(IEnumerable<int> sectors, SectorDraw.Pass plane, FlatRender.Hack hack)
        {
            foreach (var index in sectors)
                host.ProcessSector(info, fakeFlat.GetSector(host.GetSector(index), info.Area), plane, hack);
        }
    }

    public int SetupLightsForOtherPlane(Draw.DrawInfo info, Subsector sub, Sky.PlaneEquation plane)
    {
        if (!host.HasDynamicLights || (info.FullbrightFlags & Fullbright) != 0)
            return -1;
        var lights = host.Lights;
        lights.Clear();
        if (sub.SectionIndex < lights.Sections.Count)
        {
            var normal = new Vector3((float)plane.Normal.X, (float)plane.Normal.Z, (float)plane.Normal.Y);
            foreach (var light in lights.Sections[sub.SectionIndex])
            {
                if (light is not { Active: true })
                    continue;
                IteratedLights++;
                DrawnLights += lights.Add(sub.Sector.PortalGroup, normal, (float)plane.D, light, checkSide: true);
            }
        }
        return lights.Upload();
    }

    public int CreateOtherPlaneVertices(Subsector sub, Sky.PlaneEquation plane)
    {
        var vertices = new Flat.Vertex[sub.Segments.Count];
        for (var index = 0; index < vertices.Length; index++)
        {
            var point = sub.Segments[index].First;
            var height = plane.HeightAt(new(point.X, point.Y, 0));
            vertices[index] = new(new((float)point.X, (float)height, (float)point.Y),
                new((float)point.X / 64, (float)-point.Y / 64));
        }
        return host.AllocateVertices(vertices);
    }

    public void AddOtherFloorPlane(Draw.DrawInfo info, int sector, Subsector sub)
        => AddOtherPlane(info, info.OtherFloors, sector, sub, host.GetSector(sector).Floor.Plane);

    public void AddOtherCeilingPlane(Draw.DrawInfo info, int sector, Subsector sub)
        => AddOtherPlane(info, info.OtherCeilings, sector, sub, host.GetSector(sector).Ceiling.Plane);

    private void AddOtherPlane(Draw.DrawInfo info, Dictionary<int, PlaneNode> planes, int sector, Subsector sub,
        Sky.PlaneEquation plane)
    {
        planes.TryGetValue(sector, out var next);
        var light = SetupLightsForOtherPlane(info, sub, plane);
        var vertex = CreateOtherPlaneVertices(sub, plane);
        planes[sector] = new(sub, new(vertex, sub.Segments.Count, light), next);
    }

    public static void AddUpperMissingTexture(Draw.DrawInfo info, Side side, Subsector sub, float backHeight)
        => CollectMissingTexture(info, side, sub, backHeight, upper: true);

    public static void AddLowerMissingTexture(Draw.DrawInfo info, Side side, Subsector sub, float backHeight)
        => CollectMissingTexture(info, side, sub, backHeight, upper: false);

    private static void CollectMissingTexture(Draw.DrawInfo info, Side side, Subsector sub, float backHeight, bool upper)
    {
        if (side.Segments.Count == 0 || side.Segments[0].Back is not { } backSector)
            return;
        if (!upper && backSector.TransparentDoorHeight == backSector.Geometry.Floor.TextureZ)
            return;

        var textures = upper ? info.MissingUpperTextures : info.MissingLowerTextures;
        var segments = upper ? info.MissingUpperSegments : info.MissingLowerSegments;
        foreach (var segment in side.Segments)
        {
            if (!ReferenceEquals(segment.Subsector, sub))
                continue;
            if (!ReferenceEquals(sub.RenderSector, sub.Sector) || !ReferenceEquals(segment.Front, sub.Sector))
                return;
            if (!upper && segment.Back?.FirstVolumeFlags is { } flags &&
                (flags & (VmP3DFloorColormapAdd.FfFix | SeeThrough)) == VmP3DFloorColormapAdd.FfFix)
                return;

            for (var index = 0; index < textures.Count; index++)
            {
                var entry = textures[index];
                if (!ReferenceEquals(entry.Subsector, sub))
                    continue;
                if (upper ? backHeight < entry.PlaneZ : backHeight > entry.PlaneZ)
                    textures[index] = new(sub, segment, backHeight);
                segments.Add(new(index, segment));
                return;
            }
            segments.Add(new(textures.Count, segment));
            textures.Add(new(sub, segment, backHeight));
        }
    }

    public static Flat.PlaneLists<Flat.PlaneDraw> GetOtherPlanes(Draw.DrawInfo info)
        => new(Snapshot(info.OtherFloors, node => node.Next, node => node.Geometry),
            Snapshot(info.OtherCeilings, node => node.Next, node => node.Geometry));

    public static Flat.PlaneLists<int> GetFloodPlanes(Draw.DrawInfo info)
        => new(Snapshot(info.FloodFloors, node => node.Next, node => node.VertexIndex),
            Snapshot(info.FloodCeilings, node => node.Next, node => node.VertexIndex));

    private static Dictionary<int, IReadOnlyList<TValue>> Snapshot<TNode, TValue>(Dictionary<int, TNode> groups,
        Func<TNode, TNode?> next, Func<TNode, TValue> select) where TNode : class
    {
        var result = new Dictionary<int, IReadOnlyList<TValue>>(groups.Count);
        foreach (var (sector, head) in groups)
        {
            var items = new List<TValue>();
            for (TNode? node = head; node is not null; node = next(node))
                items.Add(select(node));
            result.Add(sector, items);
        }
        return result;
    }
}
