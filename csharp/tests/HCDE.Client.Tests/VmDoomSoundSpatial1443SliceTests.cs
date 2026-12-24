using System.Numerics;
using static HCDE.Client.VmDoomSoundSpatial1443Slice;

namespace HCDE.Client.Tests;

public class VmDoomSoundSpatial1443SliceTests
{
    private sealed class Capture : Geometry
    {
        public Sector? At { get; set; }
        public List<string> Reports { get; } = [];
        public List<Point2> SectorQueries { get; } = [];
        public List<Point2> WallQueries { get; } = [];
        public List<Point2> PlaneQueries { get; } = [];
        public List<(int Listener, int Source)> OffsetQueries { get; } = [];
        public override Sector? SectorAt(Point2 point) => At;
        public override Point2 Displacement(int listenerGroup, int sourceGroup)
        {
            OffsetQueries.Add((listenerGroup, sourceGroup));
            return new(10, -20);
        }
        public override Point2 ClosestSectorPoint(Sector sector, Point2 listener)
        {
            SectorQueries.Add(listener);
            return new(35, 30);
        }
        public override Wall ClosestPolyobjectWall(Polyobject polyobject, Point2 listener)
        {
            WallQueries.Add(listener);
            return new(new(15, 25), Surface);
        }
        public override double FloorAt(Sector sector, Point2 point)
        {
            PlaneQueries.Add(point);
            return 8;
        }
        public override double CeilingAt(Sector sector, Point2 point)
        {
            PlaneQueries.Add(point);
            return 18;
        }
        public override void Report(string message) => Reports.Add(message);
    }

    private static Sector Surface => new(3, 9, new(50, 40));
    private static Listener Camera => new(new(20, 42, 25), new(20, 30, 42), 7);

    [Fact]
    public void ActorAndDetachedOriginsUsePortalOffsetsAndSoundAxes()
    {
        var backend = new Capture { At = Surface };
        var spatial = new VmDoomSoundSpatial1443Slice(backend);
        var actor = new Actor(new(110, 200, 5), new(1, -3, 2), 9, "Monster");
        Assert.Equal(new Motion(new(100, 5, 220), new(35, 70, -105)), spatial.Calculate(actor, Camera, 0, 0));
        Assert.Equal(new Motion(new(100, 25, 220), Vector3.Zero),
            spatial.Calculate(actor, Camera, 0, Flags.ListenerHeight, calculateVelocity: false));
        var point = new Detached(new(110, 5, 200));
        Assert.Equal(new Motion(new(100, 5, 220), Vector3.Zero), spatial.Calculate(point, Camera, 0, 0));
        Assert.Equal(new Motion(new(100, 0, 220), Vector3.Zero), spatial.Calculate(point, null, 0, Flags.ListenerHeight));
        Assert.Equal(new[] { (7, 9), (7, 9), (7, 9), (0, 9) }, backend.OffsetQueries);
        Assert.Equal(Camera.SoundPosition, spatial.Calculate(null, Camera, 0, 0).Position);
    }

    [Fact]
    public void SectorOriginSelectsBoundaryInteriorAndLegacyCenter()
    {
        var backend = new Capture();
        var spatial = new VmDoomSoundSpatial1443Slice(backend);
        var source = new SectorOrigin(Surface);
        Assert.Equal(new Vector3(25, 8, 50), spatial.Calculate(source, Camera, FloorChannel, Flags.Area).Position);
        Assert.Equal(new Point2(30, 22), Assert.Single(backend.SectorQueries));
        backend.At = Surface;
        Assert.Equal(new Vector3(20, 25, 42), spatial.Calculate(source, Camera, CeilingChannel, Flags.Area).Position);
        Assert.Equal(new Vector3(20, 18, 42), spatial.Calculate(source, Camera, InteriorChannel, Flags.Area).Position);
        var legacy = new SectorOrigin(Surface with { LegacyOrigin = true });
        Assert.Equal(new Vector3(40, 18, 60), spatial.Calculate(legacy, Camera, InteriorChannel, Flags.Area).Position);
        Assert.Equal(new Vector3(40, 25, 60), spatial.Calculate(source, Camera, FloorChannel, 0).Position);
        Assert.Single(backend.SectorQueries);
        Assert.All(backend.PlaneQueries, point => Assert.Equal(new Point2(30, 22), point));
    }

    [Fact]
    public void PolyobjectAlwaysUsesWallAndClampsToTheWallSector()
    {
        var backend = new Capture { At = Surface };
        var spatial = new VmDoomSoundSpatial1443Slice(backend);
        var source = new Polyobject(8, 9);
        var result = spatial.Calculate(source, Camera, 0, 0);
        Assert.Equal(new Motion(new(5, 18, 45), Vector3.Zero), result);
        Assert.Equal(new Point2(30, 22), Assert.Single(backend.WallQueries));
        Assert.Equal(new[] { new Point2(30, 22), new Point2(30, 22) }, backend.PlaneQueries);
        Assert.Equal(new Vector3(5, 25, 45), spatial.Calculate(source, Camera, 0, Flags.ListenerHeight).Position);
    }

    [Fact]
    public void ActorValidationReportsBothInvalidVectorsInMapOrder()
    {
        var backend = new Capture();
        var spatial = new VmDoomSoundSpatial1443Slice(backend);
        var actor = new Actor(default, default, 0, "Monster");
        Assert.True(spatial.Validate(actor, new(new(1048576, 0, 0), new(0, 73400320, 0))));
        var invalid = new Motion(new(float.NaN, 2, 3), new(1, 2, float.PositiveInfinity));
        Assert.False(spatial.Validate(actor, invalid));
        Assert.Equal(new[] { "Invalid sound position (NaN, 3.000000, 2.000000) for actor of class Monster",
            "Invalid sound velocity (1.000000, Infinity, 2.000000) for actor of class Monster" }, backend.Reports);
        Assert.True(spatial.Validate(new Polyobject(8, 0), invalid));
        Assert.Equal(2, backend.Reports.Count);
    }
}
