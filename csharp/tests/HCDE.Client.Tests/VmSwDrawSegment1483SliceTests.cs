using Draw = HCDE.Client.VmSwDrawSegment1483Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Texture = HCDE.Client.VmSwTexture1479Slice;

namespace HCDE.Client.Tests;

public class VmSwDrawSegment1483SliceTests
{
    [Fact]
    public void NonWrappingWallAppliesPeggingWorldPanningAndSkyboxClips()
    {
        var host = new RecordingHost { Skybox = true, MirrorX = true };
        var renderer = new Draw(host);
        var segment = Segment();
        Assert.Equal((7.0, 3.0), Draw.GetNoWrapMidTextureZ(segment.Line, host.Texture, host.ViewZ));
        renderer.RenderWall(segment, 0, 2, new(7, 5));
        var wall = Assert.Single(host.Walls);
        Assert.Equal(new[] { 6.0, 4.0 }, host.Heights);
        Assert.Equal(new short[] { 15, 15 }, wall.CeilingClip.ToArray());
        Assert.Equal(new short[] { 15, 15 }, wall.FloorClip.ToArray());
        Assert.Equal(32768, wall.Alpha);
        Assert.True(wall.Additive);
        Assert.Equal((9, true, true), host.TextureRequest);
        Assert.Equal(new[] { true, true }, host.Mirrors);
    }

    [Fact]
    public void DispatchOrdersFogMiddleAndFloorWallsBeforeMarkingAndUsesOriginalFrontLighting()
    {
        var host = new RecordingHost();
        var renderer = new Draw(host);
        var original = Segment();
        var segment = original with
        {
            Line = original.Line with { WrapMiddle = true },
            FogBoundary = true,
            Front3DFloorWall = true
        };
        renderer.Render(segment, 0, 2, new(null, null));

        Assert.Equal(new[] { "fog", "Middle", "range", "Top", "decals", "marked" }, host.Calls);
        Assert.Equal(segment.CeilingClip, host.Walls[0].CeilingClip);
        Assert.Equal(segment.FloorClip, host.Walls[0].FloorClip);
        Assert.Same(segment.Line.Front, host.Walls[1].LightSector);
        Assert.Equal(128 * 65536 / 255, host.Walls[1].Alpha);
        Assert.Equal(new[] { 9.0, 3.0 }, host.Heights);
    }

    [Fact]
    public void HiddenNonWrappingTextureAndZeroAlphaFloorDoNotReachTheDrawer()
    {
        var host = new RecordingHost { LowerViewSlope = -20 };
        var renderer = new Draw(host);
        var segment = Segment();
        renderer.RenderWall(segment, 0, 2, default);
        renderer.Render3DFloorWall(segment, 0, 2, new(0, false, new object()), 10, 4, host.Texture);
        Assert.Empty(host.Walls);
        Assert.Empty(host.Heights);
    }

    private static Draw.Segment Segment()
    {
        static Plane Height(int z) => new(new(0, 0, 1), -z);
        var front = new Draw.Sector(Height(16), Height(2), 16, 2);
        var back = new Draw.Sector(Height(14), Height(3), 14, 3);
        var line = new Draw.Line(default, new(2, 0, 0), front, back, 9, 2, 4,
            true, false, true, true, true, 0.9, 0.5);
        return new(line, new(0, 2, 1, 1, 0, 1), new short[] { 2, 15 }, new short[] { 18, 20 },
            new object(), false, true, false, false);
    }

    private sealed class RecordingHost : Draw.Host
    {
        public double ViewZ => 1;
        public float UpperViewSlope => -20;
        public float LowerViewSlope { get; init; } = 20;
        public bool Skybox { get; init; }
        public bool MirrorX { get; init; }
        public Draw.WallTexture Texture { get; } = new(new Texture(new Source()), 8, 2, true);
        public (int Id, bool Animate, bool Compatibility) TextureRequest { get; private set; }
        public List<double> Heights { get; } = [];
        public List<bool> Mirrors { get; } = [];
        public List<Draw.WallDraw> Walls { get; } = [];
        public List<string> Calls { get; } = [];
        public Draw.WallTexture GetPalettedTexture(int id, bool animate, bool checkCompatibility)
        {
            TextureRequest = (id, animate, checkCompatibility);
            return Texture;
        }
        public short[] ProjectHeight(Draw.Segment segment, double relativeZ)
        {
            Heights.Add(relativeZ);
            return [(short)(20 - relativeZ), (short)(20 - relativeZ)];
        }
        public short[] ProjectPlane(Draw.Segment segment, Plane plane, bool mirrorX)
        {
            Mirrors.Add(mirrorX);
            return [15, 15];
        }
        public Draw.Sector FakeFlat(Draw.Sector front) => front;
        public object GetFogLight(Draw.Segment segment, Draw.Sector lightSector) => lightSector;
        public object Get3DFloorCoordinates(Draw.Segment segment, Draw.FloorWall floor, Draw.WallTexture texture) => floor.Model;
        public void DrawWall(Draw.WallDraw wall) { Walls.Add(wall); Calls.Add(wall.Tier.ToString()); }
        public void DrawFog(Draw.Segment segment, int start, int end, ReadOnlyMemory<short> ceiling,
            ReadOnlyMemory<short> floor, object light) => Calls.Add("fog");
        public void DrawDecals(Draw.WallDraw wall) => Calls.Add("decals");
        public void MarkDrawn(Draw.Segment segment, int start, int end) => Calls.Add("marked");
        public void Render3DFloorWallRange(Draw.Segment segment, int start, int end, Draw.FloorClip clip,
            Action<Draw.FloorWall, double, double, Draw.WallTexture> draw)
        {
            Calls.Add("range");
            draw(new(128, true, new object()), 10, 4, Texture);
        }
    }

    internal sealed class Source : Texture.Source
    {
        public int TexelWidth => 1;
        public int TexelHeight => 1;
        public double DisplayWidth => 1;
        public double DisplayHeight => 1;
        public bool ShouldUpscale => false;
        public bool Masked => false;
        public Texture.TextureBuffer CreateTextureBuffer(Texture.BufferFlags flags) => new(1, 1, default);
        public ReadOnlyMemory<byte> GetIndexedPixels(Texture.Style style) => default;
        public ReadOnlyMemory<uint> GetBgraBitmap() => default;
        public bool CheckModified(Texture.Style style) => false;
        public byte MapToPalette(uint pixel) => 0;
    }
}
