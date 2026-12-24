using System.Numerics;
using Draw = HCDE.Client.VmHwFlat1470Slice;
using Render = HCDE.Client.VmHwFlat1471Slice;
using SectorDraw = HCDE.Client.VmHwSectorFlats1472Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;

namespace HCDE.Client.Tests;

public class VmHwSectorFlats1472SliceTests
{
    private static readonly Draw.Section Section = new(0, 1, 6, 2);
    private static readonly Colormap FrontMap = new(4, 8, 12, 16, 20);

    [Fact]
    public void BasePlanesUseFrontGeometryAndRealSectorLightingWithAsymmetricAbsoluteRules()
    {
        var real = Sector(0, 90);
        var front = Sector(10, 80);
        var host = new TestHost(new(real, default, [Rover(24, 32) with { Exists = false }]));
        var renderer = new SectorDraw(host);
        var source = new SectorDraw.FrontSector(front, new(30, 11, true, 0.5f, 0),
            new(60, 22, true, null, 0.25f), FrontMap);
        var flags = renderer.ProcessSector(source, Section, new(new(0, 0, 40), default, false),
            SectorDraw.Pass.Floor | SectorDraw.Pass.Ceiling, SectorDraw.Pass.None);

        Assert.Equal(SectorDraw.Pass.Floor | SectorDraw.Pass.Ceiling, flags);
        Assert.Equal(new[] { front.Floor.Equation, real.Ceiling.Equation },
            host.Lookups.Select(lookup => lookup.Plane));
        Assert.All(host.Lookups, lookup =>
        {
            Assert.Same(real, lookup.Real);
            Assert.Same(front, lookup.Front);
        });
        var floor = host.Submitted[0].Flat;
        var ceiling = host.Submitted[1].Flat;
        Assert.Same(real, floor.Sector);
        Assert.Same(real, ceiling.Sector);
        Assert.Equal((10f, 96, 11, true, 0.5f), (floor.Height, floor.LightLevel, floor.IndexStart, floor.Stack, floor.Alpha));
        Assert.Equal((80f, 60, 22, false, 0.75f),
            (ceiling.Height, ceiling.LightLevel, ceiling.IndexStart, ceiling.Stack, ceiling.Alpha));
    }

    [Fact]
    public void OrthographicHackKeepsSectionFlagsAndSkyMarksVisibilityWithoutQueueingAFlat()
    {
        var real = Sector(0, 90);
        var front = Sector(10, 80);
        var host = new TestHost(new(real, default, []));
        var renderer = new SectorDraw(host);
        var source = new SectorDraw.FrontSector(front, new(30, 11, false, null, 0),
            new(60, 22, false, null, 0), FrontMap);
        var view = new SectorDraw.View(new(0, 0, 1000), new(0, 0, -1), true);
        var requested = SectorDraw.Pass.Floor | SectorDraw.Pass.Ceiling;
        var result = renderer.ProcessSector(source, null, view, requested, SectorDraw.Pass.Ceiling,
            disabledSectionPlanes: SectorDraw.Pass.Floor, hacks: Render.Hack.Plane);
        Assert.Equal(SectorDraw.Pass.Ceiling, result);
        var hacked = Assert.Single(host.Submitted).Flat;
        Assert.Equal(Render.Hack.Plane, hacked.Hacks);
        Assert.Null(hacked.Section);

        host.Submitted.Clear();
        host.SkyFlat = front.Floor.TextureId;
        result = renderer.ProcessSector(source, Section, view, requested, SectorDraw.Pass.None);
        Assert.Equal(SectorDraw.Pass.Floor, result);
        Assert.Empty(host.Submitted);
    }

    [Fact]
    public void ThreeDFloorPassesTraverseOppositeDirectionsAndPreserveFixedAndFogLighting()
    {
        var real = Sector(0, 100);
        var fixedMap = new Colormap(21, 22, 23, 24, 25);
        var high = Rover(68, 76);
        var low = Rover(24, 32) with
        {
            BothPlanes = true,
            Fix = new(200, fixedMap)
        };
        var fog = Rover(45, 48);
        fog = fog with { Render = fog.Render with { Fog = true } };
        var inside = Rover(80, 90) with { ThisInside = true };
        var host = new TestHost(new(real, default, [inside, high, fog, low]));
        var renderer = new SectorDraw(host);
        var source = new SectorDraw.FrontSector(real, default, default, FrontMap);
        var result = renderer.ProcessSector(source, Section, new(new(0, 0, 50), default, false),
            SectorDraw.Pass.ThreeDPlanes, SectorDraw.Pass.None);

        Assert.Equal(SectorDraw.Pass.ThreeDPlanes, result);
        Assert.Equal(new[] { 68f, 24f, 32f, 48f }, host.Submitted.Select(item => item.Flat.Height));
        Assert.Equal(new[] { true, false, false, false }, host.Submitted.Select(item => item.Flat.Ceiling));
        Assert.All(host.Submitted, item =>
        {
            Assert.True(item.Flat.Render3DPlanes);
            Assert.False(item.Flat.Stack);
        });
        Assert.Equal(fixedMap, host.Submitted[1].Flat.Map);
        Assert.Equal(200, host.Submitted[1].Flat.LightLevel);
        Assert.True(host.Submitted[3].Fog);
        Assert.Null(host.Submitted[3].Flat.Texture);
        Assert.Equal(FrontMap.Fade, host.Submitted[3].Flat.Map.Fade);

        host.Submitted.Clear();
        host.Fullbright = true;
        renderer.ProcessSector(source, Section, new(new(0, 0, 50), default, false),
            SectorDraw.Pass.ThreeDPlanes, SectorDraw.Pass.None);
        Assert.Equal(new[] { 68f, 24f, 32f }, host.Submitted.Select(item => item.Flat.Height));
    }

    [Fact]
    public void TranslucentTopKeepsTheNextCoincidentFloorInTheTraversal()
    {
        var real = Sector(0, 100);
        var lower = Rover(10, 20);
        var upper = Rover(12, 20);
        var source = new SectorDraw.FrontSector(real, default, default, FrontMap);
        var view = new SectorDraw.View(new(0, 0, 50), default, false);
        var opaque = new TestHost(new(real, default, [upper, lower]));
        var translucent = new TestHost(new(real, default, [upper, lower with { Render = lower.Render with { Alpha = 128 } }]));
        new SectorDraw(opaque).ProcessSector(source, Section, view, SectorDraw.Pass.ThreeDPlanes, SectorDraw.Pass.None);
        new SectorDraw(translucent).ProcessSector(source, Section, view, SectorDraw.Pass.ThreeDPlanes, SectorDraw.Pass.None);

        Assert.Single(opaque.Submitted);
        Assert.Equal(new[] { 20f, 20f }, translucent.Submitted.Select(item => item.Flat.Height));
        Assert.Equal(new[] { 128 / 255f, 1f }, translucent.Submitted.Select(item => item.Flat.Alpha));
    }

    private static Render.Sector Sector(int floor, int ceiling)
    {
        var transform = new Draw.TextureTransform(Vector2.Zero, Vector2.One, 0);
        return new(7, false, [],
            new(new(new(0, 0, 1), -floor), 9, transform),
            new(new(new(0, 0, -1), ceiling), 9, transform));
    }

    private static SectorDraw.Floor3D Rover(int floor, int ceiling)
    {
        var model = Sector(floor, ceiling);
        return new(new(new(model.Ceiling.Equation, model, true, ceiling),
            new(model.Floor.Equation, model, false, floor), 255, false, false));
    }

    private sealed class TestHost(SectorDraw.Sector real) : VmHwFlat1471SliceTests.RecordingHost, SectorDraw.Host
    {
        public int SkyFlat { get; set; } = 99;
        public override Render.Texture AvailableTexture { get; } = new(9, new(64, 64, false), true, false, false);
        public List<(Render.Sector Real, Render.Sector Front, Plane Plane)> Lookups { get; } = [];
        public SectorDraw.Sector GetRealSector(int index)
        {
            Assert.Equal(real.Geometry.Index, index);
            return real;
        }

        public SectorDraw.BaseLight FindBaseLight(Render.Sector realSector, Render.Sector frontSector,
            Plane plane, bool underside)
        {
            Lookups.Add((realSector, frontSector, plane));
            return new(new(96, new(1, 2, 3, 4, 5), false), false, false);
        }
    }
}
