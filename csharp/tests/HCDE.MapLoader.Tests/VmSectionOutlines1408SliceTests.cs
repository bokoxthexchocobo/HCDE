using System.Text.Json;
using static HCDE.MapLoader.VmSectionOutlines1408Slice;

namespace HCDE.MapLoader.Tests;

public class VmSectionOutlines1408SliceTests
{
    private static Segment Add(Subsector owner, Vertex start, Vertex end, Side? side)
    {
        var segment = new Segment(owner, start, end, side);
        owner.Segments.Add(segment);
        return segment;
    }

    [Fact]
    public void OutlinesAndMergesMatchFiveExtractedNativeGeometryCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "section-outlines1408-native.json")));
        Assert.Equal(5, document.RootElement.GetArrayLength());
        foreach (var data in document.RootElement.EnumerateArray())
        {
            var vertices = data.GetProperty("vertices").EnumerateArray().Select(v => new Vertex(v[0].GetDouble(), v[1].GetDouble())).ToArray();
            var sides = data.GetProperty("sides").EnumerateArray().Select(v => new Side(vertices[v.GetInt32()])).ToArray();
            var subs = data.GetProperty("subsectors").EnumerateArray().Select(s => new Subsector(s[0].GetInt32(), s[1].GetInt32())).ToArray();
            var input = data.GetProperty("segments").EnumerateArray().Select(s => s.EnumerateArray().Select(x => x.GetInt32()).ToArray()).ToArray();
            var segments = input.Select(s => Add(subs[s[0]], vertices[s[1]], vertices[s[2]], s[3] < 0 ? null : sides[s[3]])).ToArray();
            for (var i = 0; i < input.Length; i++) if (input[i][4] >= 0) segments[i].Partner = segments[input[i][4]];
            var raw = data.GetProperty("raw").EnumerateArray().Select(group => group.EnumerateArray().Select(v => v.GetInt32()).ToArray()).ToArray();
            var builder = new VmSectionOutlines1408Slice(subs, _ => { });
            var calls = 0;
            builder.MakeOutlines(() => { calls++; return raw; });
            Assert.Equal(1, calls);
            if (data.GetProperty("merge").GetBoolean()) builder.MergeLines();
            var actual = builder.Sections.Select(section => new
            {
                sector = section.Sector, map = section.MapSection, mini = section.HasMinisegs ? 1 : 0, bad = section.Bad ? 1 : 0,
                sub = section.Subsectors,
                sides = section.OriginalSides.Select(side => Array.FindIndex(sides, s => ReferenceEquals(s, side))).ToArray(),
                lines = section.Lines.Select(line => new[]
                {
                    Array.FindIndex(vertices, v => ReferenceEquals(v, line.Start)), Array.FindIndex(vertices, v => ReferenceEquals(v, line.End)),
                    Array.FindIndex(sides, s => ReferenceEquals(s, line.Sidedef)), Array.FindIndex(segments, s => ReferenceEquals(s, line.Reference)),
                    Array.FindIndex(segments, s => ReferenceEquals(s, line.Partner?.Reference)), line.TempIndex, line.Group, line.Flagged ? 1 : 0
                }).ToArray()
            }).ToArray();
            Assert.Equal(JsonSerializer.Serialize(data.GetProperty("expected")), JsonSerializer.Serialize(actual));
        }
    }

    [Fact]
    public void DisconnectedOpenLoopsReportNativeFirstLoopPositionAndKeepSeparators()
    {
        var sub = new Subsector(7, 3);
        var a = new Vertex(1.8, 2.9); var b = new Vertex(2, 3);
        var c = new Vertex(5, 5); var d = new Vertex(6, 6);
        Add(sub, a, b, new(a)); Add(sub, c, d, new(c));
        var messages = new List<string>();
        var builder = new VmSectionOutlines1408Slice(new[] { sub }, messages.Add);
        builder.MakeOutlines(() => new[] { new[] { 0 } });
        var section = Assert.Single(builder.Sections);
        Assert.True(section.Bad);
        Assert.Equal(4, section.Lines.Count);
        Assert.Null(section.Lines[1].Reference);
        Assert.Null(section.Lines[3].Reference);
        Assert.Equal(2, messages.Count);
        Assert.All(messages, message => Assert.Equal("Unclosed loop in sector 7 at position (1, 2)\n", message));
    }

    [Fact]
    public void MergeUsesSidedefIdentityAndRetainsOriginalSideReferences()
    {
        var sub = new Subsector(1, 0);
        var a = new Vertex(0, 0); var b = new Vertex(1, 0); var c = new Vertex(2, 0); var d = new Vertex(0, 1);
        var shared = new Side(a);
        Add(sub, a, b, shared); Add(sub, b, c, shared); Add(sub, c, d, new(c)); Add(sub, d, a, new(d));
        var builder = new VmSectionOutlines1408Slice(new[] { sub }, _ => { });
        builder.MakeOutlines(() => new[] { new[] { 0 } });
        builder.MergeLines();
        var section = Assert.Single(builder.Sections);
        Assert.Equal(3, section.Lines.Count);
        Assert.Same(a, section.Lines[0].Start);
        Assert.Same(c, section.Lines[0].End);
        Assert.Equal(4, section.OriginalSides.Count);
        Assert.Same(section.OriginalSides[0], section.OriginalSides[1]);
        var distinctSub = new Subsector(1, 0);
        Add(distinctSub, a, b, shared); Add(distinctSub, b, c, new Side(a));
        Add(distinctSub, c, d, new(c)); Add(distinctSub, d, a, new(d));
        var other = new VmSectionOutlines1408Slice(new[] { distinctSub }, _ => { });
        other.MakeOutlines(() => new[] { new[] { 0 } });
        other.MergeLines();
        Assert.Equal(4, Assert.Single(other.Sections).Lines.Count);
    }

    [Fact]
    public void SameSectorPartnerSegmentsAreInternalAndEmptyGroupsDoNotCreateSections()
    {
        var first = new Subsector(1, 0); var second = new Subsector(1, 0);
        var a = new Vertex(0, 0); var b = new Vertex(1, 0);
        var one = Add(first, a, b, null); var two = Add(second, b, a, null);
        one.Partner = two; two.Partner = one;
        var builder = new VmSectionOutlines1408Slice(new[] { first, second }, _ => { });
        builder.MakeOutlines(() => new[] { new[] { 0, 1 }, Array.Empty<int>() });
        Assert.Empty(builder.Sections);
    }

    [Fact]
    public void PositionEqualityConnectsDistinctVertexObjectsAndInputsAreCopied()
    {
        var sub = new Subsector(3, 2);
        var a = new Vertex(0, 0); var b = new Vertex(1, 0); var c = new Vertex(0, 1);
        Add(sub, a, b, new(a)); Add(sub, new(1, 0), c, new(b)); Add(sub, c, new(0, 0), new(c));
        var raw = new[] { 0 };
        var builder = new VmSectionOutlines1408Slice(new[] { sub }, _ => { });
        builder.MakeOutlines(() => new[] { raw });
        raw[0] = 99;
        var section = Assert.Single(builder.Sections);
        Assert.Equal(new[] { 0 }, section.Subsectors);
        Assert.False(section.Bad);
        Assert.Equal(3, section.Lines.Count);
        Assert.All(section.Lines, line => { Assert.Equal(-1, line.TempIndex); Assert.False(line.Flagged); });
    }

    [Fact]
    public void MissingCompiledResourcesAndInvalidIndicesSurfaceErrors()
    {
        var builder = new VmSectionOutlines1408Slice(Array.Empty<Subsector>(), _ => { });
        Assert.Throws<InvalidOperationException>(() => builder.MakeOutlines(() => throw new InvalidOperationException("grouping failed")));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.MakeOutlines(() => new[] { new[] { 0 } }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Vertex(double.NaN, 0));
    }
}
