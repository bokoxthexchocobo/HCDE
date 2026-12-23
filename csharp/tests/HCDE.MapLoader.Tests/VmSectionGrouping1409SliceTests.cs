using System.Text.Json;
using static HCDE.MapLoader.VmSectionOutlines1408Slice;
using static HCDE.MapLoader.VmSectionGrouping1409Slice;

namespace HCDE.MapLoader.Tests;

public class VmSectionGrouping1409SliceTests
{
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "section-grouping1409-native.json")));

    [Fact]
    public void GroupingMatchesFiveExtractedNativeCasesIncludingMoveState()
    {
        using var fixture = Fixture();
        var sides = Enumerable.Range(0, 8).Select(_ => new Side(new(0, 0))).ToArray();
        var caseIndex = 0;
        foreach (var data in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var sections = new List<Section>();
            var bounds = new List<Bounds>();
            foreach (var input in data.EnumerateArray())
            {
                sections.Add(new() { Sector = input[0].GetInt32(), MapSection = input[1].GetInt32(),
                    Lines = input[3].EnumerateArray().Select(v => new Line { Sidedef = v.GetInt32() < 0 ? null : sides[v.GetInt32()] }).ToList(),
                    Subsectors = input[4].EnumerateArray().Select(v => v.GetInt32()).ToArray() });
                var b = input[2]; bounds.Add(new(b[0].GetDouble(), b[1].GetDouble(), b[2].GetDouble(), b[3].GetDouble()));
            }
            var builder = new VmSectionGrouping1409Slice(sections, bounds);
            builder.GroupSections();
            var actual = new { map = builder.GroupForSection,
                groups = builder.Groups.Select(g => new { sections = g.Sections.Select(w => w.Index).ToArray(), sub = g.Subsectors }).ToArray(),
                remaining = builder.WorkItems.Select(w => w.RemainingSubsectors).ToArray() };
            Assert.Equal(JsonSerializer.Serialize(fixture.RootElement.GetProperty("expected").GetProperty("sections")[caseIndex++]),
                JsonSerializer.Serialize(actual));
        }
        Assert.Equal(5, caseIndex);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConnectivityAndKeysMatchExtractedNativeWithCompatibilityFlag(bool noMerge)
    {
        using var fixture = Fixture();
        var subs = Enumerable.Range(0, 4).Select(i => new Subsector(7, i == 3 ? 2 : 1)).ToArray();
        var side = new Side(new(0, 0));
        Link(subs[0], subs[1], side);
        Link(subs[1], subs[2], null);
        var buckets = GroupSubsectors(subs);
        var keys = buckets.Keys.Order().ToArray();
        var raw = new List<int[]>();
        foreach (var key in keys) CompileSections(buckets[key], raw, subs, noMerge);
        Assert.All(buckets.Values, Assert.Empty);
        var actual = new { keys, raw };
        Assert.Equal(JsonSerializer.Serialize(fixture.RootElement.GetProperty("expected").GetProperty("connectivity")[noMerge ? 1 : 0]),
            JsonSerializer.Serialize(actual));
    }

    private static void Link(Subsector first, Subsector second, Side? side)
    {
        var a = new Vertex(0, 0); var b = new Vertex(1, 0);
        var one = new Segment(first, a, b, side); var two = new Segment(second, b, a, side);
        one.Partner = two; two.Partner = one;
        first.Segments.Add(one); second.Segments.Add(two);
    }

    [Fact]
    public void ConnectivityFeedsOutlineBuilderWithoutCrossingSectorOrBucket()
    {
        var a = new Vertex(0, 0); var b = new Vertex(1, 0); var c = new Vertex(0, 1);
        var first = new Subsector(1, 0); var second = new Subsector(1, 0); var other = new Subsector(2, 0);
        Link(first, second, null); Link(second, other, null);
        first.Segments.Add(new(first, a, b, new(a)));
        second.Segments.Add(new(second, b, c, new(b))); second.Segments.Add(new(second, c, a, new(c)));
        var subs = new[] { first, second, other };
        var raw = new List<int[]>();
        var buckets = GroupSubsectors(subs);
        foreach (var key in buckets.Keys.Order()) CompileSections(buckets[key], raw, subs, false);
        Assert.Equal(new[] { 1, 0 }, raw[0]); Assert.Equal(new[] { 2 }, raw[1]);
        var outlines = new VmSectionOutlines1408Slice(subs, _ => { });
        outlines.MakeOutlines(() => raw);
        var grouping = new VmSectionGrouping1409Slice(outlines.Sections, new[] { new Bounds(0, 0, 1, 1), new Bounds(0, 0, 1, 1) });
        grouping.GroupSections();
        Assert.Equal(new[] { 0, 1 }, grouping.GroupForSection);
        Assert.Equal(new[] { 1, 0 }, grouping.Groups[0].Subsectors);
        Assert.Equal(new[] { 2 }, grouping.Groups[1].Subsectors);
        Assert.Equal(new[] { 1, 0 }, outlines.Sections[0].Subsectors);
    }

    [Fact]
    public void SharedSidesUseIdentityAndNativeDistanceIsNotEuclidean()
    {
        var side = new Side(new(0, 0));
        var one = new Section { Lines = [new() { Sidedef = side }] };
        var two = new Section { Lines = [new() { Sidedef = new Side(side.First) }] };
        Assert.False(CheckForSharedSidedef(one, two));
        two.Lines.Add(new() { Sidedef = side });
        Assert.True(CheckForSharedSidedef(one, two));
        Assert.False(CheckForSharedSidedef(new() { Lines = [new()] }, new() { Lines = [new()] }));
        Assert.Equal(0, new Bounds(0, 0, 2, 2).DistanceTo(new(1, 1, 3, 3)));
        Assert.Equal(255, new Bounds(0, 0, 1, 1).DistanceTo(new(256, 256, 257, 257)));
        Assert.Equal(100, new Bounds(0, 0, 100, 1).DistanceTo(new(101, -99, 102, 100)));
    }

    [Fact]
    public void KeysPreserveNativePackedArithmeticAndBucketInputOrder()
    {
        Assert.Equal(unchecked(123 + (40000 << 16)), MakeKey(123, 40000));
        Assert.Equal(-65535, MakeKey(1, -1));
        var subs = new[] { new Subsector(2, 3), new Subsector(1, 0), new Subsector(2, 3) };
        var buckets = GroupSubsectors(subs);
        Assert.Equal(new[] { 0, 2 }, buckets[MakeKey(subs[0])]);
        var raw = new List<int[]>();
        CompileSections(buckets[MakeKey(subs[0])], raw, subs, false);
        Assert.Equal(new[] { 2 }, raw[0]); Assert.Equal(new[] { 0 }, raw[1]);
    }

    [Fact]
    public void RequiredBoundsAndInvalidConnectivitySurfaceErrors()
    {
        Assert.Throws<ArgumentException>(() => new VmSectionGrouping1409Slice([], []));
        Assert.Throws<ArgumentException>(() => new VmSectionGrouping1409Slice([new()], []));
        Assert.Throws<ArgumentOutOfRangeException>(() => CompileSections([1], new List<int[]>(), new List<Subsector> { new(0, 0) }, false));
        Assert.Throws<ArgumentNullException>(() => GroupSubsectors(null!));
    }
}
