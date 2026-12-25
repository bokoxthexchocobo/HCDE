using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using LineRenderer = HCDE.Client.VmSwRenderLine1493Slice;
using Projection = HCDE.Client.VmSwWallProjection1486Slice;
using Texcoords = HCDE.Client.VmSwWallTexcoords1485Slice;

namespace HCDE.Client;

/// <summary>Prepares one wall's clipped segments for opaque, translucent and portal passes.</summary>
public sealed class VmSwWallSegment1494Slice(VmSwWallSegment1494Slice.Host host, LineRenderer.Wall wall)
{
    private const double TooClose = 32.0 / 4096;
    private const double PlaneEpsilon = 1.0 / 65536;

    [Flags]
    public enum Silhouette { None = 0, Bottom = 1, Top = 2, Both = Bottom | Top }

    [Flags]
    public enum FloorFlags { RenderSides = 4, AllSides = 0x4000, InvertSides = 0x8000 }

    public sealed record Mapping(Texcoords.View View, Texcoords.Sector Front, Texcoords.Sector Back, Texcoords.Side Side);
    public sealed record Setup(bool Normal, Point ViewPosition, int ViewHeight, int PortalId, int SubsectorDepth,
        bool Enable3DFloors, double MiddleAlpha, bool MarkPortal, Projection.Cull CeilingCull,
        Projection.Cull FloorCull, IReadOnlyList<FloorFlags> FrontFloors, IReadOnlyList<FloorFlags> BackFloors,
        Mapping MiddleMapping);

    public sealed class Segment(LineRenderer.Wall wall, int start, int stop, int portalId, int subsectorDepth)
    {
        public LineRenderer.Wall Wall { get; } = wall;
        public int Start { get; } = start;
        public int Stop { get; } = stop;
        public int PortalId { get; } = portalId;
        public int SubsectorDepth { get; } = subsectorDepth;
        public Silhouette SpriteSilhouette { get; internal set; }
        public short[]? TopClip { get; internal set; }
        public short[]? BottomClip { get; internal set; }
        public short[]? BackupClip { get; internal set; }
        public bool FrontFloorWall { get; internal set; }
        public bool BackFloorWall { get; internal set; }
        public bool FogBoundary { get; internal set; }
        public Texcoords.Coordinates? TranslucentMiddle { get; internal set; }
        public bool NeedsClipLists => FrontFloorWall || BackFloorWall || FogBoundary || TranslucentMiddle.HasValue;
    }

    public interface Host
    {
        ReadOnlyMemory<short> CeilingClip { get; }
        ReadOnlyMemory<short> FloorClip { get; }
        Setup SetWallVariables(LineRenderer.Wall wall);
        void Push(Segment segment);
        void PushTranslucent(Segment segment);
        bool IsFogBoundary(LineRenderer.Sector front, LineRenderer.Sector back);
        Texcoords.Texture? GetPalettedMiddle(LineRenderer.Line line);
        void ClipTopBottom(Segment segment);
        void MarkCeiling(Segment segment);
        void MarkFloor(Segment segment);
        void Mark3DFloors(Segment segment);
        void MarkOpaqueClip(Segment segment);
        void RenderMiddle(Segment segment);
        void RenderTop(Segment segment);
        void RenderBottom(Segment segment);
        void RenderDecals(Segment segment);
        void AddPortal(Segment segment);
    }

    private Setup? _setup;

    public bool RenderWallSegment(int start, int stop)
    {
        var line = wall.Segment.Line ?? throw new InvalidOperationException("A wall segment requires a linedef.");
        var setup = _setup ??= host.SetWallVariables(wall);
        var segment = new Segment(wall, start, stop, setup.PortalId, setup.SubsectorDepth);
        var count = stop - start;
        if (setup.Normal)
            host.Push(segment);

        if (setup.MarkPortal)
        {
            segment.SpriteSilhouette = Silhouette.Both;
        }
        else if (wall.Back is not { } back)
        {
            segment.TopClip = ConstantClip(count, (short)setup.ViewHeight);
            segment.BottomClip = ConstantClip(count, -1);
            segment.SpriteSilhouette = Silhouette.Both;
        }
        else
        {
            var f = wall.FrontHeights;
            var b = wall.BackHeights;
            var position = setup.ViewPosition;
            if (f.Floor1 > b.Floor1 || f.Floor2 > b.Floor2 ||
                back.Floor.Plane.Dot(position) + back.Floor.Plane.D < -PlaneEpsilon)
                segment.SpriteSilhouette |= Silhouette.Bottom;
            if (f.Ceiling1 < b.Ceiling1 || f.Ceiling2 < b.Ceiling2 ||
                back.Ceiling.Plane.Dot(position) + back.Ceiling.Plane.D < -PlaneEpsilon)
                segment.SpriteSilhouette |= Silhouette.Top;

            if (wall.DoorClosed || (b.Ceiling1 <= f.Floor1 && b.Ceiling2 <= f.Floor2))
            {
                segment.BottomClip = ConstantClip(count, -1);
                segment.SpriteSilhouette |= Silhouette.Bottom;
            }
            if (wall.DoorClosed || (b.Floor1 >= f.Ceiling1 && b.Floor2 >= f.Ceiling2))
            {
                segment.TopClip = ConstantClip(count, (short)setup.ViewHeight);
                segment.SpriteSilhouette |= Silhouette.Top;
            }

            var projection = wall.Coords.Projection;
            if (setup.Normal &&
                (setup.CeilingCull != Projection.Cull.OutsideBelow || !line.TopTexture) &&
                (setup.FloorCull != Projection.Cull.OutsideAbove || !line.BottomTexture) &&
                projection.Depth1 >= TooClose && projection.Depth2 >= TooClose)
            {
                if (setup.Enable3DFloors)
                {
                    segment.BackFloorWall = setup.BackFloors.Any(flags => flags.HasFlag(FloorFlags.RenderSides) &&
                        (!flags.HasFlag(FloorFlags.InvertSides) || flags.HasFlag(FloorFlags.AllSides)));
                    segment.FrontFloorWall = setup.FrontFloors.Any(flags => flags.HasFlag(FloorFlags.RenderSides) &&
                        (flags & (FloorFlags.AllSides | FloorFlags.InvertSides)) != 0);
                }

                segment.FogBoundary = host.IsFogBoundary(wall.Front, back);
                if (setup.MiddleAlpha > 0 && line.MiddleTexture && host.GetPalettedMiddle(line) is { } texture)
                {
                    var mapping = setup.MiddleMapping;
                    segment.TranslucentMiddle = Texcoords.ProjectTranslucent(mapping.View, mapping.Front,
                        mapping.Back, mapping.Side, projection, texture);
                    segment.SpriteSilhouette |= Silhouette.Both;
                }
                if (segment.NeedsClipLists)
                {
                    segment.BackupClip = host.CeilingClip.Slice(start, count).ToArray();
                    host.PushTranslucent(segment);
                }
            }
        }

        host.ClipTopBottom(segment);
        host.MarkCeiling(segment);
        host.MarkFloor(segment);
        host.Mark3DFloors(segment);
        if (!setup.Normal)
            return false;

        host.MarkOpaqueClip(segment);
        if (segment.NeedsClipLists || segment.SpriteSilhouette.HasFlag(Silhouette.Top))
            segment.TopClip ??= host.CeilingClip.Slice(start, count).ToArray();
        if (segment.NeedsClipLists || segment.SpriteSilhouette.HasFlag(Silhouette.Bottom))
            segment.BottomClip ??= host.FloorClip.Slice(start, count).ToArray();

        host.RenderMiddle(segment);
        host.RenderTop(segment);
        host.RenderBottom(segment);
        if (setup.MarkPortal)
            host.AddPortal(segment);
        else
            host.RenderDecals(segment);
        return true;
    }

    private static short[] ConstantClip(int count, short value)
    {
        var clip = new short[count];
        Array.Fill(clip, value);
        return clip;
    }
}
