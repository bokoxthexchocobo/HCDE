using HCDE.MapLoader;
using HCDE.Playsim;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Sub = HCDE.Client.VmHardwareSubsector1523Slice;

namespace HCDE.Client;

public sealed partial class VmHardwareRenderHacks1535Slice
{
    public sealed class FloorCollection(Subsector viewSubsector)
    {
        public Subsector ViewSubsector { get; } = viewSubsector;
        public List<Segment> LowerSegments { get; } = [];
        public bool InView { get; internal set; }
    }

    public interface SubsectorRepairHost
    {
        Subsector FindRenderSubsector(Projection.Point position);
        void ProcessLowerMiniseg(Draw.DrawInfo info, Segment segment, Sector front, Sector back);
    }

    public static void AddHackedSubsector(Draw.DrawInfo info, Subsector sub, int mapType)
    {
        if (mapType != VmMapLoaderLoadLevelPreamble.MapTypeHexen)
            info.SubsectorHacks.Add(sub);
    }

    public static bool CheckAnchorFloor(Subsector sub) => CheckAnchor(sub, ceiling: false);

    public static bool CheckAnchorCeiling(Subsector sub) => CheckAnchor(sub, ceiling: true);

    private static bool CheckAnchor(Subsector sub, bool ceiling)
    {
        if (sub.HackFlags == 3)
            return true;
        if (sub.Degenerate)
            return false;

        foreach (var segment in sub.Segments)
        {
            if (segment.PartnerSubsector is not { } partner)
                return true;
            if (!partner.Degenerate && segment.HasLine && !ReferenceEquals(sub.RenderSector, partner.RenderSector) &&
                !ReferenceEquals(sub.Sector, partner.Sector) && !SameVisplane(sub.RenderSector, partner.RenderSector, ceiling))
                return true;
        }
        return false;
    }

    public static bool CollectSubsectorsFloor(Draw.DrawInfo info, Subsector sub, Sector anchor, uint validCount,
        FloorCollection floor)
        => CollectSubsectors(info, sub, anchor, validCount, ceiling: false, floor);

    public static bool CollectSubsectorsCeiling(Draw.DrawInfo info, Subsector sub, Sector anchor, uint validCount)
        => CollectSubsectors(info, sub, anchor, validCount, ceiling: true, floor: null);

    private static bool CollectSubsectors(Draw.DrawInfo info, Subsector sub, Sector anchor, uint validCount,
        bool ceiling, FloorCollection? floor)
    {
        var stack = new Stack<(Subsector Subsector, int NextSegment, Segment? DeferredMiniseg)>();
        if (Enter(sub))
            stack.Push((sub, 0, null));

        while (stack.TryPop(out var frame))
        {
            var current = frame.Subsector;
            if (frame.DeferredMiniseg is { } deferred)
                floor!.LowerSegments.Add(deferred);

            for (var index = frame.NextSegment; index < current.Segments.Count; index++)
            {
                var segment = current.Segments[index];
                if (segment.PartnerSubsector is not { } partner)
                    continue;
                var candidateAnchor = CheckAnchor(partner, ceiling);
                if (candidateAnchor && ReferenceEquals(current.RenderSector, partner.RenderSector) &&
                    !SameVisplane(current.RenderSector, anchor, ceiling))
                    return false;

                var lowerMiniseg = floor is not null && (!segment.HasLine ||
                    (ReferenceEquals(segment.Front, segment.Back) && !ReferenceEquals(current.RenderSector, partner.RenderSector)));
                if (!candidateAnchor && partner.ValidCount != validCount && Enter(partner))
                {
                    stack.Push((current, index + 1, lowerMiniseg ? segment : null));
                    stack.Push((partner, 0, null));
                    break;
                }
                if (lowerMiniseg)
                    floor!.LowerSegments.Add(segment);
            }
        }
        return true;

        bool Enter(Subsector candidate)
        {
            candidate.ValidCount = validCount;
            if (candidate.Degenerate)
                return true;
            if ((info.SubsectorFlags[candidate.Index] & (byte)Sub.RenderFlags.Processed) == 0)
                return false;
            if (!SameVisplane(candidate.RenderSector, anchor, ceiling))
            {
                if (floor is not null && ReferenceEquals(candidate, floor.ViewSubsector) &&
                    info.Viewpoint.Projection.Position.Z < anchor.Geometry.Floor.TextureZ)
                    floor.InView = true;
                info.HandledSubsectors.Add(candidate);
            }
            return true;
        }
    }

    public static void ProcessLowerMinisegs(Draw.DrawInfo info, IReadOnlyList<Segment> lowerSegments,
        Lines.State renderState, SubsectorRepairHost repairHost)
    {
        foreach (var segment in lowerSegments)
        {
            repairHost.ProcessLowerMiniseg(info, segment, segment.Subsector.RenderSector,
                segment.PartnerSubsector!.RenderSector);
            renderState.RenderedLines++;
        }
    }

    public uint HandleHackedSubsectors(Draw.DrawInfo info, Lines.State renderState, uint validCount,
        SubsectorRepairHost repairHost)
    {
        var viewSubsector = repairHost.FindRenderSubsector(info.Viewpoint.Projection.Position);
        validCount++;
        foreach (var sub in info.SubsectorHacks)
        {
            if (sub.ValidCount == validCount || !CheckAnchorFloor(sub))
                continue;
            info.HandledSubsectors.Clear();
            var floor = new FloorCollection(viewSubsector);
            if (!CollectSubsectorsFloor(info, sub, sub.RenderSector, validCount, floor))
                continue;

            AddHandledPlanes(info, sub.RenderSector.Geometry.Id, ceiling: false);
            if (floor.InView)
                ProcessLowerMinisegs(info, floor.LowerSegments, renderState, repairHost);
        }

        validCount++;
        foreach (var sub in info.SubsectorHacks)
        {
            if (sub.ValidCount == validCount || !CheckAnchorCeiling(sub))
                continue;
            info.HandledSubsectors.Clear();
            if (CollectSubsectorsCeiling(info, sub, sub.RenderSector, validCount))
                AddHandledPlanes(info, sub.RenderSector.Geometry.Id, ceiling: true);
        }

        info.SubsectorHacks.Clear();
        return validCount;
    }

    private static bool SameVisplane(Sector first, Sector second, bool ceiling)
    {
        var firstPlane = Surface(first.Geometry, ceiling);
        var secondPlane = Surface(second.Geometry, ceiling);
        return firstPlane.Texture == secondPlane.Texture && firstPlane.TextureZ == secondPlane.TextureZ &&
            EffectiveLight(first, firstPlane) == EffectiveLight(second, secondPlane);
    }

    private static int EffectiveLight(Sector sector, VmHardwareFakeFlat1466Slice.Surface plane)
        => (plane.Flags & VmPSectorPointColorSpecial.PlanefAbslighting) != 0
            ? plane.Light
            : Math.Clamp(sector.Geometry.Light + plane.Light, short.MinValue, short.MaxValue);
}
