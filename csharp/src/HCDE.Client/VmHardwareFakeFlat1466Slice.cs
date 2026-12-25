using Sky = HCDE.Client.VmSkyPortal1461Slice;

namespace HCDE.Client;

/// <summary>Hardware fake floor and ceiling sector construction.</summary>
public sealed class VmHardwareFakeFlat1466Slice(int skyFlat, int pipelineCount)
{
    public enum Area { Default, Normal, Below, Above }

    public readonly record struct Transform(double XOffset, double YOffset, double BaseYOffset,
        double XScale, double YScale, double Angle, double BaseAngle);
    public sealed record Surface(Sky.PlaneEquation Plane, int Texture, double TextureZ, Transform Transform,
        int Light, uint Flags, int Portal, int IndexBuffer, IReadOnlyList<double> PipelineHeights);
    public sealed record Sector(int Id, Surface Floor, Surface Ceiling, int FakeFloorBuffer, int FakeCeilingBuffer,
        int Light, VmWallDecal1465Slice.Colormap Colormap, IReadOnlyList<uint> SpecialColors)
    {
        public Sector? HeightSector { get; init; }
        public bool IgnoreHeightSector { get; init; }
        public bool Overlapping { get; init; }
        public bool FakeFloorOnly { get; init; }
        public bool ClipFakePlanes { get; init; }
        public bool NoFakeLight { get; init; }
    }

    private readonly Dictionary<int, Sector> cache = [];
    private readonly object cacheLock = new();

    public Sector GetSector(Sector source, Area area, bool back = false, bool useLocalCopy = false)
    {
        lock (cacheLock)
            return GetSectorCore(source, area, back, useLocalCopy);
    }

    private Sector GetSectorCore(Sector source, Area area, bool back, bool useLocalCopy)
    {
        var control = source.IgnoreHeightSector ? null : source.HeightSector;
        if (control is null || ReferenceEquals(control, source))
        {
            if (!back || !source.Overlapping) return source;
            if (cache.TryGetValue(source.Id, out var overlapping)) return overlapping;
            return Remember(source with
            {
                Floor = source.Floor with { Plane = Flip(source.Ceiling.Plane), TextureZ = source.Ceiling.TextureZ, Portal = 0 },
                Ceiling = source.Ceiling with { Portal = 0 }
            }, useLocalCopy);
        }

        if (cache.TryGetValue(source.Id, out var cached)) return cached;
        if (area == Area.Above && control.FakeFloorOnly) area = Area.Normal;
        var floor = source.Floor;
        var ceiling = source.Ceiling;
        var clipped = control.ClipFakePlanes;

        if (!clipped || CanCopy(control.Floor.Plane, floor.Plane, ceiling.Plane))
        {
            floor = CopyGeometry(floor, control.Floor, source.FakeFloorBuffer);
            if (clipped) floor = floor with { Texture = control.Floor.Texture };
        }
        else if (control.FakeFloorOnly)
        {
            if (area == Area.Below)
                return Remember(ApplyTransferColors(source, control), useLocalCopy);
            // Native allocation caches a copy even when the first call returns the source.
            Remember(source with { }, useLocalCopy);
            return source;
        }

        if (!control.FakeFloorOnly && (!clipped || CanCopy(control.Ceiling.Plane, ceiling.Plane, source.Floor.Plane)))
        {
            ceiling = CopyGeometry(ceiling, control.Ceiling, source.FakeCeilingBuffer);
            if (clipped) ceiling = ceiling with { Texture = control.Ceiling.Texture };
        }

        switch (area)
        {
            case Area.Below:
                floor = CopyGeometry(floor, source.Floor, source.Floor.IndexBuffer) with
                {
                    Texture = clipped ? source.Floor.Texture : control.Floor.Texture,
                    Transform = control.Floor.Transform
                };
                var hasSky = control.Ceiling.Texture == skyFlat;
                ceiling = CopyGeometry(ceiling, control.Floor, source.FakeFloorBuffer) with
                {
                    Plane = Flip(control.Floor.Plane),
                    Portal = 0,
                    Texture = hasSky ? floor.Texture : clipped ? control.Floor.Texture : control.Ceiling.Texture,
                    Transform = hasSky ? floor.Transform : control.Ceiling.Transform
                };
                break;
            case Area.Above:
                floor = CopyGeometry(floor, source.Ceiling, source.FakeCeilingBuffer) with
                {
                    Plane = Flip(control.Ceiling.Plane),
                    TextureZ = control.Ceiling.TextureZ,
                    Portal = 0,
                    Texture = control.Floor.Texture == skyFlat ? control.Ceiling.Texture : control.Floor.Texture,
                    Transform = control.Floor.Texture == skyFlat ? control.Ceiling.Transform : control.Floor.Transform
                };
                ceiling = CopyGeometry(ceiling, source.Ceiling, source.Ceiling.IndexBuffer, control.Ceiling) with
                {
                    Texture = clipped ? source.Ceiling.Texture : control.Ceiling.Texture,
                    Transform = control.Ceiling.Transform
                };
                break;
        }

        var result = source with { Floor = floor, Ceiling = ceiling };
        if (area is Area.Below or Area.Above) result = ApplyTransferColors(result, control);
        return Remember(result, useLocalCopy);
    }

    public void Clear()
    {
        lock (cacheLock)
            cache.Clear();
    }

    private Sector Remember(Sector sector, bool useLocalCopy)
    {
        if (!useLocalCopy) cache[sector.Id] = sector;
        return sector;
    }

    private Surface CopyGeometry(Surface destination, Surface source, int indexBuffer, Surface? heightsFrom = null)
    {
        var heights = destination.PipelineHeights.ToArray();
        for (var index = 0; index < pipelineCount; index++)
            heights[index] = (heightsFrom ?? source).PipelineHeights[index];
        return destination with
        {
            Plane = source.Plane, TextureZ = source.TextureZ, IndexBuffer = indexBuffer,
            PipelineHeights = Array.AsReadOnly(heights)
        };
    }

    private static Sector ApplyTransferColors(Sector destination, Sector control)
    {
        var result = destination with
        {
            Colormap = control.Colormap,
            SpecialColors = Array.AsReadOnly(control.SpecialColors.ToArray())
        };
        if (control.NoFakeLight) return result;
        return result with
        {
            Light = control.Light,
            Floor = result.Floor with { Light = control.Floor.Light, Flags = control.Floor.Flags },
            Ceiling = result.Ceiling with { Light = control.Ceiling.Light, Flags = control.Ceiling.Flags }
        };
    }

    private static Sky.PlaneEquation Flip(Sky.PlaneEquation plane) =>
        new(new(-plane.Normal.X, -plane.Normal.Y, -plane.Normal.Z), -plane.D);

    private static bool CanCopy(Sky.PlaneEquation incoming, Sky.PlaneEquation current, Sky.PlaneEquation opposite) =>
        incoming.Normal != current.Normal ||
        (incoming.D < current.D && (opposite.Normal != Flip(current).Normal || incoming.D > -opposite.D));
}
