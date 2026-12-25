using Line = HCDE.Client.VmSwRenderLine1493Slice;
using Setup = HCDE.Client.VmSwWallSetup1495Slice;
using Texcoords = HCDE.Client.VmSwWallTexcoords1485Slice;

namespace HCDE.Client;

/// <summary>Updates software wall and plane clip ranges and draws opaque wall tiers.</summary>
public sealed class VmSwWallTiers1496Slice(VmSwWallTiers1496Slice.Host host, Line.Wall wall,
    Setup.Result setup, VmSwWallTiers1496Slice.Options options)
{
    public enum Pass { Normal, FakeCeiling, FakeFloor, FakeBack }
    public sealed record Clips(short[] Ceiling, short[] Floor);
    public sealed record Plane(short[] Top, short[] Bottom);
    public sealed record Options(Pass Pass, int SkyFlat, short ViewHeight, bool ViewActive,
        bool DrawMirrors, Setup.Special Special, bool FogBoundaries, bool FixedColormap,
        VmSwWallSegment1494Slice.Mapping Mapping);
    public sealed record Draw(Line.Wall Wall, Texcoords.Tier Tier, Texcoords.Texture Texture,
        int Start, int Stop, ReadOnlyMemory<short> Top, ReadOnlyMemory<short> Bottom,
        Texcoords.Coordinates Coordinates);

    public interface Host
    {
        Clips Opaque { get; }
        Clips? Fake { get; }
        Texcoords.Texture? GetPalettedTexture(Texcoords.Tier tier);
        Plane GetRange(Plane plane, int start, int stop);
        void DrawOpaque(Draw draw);
    }

    private Texcoords.Texture? _top;
    private Texcoords.Texture? _middle;
    private Texcoords.Texture? _bottom;
    public Plane? CeilingPlane { get; set; }
    public Plane? FloorPlane { get; set; }

    public void SetTextures()
    {
        _top = _middle = _bottom = null;
        var line = wall.Segment.Line ?? throw new InvalidOperationException("Wall textures require a linedef.");
        if (!line.ReverseSide && options.Special == Setup.Special.Mirror && options.DrawMirrors)
            return;

        if (wall.Back is not { } back)
        {
            if (!line.VisualPortal && options.Special != Setup.Special.Horizon)
                _middle = host.GetPalettedTexture(Texcoords.Tier.Middle);
            return;
        }

        var f = wall.FrontHeights;
        var b = wall.BackHeights;
        if ((f.Ceiling1 > b.Ceiling1 || f.Ceiling2 > b.Ceiling2) && !SharedSky(wall.Front, back))
            _top = host.GetPalettedTexture(Texcoords.Tier.Top);
        if (f.Floor1 < b.Floor1 || f.Floor2 < b.Floor2)
            _bottom = host.GetPalettedTexture(Texcoords.Tier.Bottom);
    }

    public bool IsFogBoundary(Line.Sector front, Line.Sector back)
        => options.FogBoundaries && !options.FixedColormap && front.Colormap.Fade != 0
            && front.Colormap.Fade != back.Colormap.Fade && !SharedSky(front, back);

    public void ClipSegmentTopBottom(int start, int stop)
    {
        var edges = setup.Edges;
        var clip = host.Opaque;
        for (var x = start; x < stop; x++)
        {
            edges.Top[x] = Math.Max(edges.Top[x], clip.Ceiling[x]);
            edges.Bottom[x] = Math.Min(edges.Bottom[x], clip.Floor[x]);
        }
    }

    public void MarkCeilingPlane(int start, int stop)
    {
        if (!setup.MarkCeiling)
            return;

        var plane = CeilingPlane = host.GetRange(CeilingPlane ??
            throw new InvalidOperationException("Ceiling marking requires a plane."), start, stop);
        var clip = host.Opaque;
        var ceiling = options.Pass == Pass.FakeCeiling ? host.Fake?.Ceiling ?? clip.Ceiling : clip.Ceiling;
        for (var x = start; x < stop; x++)
        {
            var top = ceiling[x];
            var bottom = Math.Min(setup.Edges.Top[x], clip.Floor[x]);
            if (top < bottom)
            {
                plane.Top[x] = top;
                plane.Bottom[x] = bottom;
            }
        }
    }

    public void MarkFloorPlane(int start, int stop)
    {
        if (!setup.MarkFloor)
            return;

        var plane = FloorPlane = host.GetRange(FloorPlane ??
            throw new InvalidOperationException("Floor marking requires a plane."), start, stop);
        var clip = host.Opaque;
        var floor = options.Pass == Pass.FakeFloor ? host.Fake?.Floor ?? clip.Floor : clip.Floor;
        for (var x = start; x < stop; x++)
        {
            var top = Math.Max(setup.Edges.Bottom[x], clip.Ceiling[x]);
            var bottom = floor[x];
            if (top < bottom)
            {
                plane.Top[x] = top;
                plane.Bottom[x] = bottom;
            }
        }
    }

    public void Mark3DFloors(int start, int stop)
    {
        if (options.Pass != Pass.FakeBack)
            return;

        var fake = host.Fake ?? throw new InvalidOperationException("Fake-back marking requires clip buffers.");
        var edges = setup.Edges;
        var clip = host.Opaque;
        if (wall.FakeFloor.ClipBottomFront)
            CopyRange(edges.Bottom, fake.Floor, start, stop);
        else
            ClipLower(edges, clip.Ceiling, fake.Floor, start, stop);
        if (wall.FakeFloor.ClipTopFront)
            CopyRange(edges.Top, fake.Ceiling, start, stop);
        else
            ClipUpper(edges, clip.Floor, fake.Ceiling, start, stop);
    }

    public void MarkOpaquePassClip(int start, int stop)
    {
        var clip = host.Opaque;
        if (_middle.HasValue)
        {
            clip.Ceiling.AsSpan(start, stop - start).Fill(options.ViewHeight);
            clip.Floor.AsSpan(start, stop - start).Fill(-1);
            return;
        }

        var edges = setup.Edges;
        if (_top.HasValue)
            ClipUpper(edges, clip.Floor, clip.Ceiling, start, stop);
        else if (setup.MarkCeiling)
            CopyRange(edges.Top, clip.Ceiling, start, stop);

        if (_bottom.HasValue)
            ClipLower(edges, clip.Ceiling, clip.Floor, start, stop);
        else if (setup.MarkFloor)
            CopyRange(edges.Bottom, clip.Floor, start, stop);
    }

    public void RenderTopTexture(int start, int stop)
    {
        if (!options.ViewActive || _middle.HasValue || _top is not { } texture)
            return;
        var map = options.Mapping;
        var coords = Texcoords.ProjectTop(map.View, map.Front, map.Back, map.Side, wall.Coords.Projection, texture);
        host.DrawOpaque(new(wall, Texcoords.Tier.Top, texture, start, stop, setup.Edges.Top, setup.Edges.Upper, coords));
    }

    public void RenderMiddleTexture(int start, int stop)
    {
        if (!options.ViewActive || _middle is not { } texture)
            return;
        var map = options.Mapping;
        var coords = Texcoords.ProjectMid(map.View, map.Front, map.Side, wall.Coords.Projection, texture);
        host.DrawOpaque(new(wall, Texcoords.Tier.Middle, texture, start, stop, setup.Edges.Top, setup.Edges.Bottom, coords));
    }

    public void RenderBottomTexture(int start, int stop)
    {
        if (!options.ViewActive || _middle.HasValue || _bottom is not { } texture)
            return;
        var map = options.Mapping;
        var coords = Texcoords.ProjectBottom(map.View, map.Front, map.Back, map.Side, wall.Coords.Projection, texture);
        host.DrawOpaque(new(wall, Texcoords.Tier.Bottom, texture, start, stop, setup.Edges.Lower, setup.Edges.Bottom, coords));
    }

    private bool SharedSky(Line.Sector front, Line.Sector back)
        => front.Ceiling.Texture == options.SkyFlat && back.Ceiling.Texture == options.SkyFlat;

    private static void ClipUpper(Setup.Edges edges, short[] floor, short[] destination, int start, int stop)
    {
        for (var x = start; x < stop; x++)
            edges.Upper[x] = Math.Max(Math.Min(edges.Upper[x], floor[x]), edges.Top[x]);
        CopyRange(edges.Upper, destination, start, stop);
    }

    private static void ClipLower(Setup.Edges edges, short[] ceiling, short[] destination, int start, int stop)
    {
        for (var x = start; x < stop; x++)
            edges.Lower[x] = Math.Min(Math.Max(edges.Lower[x], ceiling[x]), edges.Bottom[x]);
        CopyRange(edges.Lower, destination, start, stop);
    }

    private static void CopyRange(short[] source, short[] destination, int start, int stop)
        => source.AsSpan(start, stop - start).CopyTo(destination.AsSpan(start, stop - start));
}
