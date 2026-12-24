using System.Numerics;
using HCDE.Playsim;
using MapPoint = HCDE.Client.VmOpenAlChannels1426Slice.Point;

namespace HCDE.Client;

/// <summary>Perceived sound origins and actor motion validation from s_doomsound.cpp.</summary>
public sealed class VmDoomSoundSpatial1443Slice(VmDoomSoundSpatial1443Slice.Geometry geometry)
{
    public const int FloorChannel = 1;
    public const int CeilingChannel = 2;
    public const int InteriorChannel = 4;
    private const float PositionLimit = 1024f * 1024f;
    private const float VelocityLimit = 2 * PositionLimit * GameTicClock.TicRate;

    public readonly record struct Point2(double X, double Y);
    public readonly record struct Listener(MapPoint Position, Vector3 SoundPosition, int PortalGroup);
    public readonly record struct Motion(Vector3 Position, Vector3 Velocity);
    public sealed record Sector(int Id, int PortalGroup, Point2 Center, bool LegacyOrigin = false);
    public sealed record Wall(Point2 Point, Sector Sector);

    [Flags]
    public enum Flags { Area = 1, ListenerHeight = 2 }
    public abstract record Origin;
    public sealed record Actor(MapPoint Position, MapPoint Velocity, int PortalGroup, string? ClassName) : Origin;
    public sealed record Detached(Vector3 SoundPosition) : Origin;
    public sealed record SectorOrigin(Sector Sector) : Origin;
    public sealed record Polyobject(int Id, int PortalGroup) : Origin;

    public abstract class Geometry
    {
        public abstract Sector? SectorAt(Point2 point);
        public abstract Point2 Displacement(int listenerGroup, int sourceGroup);
        public abstract Point2 ClosestSectorPoint(Sector sector, Point2 listener);
        public abstract Wall ClosestPolyobjectWall(Polyobject polyobject, Point2 listener);
        public abstract double FloorAt(Sector sector, Point2 point);
        public abstract double CeilingAt(Sector sector, Point2 point);
        public abstract void Report(string message);
    }

    public Motion Calculate(Origin? source, Listener? listener, int channel, Flags flags, bool calculateVelocity = true)
    {
        var listenerMap = listener?.Position ?? default;
        var position = listener?.SoundPosition ?? Vector3.Zero;
        var velocity = Vector3.Zero;
        var listenerGroup = listener?.PortalGroup ?? 0;
        var listenerHeight = flags.HasFlag(Flags.ListenerHeight);

        switch (source)
        {
            case Detached detached:
                var point = detached.SoundPosition;
                var sector = geometry.SectorAt(new(point.X, point.Z))
                    ?? throw new InvalidOperationException("Detached sound origin is outside the available sectors.");
                var displacement = geometry.Displacement(listenerGroup, sector.PortalGroup);
                position = new(point.X - (float)displacement.X,
                    listenerHeight ? (float)listenerMap.Z : point.Y, point.Z - (float)displacement.Y);
                break;

            case Actor actor:
                var actorOffset = geometry.Displacement(listenerGroup, actor.PortalGroup);
                position = ToSound(Shift(actor.Position, actorOffset, -1));
                if (calculateVelocity)
                {
                    var v = actor.Velocity;
                    velocity = ToSound(new(v.X * GameTicClock.TicRate, v.Y * GameTicClock.TicRate, v.Z * GameTicClock.TicRate));
                }
                break;

            case SectorOrigin origin:
                var sectorOffset = geometry.Displacement(listenerGroup, origin.Sector.PortalGroup);
                if (flags.HasFlag(Flags.Area))
                {
                    position = SectorSoundOrigin(Shift(listenerMap, sectorOffset, 1), origin.Sector, channel, position.Y);
                    position = RemoveDisplacement(position, sectorOffset);
                }
                else
                {
                    position.X = (float)(origin.Sector.Center.X - sectorOffset.X);
                    position.Z = (float)(origin.Sector.Center.Y - sectorOffset.Y);
                    listenerHeight = true;
                }
                break;

            case Polyobject polyobject:
                var polyOffset = geometry.Displacement(listenerGroup, polyobject.PortalGroup);
                position = PolyobjectSoundOrigin(Shift(listenerMap, polyOffset, 1), polyobject);
                position = RemoveDisplacement(position, polyOffset);
                break;
        }

        if (listenerHeight && listener is not null) position.Y = (float)listenerMap.Z;
        return new(position, velocity);
    }

    private Vector3 SectorSoundOrigin(MapPoint listener, Sector sector, int channel, float currentHeight)
    {
        var xy = new Point2(listener.X, listener.Y);
        var origin = sector.LegacyOrigin ? sector.Center :
            geometry.SectorAt(xy)?.Id == sector.Id ? xy : geometry.ClosestSectorPoint(sector, xy);
        var height = channel switch
        {
            FloorChannel => Math.Min(geometry.FloorAt(sector, xy), listener.Z),
            CeilingChannel => Math.Max(geometry.CeilingAt(sector, xy), listener.Z),
            InteriorChannel => ClampHeight(listener.Z, geometry.FloorAt(sector, xy), geometry.CeilingAt(sector, xy)),
            _ => currentHeight
        };
        return new((float)origin.X, (float)height, (float)origin.Y);
    }

    private Vector3 PolyobjectSoundOrigin(MapPoint listener, Polyobject polyobject)
    {
        var xy = new Point2(listener.X, listener.Y);
        var wall = geometry.ClosestPolyobjectWall(polyobject, xy);
        var height = ClampHeight(listener.Z, geometry.FloorAt(wall.Sector, xy), geometry.CeilingAt(wall.Sector, xy));
        return new((float)wall.Point.X, (float)height, (float)wall.Point.Y);
    }

    private static double ClampHeight(double height, double floor, double ceiling) =>
        Math.Max(Math.Min(height, ceiling), floor);

    private static MapPoint Shift(MapPoint point, Point2 offset, int direction) =>
        new(point.X + direction * offset.X, point.Y + direction * offset.Y, point.Z);

    internal static Vector3 ToSound(MapPoint point) => new((float)point.X, (float)point.Z, (float)point.Y);

    private static Vector3 RemoveDisplacement(Vector3 point, Point2 offset) =>
        new(point.X - (float)offset.X, point.Y, point.Z - (float)offset.Y);

    public bool Validate(Origin? source, Motion motion)
    {
        if (source is not Actor actor) return true;
        var position = ValidateVector(motion.Position, PositionLimit, "position", actor.ClassName);
        return ValidateVector(motion.Velocity, VelocityLimit, "velocity", actor.ClassName) && position;
    }

    private bool ValidateVector(Vector3 value, float limit, string name, string? className)
    {
        if (InRange(value.X, limit) && InRange(value.Y, limit) && InRange(value.Z, limit)) return true;
        var actor = className is null ? "" : $" for actor of class {className}";
        geometry.Report(FormattableString.Invariant($"Invalid sound {name} ({value.X:F6}, {value.Z:F6}, {value.Y:F6}){actor}"));
        return false;
    }

    private static bool InRange(float value, float limit) => value >= -limit && value <= limit;
}
