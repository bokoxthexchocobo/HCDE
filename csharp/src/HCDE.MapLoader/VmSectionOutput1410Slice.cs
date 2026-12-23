using static HCDE.MapLoader.VmSectionOutlines1408Slice;
using static HCDE.MapLoader.VmSectionGrouping1409Slice;

namespace HCDE.MapLoader;

/// <summary>Section compilation, outer-loop bounds and final section output from r_sections.cpp.</summary>
public sealed class VmSectionOutput1410Slice
{
    public sealed record LineSides(int Front, int? Back);
    public sealed record SideResource(Side Side, int Sector, LineSides? Linedef);
    public readonly record struct LoopWork(Bounds BoundingBox, uint BoundingLoopStart);
    public sealed class OutputLine(Vertex start, Vertex end, Side? side)
    {
        public Vertex Start { get; } = start;
        public Vertex End { get; } = end;
        public Side? Sidedef { get; } = side;
        public OutputLine? Partner { get; internal set; }
        public OutputSection? Section { get; internal set; }
    }
    public sealed class OutputSection
    {
        public int Sector { get; init; }
        public short MapSection { get; init; }
        public bool Hacked { get; init; }
        public int ValidCount { get; init; }
        public int VertexIndex { get; init; } = -1;
        public int VertexCount { get; init; }
        public int Flags { get; init; }
        public Bounds BoundingBox { get; internal set; }
        public ArraySegment<OutputLine> Lines { get; init; }
        public ArraySegment<SideResource> Sides { get; init; }
        public ArraySegment<Subsector?> Subsectors { get; init; }
    }
    public sealed record Output(OutputSection[] Sections, OutputLine[] Lines, SideResource[] Sides,
        Subsector?[] Subsectors, int[] FirstSectionForSector, int[] NumberOfSectionsForSector);

    private readonly int sectorCount;
    private readonly IReadOnlyList<Subsector> subsectors;
    private readonly IReadOnlyList<SideResource> sides;
    private readonly IDictionary<Subsector, int?> actualSectors;
    private readonly Dictionary<Side, int> sideIndices = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Subsector, OutputSection> sectionForSubsector = new(ReferenceEqualityComparer.Instance);
    public IReadOnlyDictionary<Subsector, OutputSection> SectionForSubsector => sectionForSubsector;

    public VmSectionOutput1410Slice(int sectorCount, IReadOnlyList<Subsector> subsectors,
        IReadOnlyList<SideResource> sides, IDictionary<Subsector, int?> actualSectors)
    {
        if (sectorCount <= 0) throw new ArgumentOutOfRangeException(nameof(sectorCount));
        ArgumentNullException.ThrowIfNull(subsectors);
        ArgumentNullException.ThrowIfNull(sides);
        ArgumentNullException.ThrowIfNull(actualSectors);
        this.sectorCount = sectorCount; this.subsectors = subsectors; this.sides = sides; this.actualSectors = actualSectors;
        for (var i = 0; i < sides.Count; i++) sideIndices.Add(sides[i].Side, i);
    }

    public List<int[]> CompileSections(Dictionary<int, List<int>> buckets, IReadOnlyList<int> bucketOrder, bool noSectionMerge)
    {
        ArgumentNullException.ThrowIfNull(buckets);
        ArgumentNullException.ThrowIfNull(bucketOrder);
        ValidateOrder(buckets.Keys, bucketOrder);
        var raw = new List<int[]>();
        foreach (var key in bucketOrder)
            VmSectionGrouping1409Slice.CompileSections(buckets[key], raw, subsectors, noSectionMerge);
        var lastSector = 0;
        foreach (var group in raw)
        {
            int? mySector = null;
            foreach (var index in group)
                if (actualSectors[subsectors[index]] is { } sector) mySector = sector;
            if (mySector is null) mySector = lastSector;
            else lastSector = mySector.Value;
            foreach (var index in group)
                if (actualSectors[subsectors[index]] is null) actualSectors[subsectors[index]] = mySector;
        }
        buckets.Clear();
        return raw;
    }

    public static LoopWork[] FindOuterLoops(IReadOnlyList<Section> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);
        var triangles = new LoopWork[sections.Count];
        for (var sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
        {
            var section = sections[sectionIndex];
            var loopBounds = EmptyBounds();
            var outermostBounds = EmptyBounds();
            var outermostStart = uint.MaxValue;
            uint loopStart = 0;
            for (var i = 0; i <= section.Lines.Count; i++)
            {
                if (i < section.Lines.Count && section.Lines[i].Reference is not null)
                {
                    var line = section.Lines[i];
                    loopBounds = AddVertex(loopBounds, line.Start ?? throw new InvalidOperationException("Referenced line has no start vertex."));
                    loopBounds = AddVertex(loopBounds, line.End ?? throw new InvalidOperationException("Referenced line has no end vertex."));
                }
                else
                {
                    if (outermostBounds.Left == 1e32 || Contains(loopBounds, outermostBounds))
                    {
                        outermostBounds = loopBounds;
                        outermostStart = loopStart;
                        // Native advances this cursor only when the outermost candidate changes.
                        loopStart = (uint)i + 1;
                    }
                    loopBounds = EmptyBounds();
                }
            }
            triangles[sectionIndex] = new(outermostBounds, outermostStart);
        }
        return triangles;
    }

    public Output ConstructOutput(VmSectionGrouping1409Slice grouping,
        Func<IReadOnlyList<int>, IReadOnlyList<int>> sideMapOrder)
    {
        ArgumentNullException.ThrowIfNull(grouping);
        ArgumentNullException.ThrowIfNull(sideMapOrder);
        var allSections = new OutputSection[grouping.Groups.Count];
        var first = Enumerable.Repeat(-1, sectorCount).ToArray();
        var counts = new int[sectorCount];
        var groupLines = new List<List<Line>>();
        var groupSides = new List<int[]>();
        var allLines = new List<OutputLine>();
        var numSides = 0;
        foreach (var group in grouping.Groups)
        {
            var lines = new List<Line>();
            var sideMap = new HashSet<int>();
            foreach (var work in group.Sections)
            {
                foreach (var line in work.Section.Lines)
                    if (line.Reference is not null)
                    {
                        line.TempIndex = allLines.Count;
                        lines.Add(line);
                        allLines.Add(new(line.Start ?? throw new InvalidOperationException("Referenced line has no start vertex."),
                            line.End ?? throw new InvalidOperationException("Referenced line has no end vertex."), line.Sidedef));
                    }
                foreach (var side in work.Section.OriginalSides)
                {
                    var index = sideIndices[side];
                    if (sides[index].Linedef is { Back: { } back } linedef &&
                        sides[linedef.Front].Sector == sides[back].Sector) sideMap.Add(index);
                }
            }
            var ordered = sideMapOrder(sideMap.ToArray()).ToArray();
            ValidateOrder(sideMap, ordered);
            numSides += ordered.Length;
            groupLines.Add(lines); groupSides.Add(ordered);
        }
        var lineArray = allLines.ToArray();
        var sideArray = new SideResource[numSides];
        var subArray = new Subsector?[subsectors.Count];
        var segmentOffset = 0;
        var sideOffset = 0;
        var subOffset = 0;
        for (var groupIndex = 0; groupIndex < grouping.Groups.Count; groupIndex++)
        {
            var group = grouping.Groups[groupIndex];
            var seed = group.Sections[0].Section;
            var dest = new OutputSection { Sector = seed.Sector, MapSection = unchecked((short)seed.MapSection),
                Lines = new(lineArray, segmentOffset, groupLines[groupIndex].Count),
                Sides = new(sideArray, sideOffset, groupSides[groupIndex].Length),
                Subsectors = new(subArray, subOffset, group.Subsectors.Count), BoundingBox = EmptyBounds() };
            allSections[groupIndex] = dest;
            segmentOffset += groupLines[groupIndex].Count;
            if (first[dest.Sector] == -1) first[dest.Sector] = groupIndex;
            counts[dest.Sector]++;
            foreach (var line in groupLines[groupIndex])
            {
                var outputLine = lineArray[line.TempIndex];
                outputLine.Partner = line.Partner is null ? null : lineArray[line.Partner.TempIndex];
                outputLine.Section = dest;
                dest.BoundingBox = AddVertex(AddVertex(dest.BoundingBox, outputLine.Start), outputLine.End);
            }
            foreach (var sideIndex in groupSides[groupIndex]) sideArray[sideOffset++] = sides[sideIndex];
            foreach (var subIndex in group.Subsectors)
            {
                var sub = subsectors[subIndex];
                subArray[subOffset++] = sub;
                sectionForSubsector[sub] = dest;
            }
        }
        return new(allSections, lineArray, sideArray, subArray, first, counts);
    }

    private static void ValidateOrder(IEnumerable<int> keys, IReadOnlyList<int> order)
    {
        var expected = keys.ToHashSet();
        if (order.Count != expected.Count || !expected.SetEquals(order))
            throw new ArgumentException("Map order must contain every key exactly once.", nameof(order));
    }

    private static Bounds EmptyBounds() => new(float.MaxValue, float.MaxValue, -float.MaxValue, -float.MaxValue);
    private static bool Contains(Bounds first, Bounds second) => first.Left <= second.Left && first.Top <= second.Top &&
        first.Right >= second.Right && first.Bottom >= second.Bottom;
    private static Bounds AddVertex(Bounds bounds, Vertex vertex) => new(
        vertex.X < bounds.Left ? vertex.X : bounds.Left, vertex.Y < bounds.Top ? vertex.Y : bounds.Top,
        vertex.X > bounds.Right ? vertex.X : bounds.Right, vertex.Y > bounds.Bottom ? vertex.Y : bounds.Bottom);
}
