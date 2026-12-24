using Sky = HCDE.Client.VmSkyPortal1461Slice;
using Texture = HCDE.Client.VmSkyRender1460Slice.Texture;

namespace HCDE.Client.Tests;

public class VmSkyPortal1461SliceTests
{
    private sealed class Host : Sky.Host
    {
        public Sky.View? CurrentView { get; set; } = new(new(0, 0, 32), new(1, 0, 0));
        public List<(int, bool)> Lookups { get; } = [];
        public List<Sky.Submission> Submissions { get; } = [];
        public int InvalidTexture { get; set; } = -1;
        public Texture? GetTexture(int id, bool resolveReplacement)
        {
            Lookups.Add((id, resolveReplacement));
            return id <= 0 ? null : new Texture(id, 256, 128, IsValid: id != InvalidTexture);
        }
        public void Submit(Sky.Submission submission) => Submissions.Add(submission);
    }

    private static readonly Sky.Surface Floor = new(9, new(new(0, 0, 1), 0));
    private static readonly Sky.Surface Ceiling = new(9, new(new(0, 0, -1), 64));
    private static readonly Sky.WallSpan Span = new(new(64, 65), new(0, 1));
    private static Sky.Level MakeLevel() => new(10, 20, 30, 9, [new(new(40), new(41, 32768, 19), 0)])
    {
        PrimaryScroll = 1, SecondaryScroll = 2, MistScroll = 3
    };

    [Fact]
    public void SkyTransferUsesTheSwappedSideAndFallsBackOnAnInvalidTexture()
    {
        var host = new Host();
        var renderer = new Sky(MakeLevel() with { SwapSkies = true, SkyFog = 1 }, host);
        var sector = new Sky.Sector(Floor, Ceiling with { PrimarySky = 11, SecondarySky = 21 });
        var info = renderer.CreateSkyInfo(sector, Sky.PlaneSide.Ceiling, Sky.SkyFlatTransfer | 1, 0xff112233);
        Assert.Equal(41, info.Main.Texture!.Id);
        Assert.Equal(180, info.Main.XOffset);
        Assert.Equal(19, info.YOffset);
        Assert.True(info.Mirrored);
        Assert.Equal(0x00112233u, info.FadeColor);
        Assert.Equal((30, 3f), (info.Mist.Texture!.Id, info.Mist.XOffset));
        Assert.Equal(new[] { (41, true), (30, true) }, host.Lookups);

        host.InvalidTexture = 41;
        host.Lookups.Clear();
        info = renderer.CreateSkyInfo(sector, Sky.PlaneSide.Ceiling, Sky.SkyFlatTransfer | 1, 0);
        Assert.Equal(21, info.TextureId);
        Assert.Equal(2, info.Main.XOffset);
        Assert.True(info.Secondary);
        Assert.False(info.Mirrored);
        Assert.Equal(new[] { (41, true), (21, true), (30, true) }, host.Lookups);
    }

    [Fact]
    public void MissingTransferLineFallsBackToTheSectorSky()
    {
        var host = new Host();
        var renderer = new Sky(MakeLevel(), host);
        var info = renderer.CreateSkyInfo(new(Floor, Ceiling), Sky.PlaneSide.Ceiling, Sky.SkyFlatTransfer | 2, 0);
        Assert.Equal(10, info.Main.Texture!.Id);
        Assert.Equal(new[] { (10, true), (30, true) }, host.Lookups);
    }

    [Fact]
    public void DoubleSkyRetainsPrimaryOverlayAndAvoidsDuplicatingTheSameSky()
    {
        var host = new Host();
        var renderer = new Sky(MakeLevel() with { DoubleSky = true }, host);
        var different = renderer.CreateSkyInfo(new(Floor, Ceiling), Sky.PlaneSide.Floor, 0, 0);
        Assert.Equal(20, different.Main.Texture!.Id);
        Assert.Equal(10, different.Overlay.Texture!.Id);
        Assert.Equal(new[] { (10, false), (20, true), (30, true) }, host.Lookups);

        var same = renderer.CreateSkyInfo(new(Floor with { SecondarySky = 10 }, Ceiling), Sky.PlaneSide.Floor, 0, 0);
        Assert.True(same.DoubleSky);
        Assert.Null(same.Main.Texture);
        Assert.Equal(10, same.Overlay.Texture!.Id);
        Assert.False(same.Secondary);
    }

    [Fact]
    public void PlanePortalSelectionHandlesRecursionViewCullingAndReflections()
    {
        var host = new Host();
        var renderer = new Sky(MakeLevel(), host);
        var stack = new Sky.Portal(1, Sky.PortalKind.LinkedPortal);
        var sector = new Sky.Sector(Floor, Ceiling with { ValidatedPortal = stack, PortalGroup = 8 });
        renderer.SkyPlane(sector, Sky.PlaneSide.Ceiling, true, Span, 0);
        Assert.Equal(8, Assert.Single(host.Submissions).PortalGroup);
        host.Submissions.Clear();
        host.CurrentView = host.CurrentView! with { InFloorStack = true };
        renderer.SkyPlane(sector, Sky.PlaneSide.Ceiling, true, Span, 0);
        host.CurrentView = host.CurrentView! with { InFloorStack = false, DoOutOfBounds = true, Position = new(0, 0, 64) };
        renderer.SkyPlane(sector, Sky.PlaneSide.Ceiling, true, Span, 0);
        Assert.Empty(host.Submissions);

        var mirror = sector with { Ceiling = Ceiling with { Flat = 99, Reflectivity = .5 } };
        renderer.SkyPlane(mirror, Sky.PlaneSide.Ceiling, true, Span, 0);
        Assert.Equal(Sky.SubmissionKind.PlaneMirror, Assert.Single(host.Submissions).Kind);
        host.Submissions.Clear();
        renderer.SkyPlane(sector with { Ceiling = sector.Ceiling with { ValidatedPortal = stack with { InSkybox = true } } },
            Sky.PlaneSide.Ceiling, true, Span, 0);
        Assert.Equal(Sky.SubmissionKind.Sky, Assert.Single(host.Submissions).Kind);
    }

    [Fact]
    public void LineAndOneSidedWallSubmitTheExpectedPortalSpans()
    {
        var host = new Host();
        var renderer = new Sky(MakeLevel(), host);
        var portal = new Sky.Portal(1, Sky.PortalKind.SkyViewpoint, InSkybox: true, HasSkybox: true);
        var sector = new Sky.Sector(Floor, Ceiling);
        renderer.SkyLine(sector, portal, Span.Top, Span.Bottom, 0);
        var fallback = Assert.Single(host.Submissions);
        Assert.Equal(Sky.SubmissionKind.Sky, fallback.Kind);
        Assert.Equal(Span, fallback.Span);
        Assert.Null(fallback.Side);

        host.Submissions.Clear();
        renderer.SkyLine(sector, portal with { InSkybox = false }, Span.Top, Span.Bottom, 0);
        Assert.Equal(Sky.SubmissionKind.Skybox, Assert.Single(host.Submissions).Kind);
        host.Submissions.Clear();
        host.CurrentView = null;
        renderer.SkyNormal(sector, Span.Top, Span.Bottom, 0);
        Assert.Equal(new[] { Sky.SubmissionKind.DeferredSky, Sky.SubmissionKind.DeferredSky },
            host.Submissions.Select(submission => submission.Kind));
        Assert.Equal(new Sky.WallSpan(new(32768, 32768), Span.Top), host.Submissions[0].Span);
        Assert.Equal(new Sky.WallSpan(Span.Bottom, new(-32768, -32768)), host.Submissions[1].Span);
    }
}
