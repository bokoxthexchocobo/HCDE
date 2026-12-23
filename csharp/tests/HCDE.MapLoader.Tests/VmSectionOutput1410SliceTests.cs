using System.Text.Json;
using static HCDE.MapLoader.VmSectionOutlines1408Slice;
using static HCDE.MapLoader.VmSectionGrouping1409Slice;
using static HCDE.MapLoader.VmSectionOutput1410Slice;

namespace HCDE.MapLoader.Tests;

public class VmSectionOutput1410SliceTests
{
    private sealed record Inputs(Vertex[] Vertices, Subsector[] Subs, SideResource[] Sides, Section[] Sections,
        Line[] Lines, Dictionary<Subsector, int?> Actual, VmSectionOutput1410Slice Engine);

    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "section-output1410-native.json")));
    private static int[] Ints(JsonElement data) => data.EnumerateArray().Select(v => v.GetInt32()).ToArray();
    private static double[] Rect(Bounds bounds) => [bounds.Left, bounds.Top, bounds.Right, bounds.Bottom];

    private static Inputs Read(JsonElement data)
    {
        var vertices = data.GetProperty("vertices").EnumerateArray().Select(v => new Vertex(v[0].GetDouble(), v[1].GetDouble())).ToArray();
        var sideData = data.GetProperty("sides").EnumerateArray().Select(Ints).ToArray();
        var sides = sideData.Select(s => new SideResource(new(vertices[s[0]]), s[1], s[2] < 0 ? null : new(s[2], s[3] < 0 ? null : s[3]))).ToArray();
        var subData = data.GetProperty("subs").EnumerateArray().Select(Ints).ToArray();
        var subs = subData.Select(s => new Subsector(s[0], s[1])).ToArray();
        var actual = new Dictionary<Subsector, int?>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < subs.Length; i++) actual.Add(subs[i], subData[i][2] < 0 ? null : subData[i][2]);
        foreach (var link in data.GetProperty("links").EnumerateArray())
        {
            var first = subs[link[0].GetInt32()]; var second = subs[link[1].GetInt32()];
            var side = link[2].GetInt32() < 0 ? null : sides[link[2].GetInt32()].Side;
            var one = new Segment(first, vertices[0], vertices[1], side);
            var two = new Segment(second, vertices[1], vertices[0], side);
            one.Partner = two; two.Partner = one; first.Segments.Add(one); second.Segments.Add(two);
        }
        var lines = new List<Line>(); var partners = new List<int>(); var sections = new List<Section>();
        foreach (var section in data.GetProperty("sections").EnumerateArray())
        {
            var local = new List<Line>();
            foreach (var input in section.GetProperty("lines").EnumerateArray())
            {
                var v = Ints(input);
                var start = v[0] < 0 ? null : vertices[v[0]]; var end = v[1] < 0 ? null : vertices[v[1]];
                var side = v[2] < 0 ? null : sides[v[2]].Side;
                var line = new Line { Start = start, End = end, Sidedef = side,
                    Reference = v[3] < 0 ? null : new(subs[v[3]], start!, end!, side), Group = sections.Count };
                lines.Add(line); local.Add(line); partners.Add(v[4]);
            }
            sections.Add(new() { Sector = section.GetProperty("sector").GetInt32(), MapSection = section.GetProperty("map").GetInt32(),
                Lines = local, Subsectors = Ints(section.GetProperty("sub")),
                OriginalSides = Ints(section.GetProperty("original")).Select(i => sides[i].Side).ToList() });
        }
        for (var i = 0; i < lines.Count; i++) if (partners[i] >= 0) lines[i].Partner = lines[partners[i]];
        return new(vertices, subs, sides, sections.ToArray(), lines.ToArray(), actual, new(3, subs, sides, actual));
    }

    private static VmSectionGrouping1409Slice Group(Inputs input)
    {
        var loops = FindOuterLoops(input.Sections);
        var grouping = new VmSectionGrouping1409Slice(input.Sections, loops.Select(v => v.BoundingBox).ToArray());
        grouping.GroupSections(); return grouping;
    }

    [Fact]
    public void CompilationBoundsAndOutputMatchThreeExtractedNativeCases()
    {
        using var fixture = Fixture();
        var index = 0;
        foreach (var data in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var input = Read(data);
            var buckets = GroupSubsectors(input.Subs);
            var raw = input.Engine.CompileSections(buckets, buckets.Keys.Order().ToArray(), false);
            Assert.Empty(buckets);
            var loops = FindOuterLoops(input.Sections);
            var output = input.Engine.ConstructOutput(Group(input), keys => keys.Order().ToArray());
            var actual = new { raw, sectors = input.Subs.Select(s => input.Actual[s]).ToArray(),
                loops = loops.Select(w => new { start = w.BoundingLoopStart, bounds = Rect(w.BoundingBox) }).ToArray(),
                indices = output.FirstSectionForSector.Concat(output.NumberOfSectionsForSector).ToArray(),
                lines = output.Lines.Select(l => new[] { Array.IndexOf(input.Vertices, l.Start), Array.IndexOf(input.Vertices, l.End),
                    Array.IndexOf(output.Lines, l.Partner), Array.FindIndex(input.Sides, s => ReferenceEquals(s.Side, l.Sidedef)),
                    Array.IndexOf(output.Sections, l.Section) }).ToArray(),
                sides = output.Sides.Select(s => Array.IndexOf(input.Sides, s)).ToArray(),
                subs = output.Subsectors.Select(s => Array.IndexOf(input.Subs, s)).ToArray(),
                refs = input.Subs.Select(s => input.Engine.SectionForSubsector.TryGetValue(s, out var owner) ? Array.IndexOf(output.Sections, owner) : -1).ToArray(),
                temp = input.Lines.Select(l => l.TempIndex).ToArray(),
                sections = output.Sections.Select(s => new { metadata = new[] { s.Sector, s.MapSection, s.Hacked ? 1 : 0, s.ValidCount, s.VertexIndex, s.VertexCount, s.Flags },
                    bounds = Rect(s.BoundingBox), ranges = new[] { s.Lines.Offset, s.Lines.Count, s.Sides.Count == 0 ? 0 : s.Sides.Offset,
                        s.Sides.Count, s.Subsectors.Offset, s.Subsectors.Count } }).ToArray() };
            AssertJson(fixture.RootElement.GetProperty("expected")[index++], JsonSerializer.SerializeToElement(actual));
        }
        Assert.Equal(3, index);
    }

    private static void AssertJson(JsonElement expected, JsonElement actual)
    {
        Assert.Equal(expected.ValueKind, actual.ValueKind);
        if (expected.ValueKind == JsonValueKind.Number) Assert.Equal(expected.GetDouble(), actual.GetDouble());
        else if (expected.ValueKind == JsonValueKind.Array)
        {
            Assert.Equal(expected.GetArrayLength(), actual.GetArrayLength());
            for (var i = 0; i < expected.GetArrayLength(); i++) AssertJson(expected[i], actual[i]);
        }
        else if (expected.ValueKind == JsonValueKind.Object)
        {
            Assert.Equal(expected.EnumerateObject().Count(), actual.EnumerateObject().Count());
            foreach (var property in expected.EnumerateObject()) AssertJson(property.Value, actual.GetProperty(property.Name));
        }
        else Assert.Equal(expected.GetRawText(), actual.GetRawText());
    }

    [Fact]
    public void BucketOrderControlsFallbackWhileExistingSectorsAreRetained()
    {
        var subs = new[] { new Subsector(0, 0), new Subsector(0, 1) };
        var actual = new Dictionary<Subsector, int?> { [subs[0]] = 2, [subs[1]] = null };
        var engine = new VmSectionOutput1410Slice(3, subs, [], actual);
        var buckets = GroupSubsectors(subs);
        engine.CompileSections(buckets, buckets.Keys.Order().ToArray(), false);
        Assert.Equal(2, actual[subs[0]]); Assert.Equal(2, actual[subs[1]]);
        actual[subs[1]] = null;
        buckets = GroupSubsectors(subs);
        engine.CompileSections(buckets, buckets.Keys.OrderDescending().ToArray(), false);
        Assert.Equal(2, actual[subs[0]]); Assert.Equal(0, actual[subs[1]]);
        Assert.Empty(buckets);
    }

    [Fact]
    public void OuterLoopCursorRetainsNativeAdvanceTiming()
    {
        using var fixture = Fixture(); var input = Read(fixture.RootElement.GetProperty("cases")[1]);
        var loop = Assert.Single(FindOuterLoops(input.Sections));
        Assert.Equal(new Bounds(-1, -1, 11, 11), loop.BoundingBox);
        Assert.Equal(2u, loop.BoundingLoopStart);
        Assert.Empty(FindOuterLoops([]));
        var empty = Assert.Single(FindOuterLoops([new()]));
        Assert.Equal(0u, empty.BoundingLoopStart);
        Assert.Equal((double)float.MaxValue, empty.BoundingBox.Left);
    }

    [Fact]
    public void OutputUsesSharedViewsResolvesPartnersAndKeepsMissingReferences()
    {
        using var fixture = Fixture(); var input = Read(fixture.RootElement.GetProperty("cases")[0]);
        var output = input.Engine.ConstructOutput(Group(input), keys => keys.Order().ToArray());
        Assert.Same(output.Lines, output.Sections[0].Lines.Array);
        Assert.Same(output.Sides, output.Sections[1].Sides.Array);
        Assert.Same(output.Subsectors, output.Sections[0].Subsectors.Array);
        Assert.Same(output.Lines[2], output.Lines[0].Partner);
        Assert.Same(output.Lines[0], output.Lines[2].Partner);
        Assert.Same(output.Sections[1], output.Lines[2].Section);
        Assert.Same(input.Sides[0], output.Sides[0]);
        Assert.Same(input.Sides[0], output.Sides[1]);
        Assert.False(input.Engine.SectionForSubsector.ContainsKey(input.Subs[2]));
        Assert.Null(output.Subsectors[^1]);
        Assert.Equal(-1, output.FirstSectionForSector[2]);
        Assert.Equal(unchecked((short)40000), output.Sections[0].MapSection);
        Assert.Equal(-1, input.Lines[2].TempIndex);
    }

    [Fact]
    public void RequiredMapOrdersAreHonoredAndInvalidResourcesSurfaceErrors()
    {
        using var fixture = Fixture(); var input = Read(fixture.RootElement.GetProperty("cases")[0]);
        var output = input.Engine.ConstructOutput(Group(input), keys => keys.OrderDescending().ToArray());
        Assert.Equal(new[] { input.Sides[0], input.Sides[1], input.Sides[0] }, output.Sides);
        Assert.Throws<ArgumentException>(() => input.Engine.ConstructOutput(Group(input), _ => []));
        var buckets = GroupSubsectors(input.Subs);
        Assert.Throws<ArgumentException>(() => input.Engine.CompileSections(buckets, [], false));
        Assert.Throws<ArgumentOutOfRangeException>(() => new VmSectionOutput1410Slice(0, [], [], new Dictionary<Subsector, int?>()));
        Assert.Throws<ArgumentNullException>(() => input.Engine.ConstructOutput(Group(input), null!));
        Assert.Throws<InvalidOperationException>(() => FindOuterLoops([new() { Lines = [new() { Reference = new(input.Subs[0], input.Vertices[0], input.Vertices[1], null) }] }]));
    }

    [Fact]
    public void CompilationOutlineBoundsGroupingAndOutputRunTogether()
    {
        var sub = new Subsector(0, 0);
        var vertices = new[] { new Vertex(0, 0), new Vertex(1, 0), new Vertex(0, 1) };
        var resources = vertices.Select(v => new SideResource(new(v), 0, null)).ToArray();
        for (var i = 0; i < 3; i++) sub.Segments.Add(new(sub, vertices[i], vertices[(i + 1) % 3], resources[i].Side));
        var engine = new VmSectionOutput1410Slice(2, [sub], resources, new Dictionary<Subsector, int?> { [sub] = null });
        var buckets = GroupSubsectors(new[] { sub });
        var outlines = new VmSectionOutlines1408Slice(new[] { sub }, message => Assert.Fail(message));
        outlines.MakeOutlines(() => engine.CompileSections(buckets, buckets.Keys.ToArray(), false));
        outlines.MergeLines();
        var loops = FindOuterLoops(outlines.Sections);
        var grouping = new VmSectionGrouping1409Slice(outlines.Sections, loops.Select(w => w.BoundingBox).ToArray());
        grouping.GroupSections();
        var output = engine.ConstructOutput(grouping, keys => keys.Order().ToArray());
        Assert.Equal(3, output.Lines.Length); Assert.Empty(output.Sides);
        Assert.Equal(new Bounds(0, 0, 1, 1), Assert.Single(output.Sections).BoundingBox);
        Assert.Equal(new[] { 1, 0 }, output.NumberOfSectionsForSector);
        Assert.Same(output.Sections[0], engine.SectionForSubsector[sub]);
    }
}
