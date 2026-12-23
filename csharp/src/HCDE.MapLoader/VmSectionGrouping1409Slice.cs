using static HCDE.MapLoader.VmSectionOutlines1408Slice;

namespace HCDE.MapLoader;

/// <summary>Subsector connectivity and section grouping from r_data/r_sections.cpp.</summary>
public sealed class VmSectionGrouping1409Slice
{
    public readonly record struct Bounds(double Left, double Top, double Right, double Bottom)
    {
        public double DistanceTo(Bounds other)
        {
            if (!(other.Left > Right || other.Right < Left || other.Top > Bottom || other.Bottom < Top)) return 0;
            return Math.Max(Math.Min(Math.Abs(Left - other.Right), Math.Abs(Right - other.Left)),
                Math.Min(Math.Abs(Top - other.Bottom), Math.Abs(Bottom - other.Top)));
        }
    }

    public sealed class Work(Section section, Bounds bounds, int index)
    {
        public Section Section { get; } = section;
        public Bounds BoundingBox { get; } = bounds;
        public int Index { get; } = index;
        internal List<int> OwnedSubsectors { get; set; } = [.. section.Subsectors];
        public IReadOnlyList<int> RemainingSubsectors => OwnedSubsectors.AsReadOnly();
    }

    public sealed record Group(IReadOnlyList<Work> Sections, IReadOnlyList<int> Subsectors);
    private readonly List<Work> work = [];
    private readonly List<Group> groups = [];
    private readonly int[] groupForSection;
    public IReadOnlyList<Work> WorkItems => work.AsReadOnly();
    public IReadOnlyList<Group> Groups => groups.AsReadOnly();
    public IReadOnlyList<int> GroupForSection => Array.AsReadOnly(groupForSection);

    public VmSectionGrouping1409Slice(IReadOnlyList<Section> sections, IReadOnlyList<Bounds> bounds)
    {
        ArgumentNullException.ThrowIfNull(sections);
        ArgumentNullException.ThrowIfNull(bounds);
        if (sections.Count == 0) throw new ArgumentException("Section grouping requires at least one section.", nameof(sections));
        if (sections.Count != bounds.Count) throw new ArgumentException("One outer-loop bound is required per section.", nameof(bounds));
        for (var i = 0; i < sections.Count; i++) work.Add(new(sections[i], bounds[i], i));
        groupForSection = new int[sections.Count];
    }

    public static int MakeKey(int sector, int mapSection) => unchecked(sector + (mapSection << 16));
    public static int MakeKey(Subsector sub) => MakeKey(sub.RenderSector, sub.MapSection);

    public static Dictionary<int, List<int>> GroupSubsectors(IReadOnlyList<Subsector> subsectors)
    {
        ArgumentNullException.ThrowIfNull(subsectors);
        var result = new Dictionary<int, List<int>>();
        for (var i = 0; i < subsectors.Count; i++)
        {
            var key = MakeKey(subsectors[i]);
            if (!result.TryGetValue(key, out var list)) result.Add(key, list = []);
            list.Add(i);
        }
        return result;
    }

    public static void CompileSections(List<int> list, IList<int[]> rawSections,
        IReadOnlyList<Subsector> subsectors, bool noSectionMerge)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(rawSections);
        ArgumentNullException.ThrowIfNull(subsectors);
        var indices = new Dictionary<Subsector, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < subsectors.Count; i++) indices.Add(subsectors[i], i);
        while (list.Count > 0)
        {
            var sublist = new List<int>();
            var seglist = new List<Segment>();
            var index = list[^1];
            list.RemoveAt(list.Count - 1);
            void Collect(Subsector sub)
            {
                sublist.Add(indices[sub]);
                foreach (var segment in sub.Segments)
                    if (segment.Partner is { } partner && segment.Owner.RenderSector == partner.Owner.RenderSector)
                        if (segment.Sidedef is null || !noSectionMerge) seglist.Add(partner);
            }
            Collect(subsectors[index]);
            for (var i = 0; i < seglist.Count; i++)
            {
                var partnerIndex = indices[seglist[i].Owner];
                for (var j = 0; j < list.Count; j++)
                    if (partnerIndex == list[j])
                    {
                        Collect(subsectors[partnerIndex]);
                        list.RemoveAt(j--);
                    }
            }
            rawSections.Add(sublist.ToArray());
        }
    }

    public void GroupSections()
    {
        var first = work[0];
        var workingSet = new List<Work> { first };
        Array.Fill(groupForSection, -1);
        for (var i = 1; i < work.Count; i++)
        {
            var item = work[i];
            if (item.Section.Lines.Count == 0) continue;
            if (item.Section.Sector == first.Section.Sector && item.Section.MapSection == first.Section.MapSection)
                workingSet.Add(item);
            else
            {
                GroupWorkingSet(workingSet);
                workingSet.Clear();
                first = item;
                workingSet.Add(first);
            }
        }
        GroupWorkingSet(workingSet);
    }

    private void GroupWorkingSet(List<Work> workingSet)
    {
        ArgumentNullException.ThrowIfNull(workingSet);
        if (workingSet.Count == 1)
        {
            var item = workingSet[0];
            groupForSection[item.Index] = groups.Count;
            var subsectors = item.OwnedSubsectors;
            item.OwnedSubsectors = [];
            groups.Add(new(workingSet.ToArray(), subsectors.AsReadOnly()));
            workingSet.Clear();
            return;
        }
        while (workingSet.Count > 0)
        {
            var seed = workingSet[0];
            var build = new List<Work> { seed };
            groupForSection[seed.Index] = groups.Count;
            var subsectors = seed.OwnedSubsectors;
            seed.OwnedSubsectors = [];
            workingSet.RemoveAt(0);
            for (var j = 0; j < build.Count; j++)
            {
                var current = build[j];
                for (var i = 0; i < workingSet.Count; i++)
                {
                    var candidate = workingSet[i];
                    if (current.BoundingBox.DistanceTo(candidate.BoundingBox) < 256 ||
                        CheckForSharedSidedef(current.Section, candidate.Section))
                    {
                        build.Add(candidate);
                        groupForSection[candidate.Index] = groups.Count;
                        subsectors.AddRange(candidate.OwnedSubsectors);
                        workingSet.RemoveAt(i--);
                    }
                }
            }
            groups.Add(new(build.AsReadOnly(), subsectors.AsReadOnly()));
        }
    }

    public static bool CheckForSharedSidedef(Section first, Section second)
    {
        foreach (var line in first.Lines)
            if (line.Sidedef is not null)
                foreach (var other in second.Lines)
                    if (ReferenceEquals(line.Sidedef, other.Sidedef)) return true;
        return false;
    }
}
