using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;

namespace HCDE.Client;

public sealed partial class VmHardwareRenderHacks1535Slice
{
    public bool DoOneSectorUpper(Draw.DrawInfo info, Subsector sub, float height, uint validCount) =>
        TraverseMissingPlane(info, sub, height, validCount, ceiling: true, bridge: false);

    public bool DoOneSectorLower(Draw.DrawInfo info, Subsector sub, float height, uint validCount) =>
        TraverseMissingPlane(info, sub, height, validCount, ceiling: false, bridge: false);

    public bool DoFakeBridge(Draw.DrawInfo info, Subsector sub, float height, uint validCount) =>
        TraverseMissingPlane(info, sub, height, validCount, ceiling: false, bridge: true);

    public bool DoFakeCeilingBridge(Draw.DrawInfo info, Subsector sub, float height, uint validCount) =>
        TraverseMissingPlane(info, sub, height, validCount, ceiling: true, bridge: true);

    public uint HandleMissingTextures(Draw.DrawInfo info, uint validCount)
    {
        Repair(info.MissingUpperTextures, ceiling: true);
        Repair(info.MissingLowerTextures, ceiling: false);
        return validCount;

        void Repair(List<MissingTexture> entries, bool ceiling)
        {
            for (var index = 0; index < entries.Count; index++)
            {
                var entry = entries[index];
                if (entry.Segment is not { } segment)
                    continue;
                info.HandledSubsectors.Clear();
                validCount++;
                var viewerZ = info.Viewpoint.Projection.Position.Z;
                if (ceiling ? entry.PlaneZ > viewerZ : entry.PlaneZ < viewerZ)
                {
                    entry.Subsector.ValidCount = validCount;
                    var closed = ceiling
                        ? DoOneSectorUpper(info, entry.Subsector, entry.PlaneZ, validCount)
                        : DoOneSectorLower(info, entry.Subsector, entry.PlaneZ, validCount);
                    if (closed)
                    {
                        AddHandledPlanes(info, segment.Back!.Geometry.Id, ceiling);
                        MarkRepaired(entries, index, info.HandledSubsectors);
                        continue;
                    }
                }

                if (segment.PartnerSubsector is not { } back)
                    continue;
                validCount++;
                info.HandledSubsectors.Clear();
                var resolved = fakeFlat.GetSector(segment.Front.Geometry, info.Area);
                var height = (float)Surface(resolved, ceiling).TextureZ;
                back.ValidCount = validCount;
                var bridged = ceiling ? DoFakeCeilingBridge(info, back, height, validCount)
                    : DoFakeBridge(info, back, height, validCount);
                if (bridged)
                    AddHandledPlanes(info, resolved.Id, ceiling);
            }
        }
    }

    private bool TraverseMissingPlane(Draw.DrawInfo info, Subsector sub, float height, uint validCount,
        bool ceiling, bool bridge)
    {
        if (!HasClosedBoundary(sub))
            return false;

        var pending = new Stack<(Subsector Subsector, int NextSegment)>();
        var current = sub;
        var index = 0;
        var rejectLower = ceiling != bridge;
        while (true)
        {
            if (index == current.Segments.Count)
            {
                info.HandledSubsectors.Add(current);
                if (!pending.TryPop(out var parent))
                    return true;
                (current, index) = parent;
                continue;
            }

            var segment = current.Segments[index++];
            var partner = segment.PartnerSubsector!;
            if (partner.ValidCount == validCount)
                continue;
            partner.ValidCount = validCount;

            if (segment.HasLine && !ReferenceEquals(segment.Front, segment.Back))
            {
                var resolved = fakeFlat.GetSector(segment.Back!.Geometry, info.Area, back: true);
                var surface = Surface(resolved, ceiling);
                if (surface.Plane.Normal.X != 0 || surface.Plane.Normal.Y != 0)
                    return false;
                var neighborHeight = surface.TextureZ;
                if (rejectLower ? neighborHeight < height : neighborHeight > height)
                    return false;
                if (neighborHeight == height)
                {
                    if (!bridge && host.IsTextureValid(ceiling ? segment.UpperTexture : segment.LowerTexture))
                        return false;
                    continue;
                }
            }
            if (!HasClosedBoundary(partner))
                return false;
            pending.Push((current, index));
            current = partner;
            index = 0;
        }
    }

    private static bool HasClosedBoundary(Subsector sub)
    {
        foreach (var segment in sub.Segments)
        {
            if (segment.Back is null || segment.PartnerSubsector is null)
                return false;
        }
        return true;
    }

    private void AddHandledPlanes(Draw.DrawInfo info, int sector, bool ceiling)
    {
        foreach (var sub in info.HandledSubsectors)
        {
            if (ceiling)
                AddOtherCeilingPlane(info, sector, sub);
            else
                AddOtherFloorPlane(info, sector, sub);
        }
    }

    private static void MarkRepaired(List<MissingTexture> entries, int index, List<Subsector> handled)
    {
        if (handled.Count == 1)
        {
            entries[index] = entries[index] with { Segment = null };
            return;
        }
        var repaired = new HashSet<Subsector>(handled, ReferenceEqualityComparer.Instance);
        for (var i = 0; i < entries.Count; i++)
        {
            if (repaired.Contains(entries[i].Subsector))
                entries[i] = entries[i] with { Segment = null };
        }
    }

    private static Fake.Surface Surface(Fake.Sector sector, bool ceiling) => ceiling ? sector.Ceiling : sector.Floor;
}
