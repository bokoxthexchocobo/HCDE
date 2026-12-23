namespace HCDE.MapLoader;

/// <summary>Section outline construction and line merging from r_data/r_sections.cpp.</summary>
public sealed class VmSectionOutlines1408Slice
{
    public sealed class Vertex
    {
        public double X { get; }
        public double Y { get; }
        public Vertex(double x, double y)
        {
            if (!double.IsFinite(x) || !double.IsFinite(y)) throw new ArgumentOutOfRangeException(nameof(x));
            X = x; Y = y;
        }
    }
    public sealed record Side(Vertex First);
    public sealed class Subsector(int renderSector, int mapSection)
    {
        public int RenderSector { get; } = renderSector;
        public int MapSection { get; } = mapSection;
        public List<Segment> Segments { get; } = [];
    }
    public sealed class Segment(Subsector owner, Vertex start, Vertex end, Side? side)
    {
        public Subsector Owner { get; } = owner;
        public Vertex Start { get; } = start;
        public Vertex End { get; } = end;
        public Side? Sidedef { get; } = side;
        public Segment? Partner { get; set; }
    }
    public sealed class Line
    {
        public Vertex? Start { get; set; }
        public Vertex? End { get; set; }
        public Side? Sidedef { get; init; }
        public Segment? Reference { get; init; }
        public int TempIndex { get; set; } = -1;
        public bool Flagged { get; set; }
        public int Group { get; init; }
        public Line? Partner { get; set; }
    }
    public sealed class Section
    {
        public int Sector { get; init; }
        public int MapSection { get; init; }
        public bool HasMinisegs { get; init; }
        public bool Bad { get; init; }
        public List<Side> OriginalSides { get; init; } = [];
        public List<Line> Lines { get; init; } = [];
        public int[] Subsectors { get; init; } = [];
    }

    private readonly IReadOnlyList<Subsector> subsectors;
    private readonly Action<string> diagnostic;
    private readonly List<Section> sections = [];
    public IReadOnlyList<Section> Sections => sections.AsReadOnly();

    public VmSectionOutlines1408Slice(IReadOnlyList<Subsector> subsectors, Action<string> diagnostic)
    {
        ArgumentNullException.ThrowIfNull(subsectors);
        ArgumentNullException.ThrowIfNull(diagnostic);
        this.subsectors = subsectors;
        this.diagnostic = diagnostic;
    }

    public void MakeOutlines(Func<IReadOnlyList<int[]>> compileSections)
    {
        ArgumentNullException.ThrowIfNull(compileSections);
        var rawSections = compileSections();
        var lineForSegment = new Dictionary<Segment, Line>(ReferenceEqualityComparer.Instance);
        foreach (var raw in rawSections) MakeOutline(raw, lineForSegment);
        foreach (var section in sections)
            foreach (var line in section.Lines)
                if (line.Reference?.Partner is { } partner)
                    line.Partner = lineForSegment.GetValueOrDefault(partner);
    }

    public void MakeOutline(IReadOnlyList<int> raw, IDictionary<Segment, Line> lineForSegment)
    {
        var foundSides = new List<Side>();
        var outer = new List<Segment>();
        var looped = new List<Segment?>();
        var mini = false;
        var bad = false;
        foreach (var index in raw)
        {
            if ((uint)index >= subsectors.Count) throw new ArgumentOutOfRangeException(nameof(raw));
            foreach (var segment in subsectors[index].Segments)
            {
                if (segment.Partner is null || segment.Owner.RenderSector != segment.Partner.Owner.RenderSector)
                {
                    outer.Add(segment);
                    if (segment.Sidedef is null) mini = true;
                }
                if (segment.Sidedef is not null) foundSides.Add(segment.Sidedef);
            }
        }
        Segment? current = null;
        var loopStart = 0;
        while (outer.Count != 0)
        {
            if (current is null)
            {
                var first = outer.FindIndex(segment => segment.Sidedef is not null && ReferenceEquals(segment.Sidedef.First, segment.Start));
                if (first < 0) first = 0;
                current = outer[first];
                outer.RemoveAt(first);
                loopStart = looped.Count;
                looped.Add(current);
            }
            Segment? pick = null;
            var pickIndex = -1;
            for (var i = 0; i < outer.Count; i++)
            {
                var candidate = outer[i];
                if (!SamePosition(candidate.Start, current.End)) continue;
                if (pick is null || pick.Sidedef is null && candidate.Sidedef is not null)
                {
                    pick = candidate;
                    pickIndex = i;
                }
                else if ((pick.Sidedef is null || candidate.Sidedef is not null) && Turn(current, candidate) < Turn(current, pick))
                {
                    pick = candidate;
                    pickIndex = i;
                }
            }
            if (pick is not null)
            {
                looped.Add(pick);
                outer.RemoveAt(pickIndex);
                current = pick;
            }
            else
            {
                if (looped[^1] is null || !SamePosition(looped[loopStart]!.Start, looped[^1]!.End))
                {
                    var first = looped[0]!;
                    diagnostic($"Unclosed loop in sector {first.Owner.RenderSector} at position ({(int)first.Start.X}, {(int)first.Start.Y})\n");
                    bad = true;
                }
                current = null;
                looped.Add(null);
            }
        }
        if (looped.Count == 0) return;
        var firstSegment = looped[0]!;
        var lines = new List<Line>();
        foreach (var segment in looped)
        {
            var line = new Line { Start = segment?.Start, End = segment?.End, Sidedef = segment?.Sidedef,
                Reference = segment, Group = sections.Count };
            lines.Add(line);
            if (segment is not null) lineForSegment[segment] = line;
        }
        sections.Add(new Section { Sector = firstSegment.Owner.RenderSector, MapSection = firstSegment.Owner.MapSection,
            HasMinisegs = mini, Bad = bad, OriginalSides = foundSides, Lines = lines, Subsectors = raw.ToArray() });
    }

    public void MergeLines()
    {
        foreach (var section in sections)
            for (var i = section.Lines.Count - 1; i > 0; i--)
            {
                var current = section.Lines[i];
                var previous = section.Lines[i - 1];
                if (current.Sidedef is null || !ReferenceEquals(current.Sidedef, previous.Sidedef)) continue;
                if (current.Partner is null && previous.Partner is null)
                {
                    previous.End = current.End;
                    section.Lines.RemoveAt(i);
                }
                else if (current.Partner is not null && previous.Partner is not null && current.Partner.Group == previous.Partner.Group)
                {
                    var partnerSection = sections[current.Partner.Group];
                    var first = partnerSection.Lines.IndexOf(current.Partner);
                    var second = partnerSection.Lines.IndexOf(previous.Partner);
                    if (first >= 0 && second == first + 1 && second < partnerSection.Lines.Count)
                    {
                        previous.Partner.Start = current.Partner.Start;
                        partnerSection.Lines.RemoveAt(first);
                        previous.End = current.End;
                        section.Lines.RemoveAt(i);
                    }
                }
            }
    }

    private static bool SamePosition(Vertex first, Vertex second) => first.X == second.X && first.Y == second.Y;
    private static int Turn(Segment first, Segment second)
    {
        var a = Math.Atan2(first.End.Y - first.Start.Y, first.End.X - first.Start.X) * (180.0 / Math.PI);
        var b = Math.Atan2(second.End.Y - second.Start.Y, second.End.X - second.Start.X) * (180.0 / Math.PI);
        return unchecked((int)(long)Math.Round((b - a) * (0x40000000 / 90.0), MidpointRounding.ToEven));
    }
}
