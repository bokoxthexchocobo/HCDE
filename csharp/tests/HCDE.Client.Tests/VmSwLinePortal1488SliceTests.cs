using System.Runtime.InteropServices;
using Pass = HCDE.Client.VmSwPortalPass1487Slice;
using Line = HCDE.Client.VmSwLinePortal1488Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Canvas = HCDE.Client.VmSwScene1478Slice.Canvas;

namespace HCDE.Client.Tests;

public class VmSwLinePortal1488SliceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecursionLimitFillsInclusiveRowsInEitherPixelFormat(bool bgra)
    {
        var pixels = Enumerable.Repeat((byte)0xee, 12 * (bgra ? 4 : 1)).ToArray();
        var host = new LineHost { RecursionLimit = 0, Target = new Canvas(pixels, 3, 3, 4, bgra) };
        var pass = new Pass(host);
        var renderer = new Line(pass, host);
        renderer.Render(new(new object(), null, false, -1, 2, new short[] { 0, 1, 0 }, new short[] { 2, 2, 0 }));
        var changed = new[] { 1, 4, 8 };
        for (var index = 0; index < 12; index++)
        {
            if (bgra)
                Assert.Equal(changed.Contains(index) ? 0xff010203u : 0xeeeeeeeeu, MemoryMarshal.Cast<byte, uint>(pixels)[index]);
            else
                Assert.Equal(changed.Contains(index) ? (byte)1 : (byte)0xee, pixels[index]);
        }
        Assert.Equal(0, host.ValidCount);
    }

    [Fact]
    public void LinkedPortalTranslatesCameraAndPathAndRestoresParentState()
    {
        var host = new LineHost
        {
            Viewpoint = new(new(2, 3, 4), 20, 0, 0, 0, 0.5, new object(), 1),
            PathStart = new(0, 3, 4),
            PathEnd = new(4, 3, 4)
        };
        var pass = new Pass(host);
        var renderer = new Line(pass, host);
        host.Pass = pass;
        var original = host.Viewpoint;
        renderer.Render(Portal(mirror: false));

        var entry = Assert.Single(host.Scenes);
        Assert.Equal(new Point(12, 3, 4.5), entry.Position);
        Assert.Equal(new Point(10, 3, 4), entry.PathStart);
        Assert.Equal(new Point(14, 3, 4), entry.PathEnd);
        Assert.Equal(110, entry.Yaw);
        Assert.Equal(VmSwScene1478Slice.MaybeInvisible, entry.Flags);
        Assert.Equal(0u, host.CameraFlags);
        Assert.Equal(original, host.Viewpoint);
        Assert.Equal(new Point(0, 3, 4), host.PathStart);
        Assert.Equal(new Point(4, 3, 4), host.PathEnd);
        Assert.Null(pass.CurrentPortal);
    }

    [Fact]
    public void MirrorRecursesOverDiscoveredChildrenAndUsesParentUniqForItsMaskedPass()
    {
        var host = new LineHost
        {
            Viewpoint = new(new(2, 3, 4), 20, 0, 0, 0, 0.5, new object(), 1),
            Endpoints = (new(5, 0, 0), new(5, 10, 0))
        };
        var pass = new Pass(host);
        host.Pass = pass;
        host.OnOpaque = () =>
        {
            if (host.Scenes.Count == 1)
                pass.AddLinePortal(new object(), new object(), false, 0, 2, [0, 0], [2, 2]);
        };
        var renderer = new Line(pass, host);
        renderer.Render(Portal(mirror: true));

        Assert.Equal(new Point(8, 3, 4), host.Scenes[0].Position);
        Assert.Equal(160, host.Scenes[0].Yaw, 6);
        Assert.Equal(new[] { 1, 1 }, host.Scenes.Select(scene => scene.MirrorFlags));
        Assert.Equal(new[] { 2, 1 }, host.MaskedUniqs);
        Assert.Equal(2, pass.CurrentPortalUniq);
        Assert.Equal(0, pass.MirrorFlags);
        Assert.False(renderer.IsInMirrorRecursively);
        Assert.Equal(new Point(2, 3, 4), host.Viewpoint.Position);
    }

    [Fact]
    public void FailedLinkedPortalRestoresTheCameraVisibilityBit()
    {
        var host = new LineHost
        {
            Viewpoint = new(new(2, 3, 4), 20, 0, 0, 0, 0.5, new object(), 1),
            PathStart = new(0, 3, 4),
            PathEnd = new(4, 3, 4),
            OnOpaque = () => throw new InvalidOperationException("Test portal failure.")
        };
        var pass = new Pass(host);
        host.Pass = pass;
        var saved = host.Viewpoint;
        Assert.Throws<InvalidOperationException>(() => new Line(pass, host).Render(Portal(false)));
        Assert.Equal(VmSwScene1478Slice.MaybeInvisible, Assert.Single(host.Scenes).Flags);
        Assert.Equal(0u, host.CameraFlags);
        Assert.Equal(saved, host.Viewpoint);
    }

    private static Pass.LinePortal Portal(bool mirror) =>
        new(new object(), new object(), mirror, 0, 2, new short[] { 0, 0 }, new short[] { 2, 2 });

    private sealed class LineHost : VmSwPortalPass1487SliceTests.RecordingHost, Line.Host
    {
        public int RecursionLimit { get; init; } = 4;
        public double FocalTangent => 2;
        public bool ShowViewer => false;
        public Canvas Target { get; init; } = new(new byte[12], 3, 3, 4, false);
        public ReadOnlyMemory<uint> BasePalette { get; } = new uint[] { 0, 0xff010203 };
        public byte BlackPaletteIndex => 1;
        public Point PathStart { get; set; }
        public Point PathEnd { get; set; }
        public (Point First, Point Second) Endpoints { get; init; }
        public int ValidCount { get; private set; }
        public uint CameraFlags { get; private set; }
        public Pass? Pass { get; set; }
        public Action? OnOpaque { get; set; }
        public List<(Point Position, Point PathStart, Point PathEnd, double Yaw, uint Flags, int MirrorFlags)> Scenes { get; } = [];
        public List<int> MaskedUniqs { get; } = [];
        public (Point First, Point Second) GetLineEndpoints(object line) => Endpoints;
        public Point TranslateXY(object line, Point point) => point with { X = point.X + 10 };
        public double TranslateZ(object line, double z) => z + 0.5;
        public double TranslateYaw(object line, double yaw) => yaw + 90;
        public bool IsOnBackSide(Point point, object destination) => point.X >= 12;
        public uint GetCameraRenderFlags(object camera) => CameraFlags;
        public void SetCameraRenderFlags(object camera, uint flags) => CameraFlags = flags;
        public void SetViewTrig(double sin, double cos, double tanSin, double tanCos)
        {
            Assert.Equal(2 * sin, tanSin);
            Assert.Equal(2 * cos, tanCos);
        }
        public void IncrementValidCount() => ValidCount++;
        public override void RenderOpaqueScene()
        {
            Scenes.Add((Viewpoint.Position, PathStart, PathEnd, Viewpoint.Yaw, CameraFlags, Pass!.MirrorFlags));
            OnOpaque?.Invoke();
        }
        public override void RenderTranslucent() => MaskedUniqs.Add(Pass!.CurrentPortalUniq);
    }
}
