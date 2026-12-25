using System.Numerics;
using HCDE.Playsim;
using static HCDE.Client.VmHardwareWallSubmission1547Slice;
using Dither = HCDE.Client.VmHardwareDither1528Slice;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;

namespace HCDE.Client.Tests;

public class VmHardwareWallSubmission1547SliceTests
{
    private static readonly Segment Line = new(4, false, null, 1, new(0, 0), new(10, 0));

    [Fact]
    public void WallLightCullingUsesPortalOffsetsDistanceAndSide()
    {
        var host = new Recorder
        {
            SideLights =
            [
                Node(5, -2, 5, 5, offY: 3),
                Node(5, -1, 5, 5),
                Node(5, 6, 5, 5),
                Node(100, 1, 5, 5),
                Node(5, 1, 5, 5) with { DontLightMap = true },
                null
            ]
        };
        var collector = new VmHardwareWallSubmission1547Slice(host);
        var wall = MakeWall(Render.Kind.Middle);
        var data = new VmDynLight1252();
        data.Arrays[0].Add(999);
        collector.SetupLights(wall, Line, data);
        Assert.Equal(4, collector.IteratedLights);
        Assert.Equal(1, collector.DrawnLights);
        Assert.Equal(8, wall.LightIndex);
        Assert.Equal(4, host.SideIndex);
        Assert.Equal(new float[] { 5, 5, 1, 5 }, data.Arrays[0].Take(4));
        Assert.Equal(16, data.Arrays[0].Count);
    }

    [Fact]
    public void PolyobjectUsesSectionCandidatesAndExcludedSurfacesClearScratch()
    {
        var host = new Recorder { SectionLights = [Node(5, 1, 5, 5)] };
        var collector = new VmHardwareWallSubmission1547Slice(host);
        var data = new VmDynLight1252();
        collector.SetupLights(MakeWall(Render.Kind.Middle), Line with { Polyobject = true, SectionIndex = 3 }, data);
        Assert.Equal(3, host.SectionIndex);
        Assert.Equal(-1, host.SideIndex);
        Assert.Equal(1, collector.DrawnLights);
        Assert.Equal(1, host.Uploads);
        collector.SetupLights(MakeWall(Render.Kind.Color), Line, data);
        Assert.All(data.Arrays, entries => Assert.Empty(entries));
        Assert.Equal(1, host.Uploads);
    }

    [Fact]
    public void TranslucentWallSnapshotsVerticesAndResetsReusableState()
    {
        var host = new Recorder { SideLights = [Node(5, 1, 5, 5)] };
        var collector = new VmHardwareWallSubmission1547Slice(host);
        var wall = MakeWall(Render.Kind.Middle) with
        {
            Texture = MakeWall(Render.Kind.Middle).Texture! with { Translucent = true }, Lights = [], Glow = true
        };
        collector.PutWall(wall, Line, new(), false);
        Submission queued = Assert.Single(host.Queued);
        Assert.True(queued.Wall.TranslucentGeometry);
        Assert.Equal(25, queued.ViewDistance);
        Assert.Equal(new Render.Geometry(17, 4), queued.Wall.Vertices);
        Assert.Equal(8, queued.Wall.LightIndex);
        Assert.NotNull(queued.Wall.Lights);
        Assert.False(wall.TranslucentGeometry);
        Assert.Null(wall.Lights);
        Assert.Equal(0, wall.Vertices.Count);
        Assert.Equal(-1, wall.LightIndex);
    }

    [Fact]
    public void PersistentSolidDecalsReceiveLightBeforeQueueAndFullbrightClearsTint()
    {
        var host = new Recorder { PersistentBuffers = true };
        var collector = new VmHardwareWallSubmission1547Slice(host);
        var wall = MakeWall(Render.Kind.Top) with
        {
            Side = new Dither.Side(new Dither.Sector(null, new(Front.Floor), new(Front.Ceiling), [])),
            HasAttachedDecals = true, Glow = true
        };
        collector.PutWall(wall, Line, new(), false);
        Assert.Equal(new[] { "upload", "decals:8", "queue" }, host.Events);
        Assert.True(Assert.Single(host.Queued).Solid);
        host.FullbrightScene = true;
        collector.PutWall(wall, Line, new(), false);
        collector.PutWall(MakeWall(Render.Kind.Color) with { Texture = null }, Line, new(), true);
        Assert.Equal(2, host.Queued.Count);
        Assert.Equal(0xffffffu, host.Queued[1].Wall.Map.Light);
        Assert.False(host.Queued[1].Wall.Glow);
    }

    private static readonly Render.Surface Front = new(new(new(0, 0, 1), -10), new(new(0, 0, 1), 0));
    private static Render.Wall MakeWall(Render.Kind kind) => new()
    {
        Type = kind, Front = Front, Start = new(0, 0, 0), End = new(10, 0, 0), Normal = new(0, 0, 1),
        Top = new(10), Texture = new(1, false, false, 64, 64), Map = new(0x101010, 0, 0, 0, 0)
    };

    private static LightNode Node(double x, double y, double z, float radius, double offY = 0) =>
        new(new VmDynLight1252.Light { X = x, Y = y, Z = z, Radius = radius, OffY = offY }, true, false);

    private sealed class Recorder : Host
    {
        public bool LightAdditiveSurfaces => false;
        public bool HasDrawInfo => true;
        public bool FullbrightScene { get; set; }
        public bool HasDynamicLights => true;
        public bool PersistentBuffers { get; init; }
        public Vector2 ViewPosition => Vector2.Zero;
        public IReadOnlyList<LightNode?> SideLights { get; init; } = [];
        public IReadOnlyList<LightNode?> SectionLights { get; init; } = [];
        public int SideIndex { get; private set; } = -1;
        public int SectionIndex { get; private set; } = -1;
        public int Uploads { get; private set; }
        public List<Submission> Queued { get; } = [];
        public List<string> Events { get; } = [];
        public IReadOnlyList<LightNode?> GetSectionLights(int index)
        {
            SectionIndex = index;
            return SectionLights;
        }
        public IReadOnlyList<LightNode?> GetSideLights(int index)
        {
            SideIndex = index;
            return SideLights;
        }
        public int UploadLights(VmDynLight1252 data)
        {
            Uploads++;
            Events.Add("upload");
            return 8;
        }
        public bool IsMasked(Render.Texture texture) => false;
        public Render.Geometry MakeVertices(Render.Wall wall, bool translucent) => new(17, 4);
        public void ProcessDecals(Render.Wall wall) => Events.Add($"decals:{wall.LightIndex}");
        public void AddWall(Submission submission)
        {
            Queued.Add(submission);
            Events.Add("queue");
        }
    }
}
