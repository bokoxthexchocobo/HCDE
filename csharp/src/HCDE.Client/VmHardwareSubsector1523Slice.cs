using Clip = HCDE.Client.VmVisibilityClipper1463Slice;
using Dispatch = HCDE.Client.VmHardwareSubsectorDispatch1522Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;

namespace HCDE.Client;

/// <summary>Collects hardware drawing work for a visible BSP subsector.</summary>
public sealed class VmHardwareSubsector1523Slice(Lines lines, Dispatch dispatch, Fake fakeFlat,
    Clip horizontal, Clip vertical, Clip radar, VmHardwareSubsector1523Slice.Host host)
{
    private readonly Projection _horizontal = new(horizontal);
    private readonly Projection _vertical = new(vertical);
    private readonly Projection _radar = new(radar);
    public const int NoParticle = ushort.MaxValue;

    [Flags]
    public enum RenderFlags { RenderAll = 7, Processed = 8, Seen = 16 }
    public enum Job { Particle, Sprite, Flat, Portal }
    public enum Setup { Sprite, Flat }
    public sealed record Particle(Projection.Point Position, int Next = NoParticle);
    public sealed record Visual(Particle Particle, bool Euthanized);
    public sealed record Sector(Fake.Sector Geometry, Dispatch.Things Things, bool Secret, bool WasSecret)
    {
        public uint? ValidCount { get; set; }
        public bool Drawn { get; set; }
    }
    public sealed class Section
    {
        public bool Processed { get; set; }
    }
    public sealed record Subsector(Sector? Sector, Sector RenderSector, Section Section,
        Dispatch.Subsector Walls, IReadOnlyList<Visual?> Visuals, int ParticleHead,
        int MapSection, bool PolyOrigin, bool Hacked)
    {
        public RenderFlags Flags { get; set; }
        public bool Drawn { get; set; }
    }
    public sealed record Options(bool Deathmatch, bool RenderThings, bool RenderFlats, bool Dither,
        bool CurrentPortal, int MirrorSide, double ShadowDistance, int DitherCapacity);

    public interface Host
    {
        bool IsMapSectionVisible(int mapSection);
        bool ParticleInFront(Projection.Point point);
        bool SubsectorInFront(Subsector sub);
        Dispatch.Boundary? PortalBoundary { get; }
        void UpdateVertices(Sector sector);
        void Queue(Job job, Subsector sub, int? portal = null);
        void SetTiming(Setup setup, bool start);
        void ProcessParticle(Particle particle, Fake.Sector sector, Visual? visual);
        void ProcessFlat(Section section, Fake.Sector sector);
        void AddHackedSubsector(Subsector sub);
        int? GetPortalGroup(Fake.Sector sector, Sky.PlaneSide side);
        void AddSubsectorToPortal(int group, Subsector sub);
    }

    public void RenderParticles(Subsector sub, IReadOnlyList<Particle> particles, Fake.Sector front, bool clipPortal)
    {
        During(Setup.Sprite, () =>
        {
            foreach (var visual in sub.Visuals)
            {
                if (visual is { Euthanized: false } &&
                    (!clipPortal || !host.ParticleInFront(visual.Particle.Position)))
                    host.ProcessParticle(visual.Particle, front, visual);
            }
            for (var index = sub.ParticleHead; index != NoParticle; index = particles[index].Next)
            {
                var particle = particles[index];
                if (!clipPortal || !host.ParticleInFront(particle.Position))
                    host.ProcessParticle(particle, front, null);
            }
        });
    }

    public void DoSubsector(Subsector sub, Lines.View view, Lines.State state, Options options,
        IReadOnlyList<Particle> particles, List<Dispatch.Actor> ditherTargets,
        Action<Job, Subsector, int?>? submitJob = null)
    {
        if (sub.Sector is not { } sector || !host.IsMapSectionVisible(sub.MapSection) || sub.PolyOrigin)
            return;
        if ((sub.Flags & RenderFlags.Seen) != 0)
            lines.UnclipSubsector(view.Projection, sub.Walls.Segments.Select(entry => entry.Segment).ToArray());
        if (horizontal.Blocked)
            return;

        var front = fakeFlat.GetSector(sector.Geometry, state.Area);
        if (view.OutOfBounds)
        {
            if (sector.Secret && sector.WasSecret && !view.RadarEnabled)
                return;
            if (!sub.Walls.HasPolyobjects && !Visible(sub, sector.Geometry, view, options))
                return;
        }

        state.Drawn = sub.Drawn;
        if (view.PortalClip && host.SubsectorInFront(sub))
        {
            if (host.PortalBoundary is { } boundary)
                dispatch.AddSpecialPortalLines(sub.Walls, front, view, state, boundary);
            sub.Drawn = state.Drawn;
            return;
        }

        if (sector.ValidCount != view.ValidCount)
            host.UpdateVertices(sector);
        if (options.RenderThings && (sub.Visuals.Count != 0 || sub.ParticleHead != NoParticle))
        {
            if (view.Multithread)
                Queue(Job.Particle);
            else
                During(Setup.Sprite, () => RenderParticles(sub, particles, front, view.PortalClip));
        }

        dispatch.AddLines(sub.Walls, front, view, state);
        sub.Drawn = state.Drawn;
        if (sector.ValidCount != view.ValidCount)
        {
            sector.ValidCount = view.ValidCount;
            sector.Drawn = true;
            if (options.RenderThings && (sector.Things.Touching.Count != 0 || sector.Things.Portal.Count != 0))
            {
                if (view.Multithread)
                    Queue(Job.Sprite);
                else
                    During(Setup.Sprite, () => dispatch.RenderThings(sector.Things, front, view, state, options.ShadowDistance));
            }
            if (options.Dither && view.OutOfBounds && !options.CurrentPortal)
            {
                foreach (var actor in sector.Things.Touching)
                {
                    if (ditherTargets.Count >= options.DitherCapacity)
                        break;
                    if (actor.ValidCount != view.ValidCount && ((actor.Monster && !actor.Corpse) || actor.Missile))
                        ditherTargets.Add(actor);
                }
            }
        }

        if (!options.RenderFlats || (sub.Walls.Segments.Count <= 2 && !sub.Hacked) ||
            (!sector.Geometry.IgnoreHeightSector && sector.Geometry.HeightSector is not null && state.Area == Fake.Area.Default))
            return;
        if (!ReferenceEquals(sector, sub.RenderSector))
            front = fakeFlat.GetSector(sub.RenderSector.Geometry, state.Area);
        if (!sub.Section.Processed)
        {
            sub.Section.Processed = true;
            if (view.Multithread)
                Queue(Job.Flat);
            else
                During(Setup.Flat, () => host.ProcessFlat(sub.Section, front));
        }

        sub.Flags = RenderFlags.Processed;
        if (sub.Walls.Segments.Count > 2)
            sub.Flags |= RenderFlags.RenderAll;
        if (sub.Hacked)
            host.AddHackedSubsector(sub);
        AddPortalCoverage(Sky.PlaneSide.Ceiling);
        AddPortalCoverage(Sky.PlaneSide.Floor);

        void AddPortalCoverage(Sky.PlaneSide side)
        {
            if (host.GetPortalGroup(front, side) is not { } group)
                return;
            if (view.Multithread)
                Queue(Job.Portal, group);
            else
                host.AddSubsectorToPortal(group, sub);
        }

        void Queue(Job job, int? portal = null) => (submitJob ?? host.Queue)(job, sub, portal);
    }

    private bool Visible(Subsector sub, Fake.Sector sector, Lines.View view, Options options)
    {
        var angleVisible = false;
        var pitchVisible = false;
        var radarVisible = !view.RadarEnabled || view.NoFogOfWar || (sub.Drawn && !options.Deathmatch);
        var position = view.Projection.Position;
        var mirror = options.CurrentPortal ? options.MirrorSide : 0;
        var plane = mirror < 0 ? sector.Ceiling.Plane : sector.Floor.Plane;
        var planeZ = plane.HeightAt(new(position.X, position.Y, position.Z));
        foreach (var entry in sub.Walls.Segments)
        {
            var segment = entry.Segment;
            if (!angleVisible)
                angleVisible = AngleVisible(_horizontal, horizontal, view.Projection, segment);
            if (!radarVisible)
                radarVisible = AngleVisible(_radar, radar, view.Projection with { Radar = true }, segment);
            if (!pitchVisible)
            {
                var min = Pitch(segment.First, sector.Floor.Plane);
                var max = Pitch(segment.First, sector.Ceiling.Plane);
                pitchVisible = vertical.IsVisible(min, max);
                if (!pitchVisible)
                {
                    var secondMin = Pitch(segment.Second, sector.Floor.Plane);
                    var secondMax = Pitch(segment.Second, sector.Ceiling.Plane);
                    if (unchecked((int)secondMin) < unchecked((int)min))
                        min = secondMin;
                    if (unchecked((int)secondMax) > unchecked((int)max))
                        max = secondMax;
                    pitchVisible = vertical.IsVisible(min, max);
                }
            }
            if (angleVisible && pitchVisible && radarVisible)
                return true;
        }
        return false;

        uint Pitch(Lines.Vertex point, Sky.PlaneEquation surface)
        {
            var z = surface.HeightAt(new(point.X, point.Y, 0));
            return _vertical.PointToPseudoPitch(view.Projection, point.X, point.Y, mirror == 0 ? z : 2 * planeZ - z);
        }
    }

    private static bool AngleVisible(Projection projection, Clip clip, Projection.View view, Lines.Segment segment)
    {
        var start = projection.PointToPseudoAngle(view, segment.Second.X, segment.Second.Y);
        var end = projection.PointToPseudoAngle(view, segment.First.X, segment.First.Y);
        return unchecked(start - end) >= 0x80000000u && clip.IsVisible(start, end);
    }

    private void During(Setup setup, Action process)
    {
        host.SetTiming(setup, true);
        try
        {
            process();
        }
        finally
        {
            host.SetTiming(setup, false);
        }
    }
}
