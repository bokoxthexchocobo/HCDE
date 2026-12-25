using System.Numerics;
using HCDE.Playsim;
using Blocks = HCDE.Client.VmHardwareFloorWallBlocks1552Slice;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Dither = HCDE.Client.VmHardwareDither1528Slice;
using Mid = HCDE.Client.VmHardwareWallMidTexture1551Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Portals = HCDE.Client.VmHardwareWallPortal1548Slice;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;
using Split = HCDE.Client.VmHardwareWallSplit1549Slice;
using Submission = HCDE.Client.VmHardwareWallSubmission1547Slice;
using Texture = HCDE.Client.VmHardwareWallTexture1550Slice;

namespace HCDE.Client;

/// <summary>Dispatches wall segment geometry to sky, portal, texture, and floor block renderers.</summary>
public sealed class VmHardwareWallSegment1553Slice(Texture textures, Mid middle, Blocks blocks, Portals portals,
    VmHardwareWallSegment1553Slice.Host host)
{
    public enum Skew { Default, FrontCeiling, BackCeiling, FrontFloor, BackFloor }
    public enum Alignment { Absolute, Floor, Ceiling }

    public sealed record Vertex(Point Position, bool Dirty = false);
    public sealed record Sector(int Id, Portals.HorizonSector Planes, int LightLevel, bool HasHeightTransfer, bool Skybox,
        IReadOnlyList<Split.Band> Lights, IReadOnlyList<Blocks.Floor> Floors);
    public sealed record Part(int TextureId, Texture.Part Coordinates, Skew Skew = Skew.Default);
    public sealed record Side(int Index, bool First, bool Polyobject, float TexelLength, Part Upper, Part Middle, Part Lower,
        bool Wrap, float? Alpha, IReadOnlyList<Texture.Lightmap?>? Lightmaps, bool HasDecals);
    public sealed record Line(Vertex Start, Vertex End, object Source, bool TwoSided, bool MidTexture3D, bool FullHeight,
        bool DontPegTop, bool DontPegBottom, bool Wrap, bool Additive, float Alpha, bool Horizon, bool Mirror,
        bool VisualPortal, bool TransferredPortal, Alignment PortalAlignment, Portals.LinePortal? Portal);
    public sealed record Segment(Line Line, Side Side, Vertex Start, Vertex End, Sector ActualFront, Sector? ActualBack,
        Sector? PortalDestination, Sector? SectionSector, int? SectionIndex, int PortalGroup, bool HasValidPartner,
        IReadOnlyList<Texture.Lightmap?>? OppositeLightmaps, Dither.Side? DitherSide = null);

    public interface Host
    {
        int SkyFlat { get; }
        int LightLevelOffset { get; }
        bool Seamless { get; }
        bool Fullbright { get; }
        bool HasFadeTable { get; }
        bool ForceWorldPanning { get; }
        bool MaskedMidTextureCompatibility { get; }
        bool MirrorsEnabled { get; }
        bool DisableMirrors { get; }
        Sector GetRealSector(int id);
        Texture.Material? FindTexture(int id, bool resolveReplacement);
        Texture.Material? FindRawTexture(Texture.Material replacement);
        IReadOnlyList<Mid.Volume> GetVisibleAreas(Texture.Material texture);
        (int Level, int Relative) GetSideLighting(Side side, Render.Tier tier, bool foggy, int level);
        (Vector4 Top, Vector4 Bottom)? GetGlow(Sector sector);
        Skew GetDefaultSkew(Render.Tier tier);
        void RecalculateVertexHeights(Vertex vertex);
        void SkyNormal(Render.Wall wall, Sector front);
        void SkyTop(Render.Wall wall, Segment segment, Sector front, Sector back);
        void SkyBottom(Render.Wall wall, Segment segment, Sector front, Sector back);
        void SkyLine(Render.Wall wall, Sector front, Line line);
        bool CheckFog(Sector front, Sector? back);
        void AddMissingTexture(Segment segment, Render.Tier tier, float height);
    }

    public void Process(Segment segment, Sector front, Sector? back, VmDynLight1252 lightData)
    {
        Side side = segment.Side;
        Line line = segment.Line;
        bool polyTwoSided = side.Polyobject && segment.ActualBack is not null;
        Sector segmentFront = polyTwoSided ? segment.ActualFront : front;
        Sector? segmentBack = polyTwoSided ? segment.ActualBack : back;
        Sector realFront = polyTwoSided ? segmentFront : host.GetRealSector(front.Id);
        Sector? realBack = polyTwoSided ? segmentBack : back is null ? null : host.GetRealSector(back.Id);
        float floorReference = (float)realFront.Planes.Floor.TextureHeight;
        float ceilingReference = (float)realFront.Planes.Ceiling.TextureHeight;

        Vertex first = side.First ? line.Start : line.End;
        Vertex second = side.First ? line.End : line.Start;
        float left = 0;
        float right = 1;
        if (side.Polyobject)
        {
            float dx = (float)second.Position.X - (float)first.Position.X;
            float dy = (float)second.Position.Y - (float)first.Position.Y;
            if (MathF.Abs(dx) > MathF.Abs(dy))
            {
                left = ((float)segment.Start.Position.X - (float)first.Position.X) / dx;
                right = ((float)segment.End.Position.X - (float)first.Position.X) / dx;
            }
            else
            {
                left = ((float)segment.Start.Position.Y - (float)first.Position.Y) / dy;
                right = ((float)segment.End.Position.Y - (float)first.Position.Y) / dy;
            }
            (first, second) = (segment.Start, segment.End);
        }
        else if (host.Seamless)
        {
            if (first.Dirty)
                host.RecalculateVertexHeights(first);
            if (second.Dirty)
                host.RecalculateVertexHeights(second);
        }

        Point start = first.Position;
        Point end = second.Position;
        Vector2 frontTop = Heights(segmentFront.Planes.Ceiling.Surface.Equation, start, end);
        Vector2 frontBottom = Heights(segmentFront.Planes.Floor.Surface.Equation, start, end);
        Vector2 direction = new((float)end.X - (float)start.X, (float)end.Y - (float)start.Y);
        Vector3 normal = direction == Vector2.Zero ? Vector3.Zero : Vector3.Normalize(new Vector3(direction.Y, 0, -direction.X));
        var glow = host.GetGlow(front);
        var wall = new Render.Wall
        {
            Front = new Render.Surface(front.Planes.Ceiling.Surface.Equation, front.Planes.Floor.Surface.Equation),
            Back = back is null ? null : new Render.Surface(back.Planes.Ceiling.Surface.Equation, back.Planes.Floor.Surface.Equation),
            Start = start, End = end, Top = frontTop, Bottom = frontBottom, Normal = normal,
            Coordinates = new Split.Coordinates(left, right, default, default),
            Side = segment.DitherSide, HasAttachedDecals = side.HasDecals, Map = front.Planes.Map,
            Glow = glow.HasValue, TopGlow = glow?.Top ?? default, BottomGlow = glow?.Bottom ?? default
        };
        var source = new Submission.Segment(side.Index, side.Polyobject, segment.SectionIndex, segment.PortalGroup,
            ToVector(line.Start.Position), ToVector(line.End.Position));
        if (line.Horizon)
        {
            host.SkyNormal(wall, front);
            portals.DoHorizon(wall, front.Planes);
            return;
        }

        bool isPortal = line.VisualPortal && side.First;
        int originalLight = Math.Clamp(front.LightLevel, 0, 255);
        bool foggy = (wall.Map.Fade & 0xffffff) != 0 || host.HasFadeTable;
        var textureSide = new Texture.Side(side.TexelLength, side.Upper.Coordinates, side.Middle.Coordinates,
            side.Lower.Coordinates, host.ForceWorldPanning, side.Lightmaps);
        var textureScene = new Texture.Scene(front.Skybox, host.Fullbright, host.MirrorsEnabled, host.DisableMirrors,
            line.Mirror ? line.Source : null, front.Lights, segment.SectionSector?.Lights);

        if (back is null || (!(line.TwoSided || line.MidTexture3D) && !isPortal))
        {
            host.SkyNormal(wall, front);
            if (isPortal)
                SubmitPortal(wall, line);
            else if (line.TransferredPortal)
                host.SkyLine(wall, front, line);
            else
            {
                var lit = Lit(wall, side, Render.Tier.Middle, foggy, originalLight);
                if (host.FindTexture(side.Middle.TextureId, true) is not { } material)
                    return;
                float skew = GetSkew(side.Middle, Render.Tier.Middle, frontTop, frontBottom, default, default, true);
                textures.DoTexture(lit, source, lightData,
                    Render.Kind.SingleSided, material, textureSide,
                    new Texture.Surface(frontTop, frontBottom, ceilingReference, floorReference, line.DontPegBottom, 0, skew), textureScene);
            }
            return;
        }

        if (segmentBack is null || realBack is null)
            throw new InvalidOperationException("A two-sided wall requires back-sector geometry.");

        Vector2 backTop = Heights(segmentBack.Planes.Ceiling.Surface.Equation, start, end);
        Vector2 backBottom = Heights(segmentBack.Planes.Floor.Surface.Equation, start, end);
        if (isPortal && segment.ActualBack is null)
        {
            host.SkyNormal(wall, front);
            if (line.PortalAlignment is Alignment.Floor or Alignment.Ceiling)
                return;
        }
        else
        {
            host.SkyTop(wall, segment, front, back);
            host.SkyBottom(wall, segment, front, back);
        }

        bool frontSkyTop = IsSky(front.Planes.Ceiling);
        bool backSkyTop = IsSky(back.Planes.Ceiling);
        bool frontSkyBottom = IsSky(front.Planes.Floor);
        bool backSkyBottom = IsSky(back.Planes.Floor);
        float backCeilingReference = (float)realBack.Planes.Ceiling.TextureHeight;
        float backFloorReference = (float)realBack.Planes.Floor.TextureHeight;
        if (!frontSkyTop || !backSkyTop)
        {
            Vector2 upperBottom = backTop;
            if ((!frontSkyBottom || !backSkyBottom) && Above(frontBottom, backTop) && !line.FullHeight)
                upperBottom = frontBottom;
            if (HigherOnEitherEnd(frontTop, upperBottom))
            {
                var lit = Lit(wall, side, Render.Tier.Top, foggy, originalLight);
                var material = host.FindTexture(side.Upper.TextureId, true);
                float skew = 0;
                if (material is not null)
                    skew = GetSkew(side.Upper, Render.Tier.Top, frontTop, frontBottom, backTop, backBottom);
                else if (!side.Polyobject)
                {
                    if ((Sloped(front.Planes.Ceiling) || Sloped(back.Planes.Ceiling)) && !frontSkyTop && !backSkyTop)
                        material = host.FindTexture(front.Planes.Ceiling.Surface.Flat, true);
                    else if (segment.HasValidPartner)
                        host.AddMissingTexture(segment, Render.Tier.Top, upperBottom.X);
                }
                if (material is not null)
                    textures.DoTexture(lit, source, lightData, Render.Kind.Top, material, textureSide,
                        new Texture.Surface(frontTop, upperBottom, ceilingReference, backCeilingReference, !line.DontPegTop, 0, skew), textureScene);
            }
        }

        bool fogBoundary = !host.Fullbright && host.CheckFog(front, isPortal ? segment.PortalDestination : back);
        var midTexture = host.FindTexture(side.Middle.TextureId, true);
        if (midTexture is not null && host.MaskedMidTextureCompatibility)
            midTexture = host.FindRawTexture(midTexture) ?? midTexture;
        var midWall = Lit(wall, side, Render.Tier.Middle, foggy, originalLight);
        float midSkew = GetSkew(side.Middle, Render.Tier.Middle, frontTop, frontBottom, backTop, backBottom);
        if (isPortal)
        {
            SubmitPortal(midWall with { Top = backTop, Bottom = backBottom }, line);
            if (midTexture is not null && segment.ActualBack is not null)
                SubmitMid();
        }
        else
        {
            if (midTexture is not null || fogBoundary)
                SubmitMid();
            if (back.Floors.Count != 0 || front.Floors.Count != 0)
            {
                var lit = Lit(wall, side, Render.Tier.Top, foggy, originalLight);
                var floorSide = new Blocks.Side(new Blocks.Part(host.FindTexture(side.Upper.TextureId, true), side.Upper.Coordinates),
                    new Blocks.Part(host.FindTexture(side.Lower.TextureId, true), side.Lower.Coordinates),
                    side.Middle.Coordinates, side.TexelLength, host.ForceWorldPanning, side.First,
                    side.First ? side.Lightmaps : segment.OppositeLightmaps, side.First ? segment.OppositeLightmaps : side.Lightmaps);
                var context = new Blocks.WallContext(lit, source, start, end, floorSide, lightData, front.Lights, segment.SectionSector?.Lights);
                blocks.DoFFloorBlocks(context, front.Floors, back.Floors, new Blocks.Bounds(frontTop, frontBottom), new Blocks.Bounds(backTop, backBottom));
            }
        }

        Vector2 lowerTop = Above(backBottom, frontTop) && !line.FullHeight ? frontTop : backBottom;
        if (HigherOnEitherEnd(lowerTop, frontBottom))
        {
            var lit = Lit(wall, side, Render.Tier.Bottom, foggy, originalLight);
            var material = host.FindTexture(side.Lower.TextureId, true);
            float skew = 0;
            float offset = floorReference - ceilingReference;
            if (material is not null)
            {
                skew = GetSkew(side.Lower, Render.Tier.Bottom, frontTop, frontBottom, backTop, backBottom);
                if (frontSkyTop && backSkyTop)
                    offset = floorReference - backCeilingReference;
            }
            else if (!side.Polyobject)
            {
                if ((Sloped(front.Planes.Floor) || Sloped(back.Planes.Floor)) && !frontSkyBottom && !backSkyBottom)
                    material = host.FindTexture(front.Planes.Floor.Surface.Flat, true);
                else if (!backSkyBottom && segment.HasValidPartner)
                    host.AddMissingTexture(segment, Render.Tier.Bottom, lowerTop.X);
            }
            if (material is not null)
                textures.DoTexture(lit, source, lightData, Render.Kind.Bottom, material, textureSide,
                    new Texture.Surface(lowerTop, frontBottom, backFloorReference, floorReference, line.DontPegBottom, offset, skew), textureScene);
        }

        void SubmitMid()
        {
            var opening = new Mid.Opening(
                new Mid.Heights(frontTop, frontBottom, ceilingReference, floorReference, frontSkyTop),
                new Mid.Heights(backTop, backBottom, backCeilingReference, backFloorReference, backSkyTop),
                realFront.Id == realBack!.Id, segment.ActualFront.Id == segment.ActualBack?.Id, realFront.HasHeightTransfer,
                IsSky(segment.ActualFront.Planes.Ceiling), segment.ActualBack is { } actualBack && IsSky(actualBack.Planes.Ceiling),
                host.FindTexture(side.Upper.TextureId, true) is not null, host.FindTexture(side.Lower.TextureId, true) is not null);
            var options = new Mid.Options(fogBoundary, line.Wrap, side.Wrap, line.DontPegBottom, line.VisualPortal,
                0, midSkew, line.Alpha, side.Alpha, line.Additive, host.Fullbright);
            var material = new Mid.Material(midTexture, side.Middle.Coordinates, side.TexelLength, host.ForceWorldPanning,
                null, midTexture is null ? [] : host.GetVisibleAreas(midTexture));
            middle.DoMidTexture(midWall, source, lightData, opening, options, material, front.Lights);
        }
    }

    public static int CalcRelLight(int lightLevel, int originalLightLevel, int relative) =>
        originalLightLevel >= 253 ? 0 : lightLevel - relative > 256 ? 256 - lightLevel + relative : relative;

    private Render.Wall Lit(Render.Wall wall, Side side, Render.Tier tier, bool foggy, int originalLight)
    {
        var (light, relative) = host.GetSideLighting(side, tier, foggy, originalLight);
        light = VmHwFlat1471Slice.RescaleLightLevel(light, host.LightLevelOffset);
        return wall with { LightLevel = light, RelativeLight = CalcRelLight(light, originalLight, relative) };
    }

    private void SubmitPortal(Render.Wall wall, Line line) =>
        portals.PutPortal(wall, Portals.Kind.LineToLine, new Portals.Source(LinePortal: line.Portal));

    private float GetSkew(Part part, Render.Tier tier, Vector2 frontTop, Vector2 frontBottom,
        Vector2 backTop, Vector2 backBottom, bool oneSided = false)
    {
        Skew mode = part.Skew == Skew.Default ? host.GetDefaultSkew(tier) : part.Skew;
        return mode switch
        {
            Skew.FrontCeiling => frontTop.Y - frontTop.X,
            Skew.FrontFloor => frontBottom.Y - frontBottom.X,
            Skew.BackCeiling when !oneSided => backTop.Y - backTop.X,
            Skew.BackFloor when !oneSided => backBottom.Y - backBottom.X,
            _ => 0
        };
    }

    private bool IsSky(Portals.HorizonSurface surface) => surface.Surface.Flat == host.SkyFlat;
    private static bool Sloped(Portals.HorizonSurface surface) => surface.Surface.Equation.Normal is { X: not 0 } or { Y: not 0 };
    private static Vector2 Heights(Plane plane, Point start, Point end) =>
        new((float)plane.HeightAt(start), (float)plane.HeightAt(end));
    private static Vector2 ToVector(Point point) => new((float)point.X, (float)point.Y);
    private static bool Above(Vector2 a, Vector2 b) => a.X > b.X && a.Y > b.Y;
    private static bool HigherOnEitherEnd(Vector2 a, Vector2 b) => a.X > b.X || a.Y > b.Y;
}
