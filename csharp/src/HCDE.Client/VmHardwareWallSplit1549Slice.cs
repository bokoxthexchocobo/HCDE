using System.Numerics;
using HCDE.Playsim;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using LightBand = HCDE.Client.VmHardwareSpriteRender1539Slice.LightBand;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Quad = HCDE.Client.VmHardwareDrawList1529Slice.Quad;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;
using Submission = HCDE.Client.VmHardwareWallSubmission1547Slice;

namespace HCDE.Client;

/// <summary>Splits a wall where 3D-floor light bands meet its edges.</summary>
public sealed class VmHardwareWallSplit1549Slice(Submission submission, bool hasClipPlanes, int lightLevelOffset)
{
    public readonly record struct Coordinates(float LeftFraction, float RightFraction, Quad Texture, Quad Lightmap,
        bool NoSplitUpper = false, bool NoSplitLower = false);
    public readonly record struct Band(LightBand Light, bool UsesSideSectorLevel);

    public void Put3DWall(Render.Wall wall, Submission.Segment segment, VmDynLight1252 data, Band band, bool translucent)
    {
        LightBand light = band.Light;
        var level = band.UsesSideSectorLevel
            ? wall.LightLevel
            : VmHwFlat1471Slice.RescaleLightLevel(light.Light.Level, lightLevelOffset);
        Colormap map = light.Light.Map;
        if (!light.HasCaster || !light.Light.FadeWalls || map.Fade == 0)
            map = map with { Fade = wall.Map.Fade, FogDensity = wall.Map.FogDensity };
        submission.PutWall(wall with { Map = map, LightLevel = level }, segment, data, translucent);
    }

    public void SplitWall(Render.Wall wall, Submission.Segment segment, VmDynLight1252 data,
        IReadOnlyList<Band> bands, bool translucent)
    {
        if (wall.Start.X == wall.End.X && wall.Start.Y == wall.End.Y)
            return;
        if (bands.Count == 0)
            throw new ArgumentException("Wall splitting requires at least one light band.", nameof(bands));

        Render.Wall remainder = wall;
        for (int index = 0; index + 1 < bands.Count; index++)
        {
            var plane = bands[index + 1].Light.Plane;
            Vector2 boundary = new((float)plane.HeightAt(remainder.Start), (float)plane.HeightAt(remainder.End));
            Vector2 top = remainder.Top;
            Vector2 bottom = remainder.Bottom;
            if (boundary.X >= top.X && boundary.Y >= top.Y)
                continue;

            if (Crosses(boundary, top) || Crosses(boundary, bottom))
            {
                if (hasClipPlanes)
                {
                    var clipped = remainder with { Lights = bands.Select(band => band.Light).ToArray() };
                    submission.PutWall(clipped, segment, data, translucent);
                    return;
                }
                if (SplitWallComplex(remainder, segment, data, bands, translucent, ref boundary))
                    return;
            }

            if (boundary.X <= bottom.X && boundary.Y <= bottom.Y)
            {
                Put3DWall(remainder, segment, data, bands[index], translucent);
                return;
            }

            if (boundary.X <= top.X && boundary.Y <= top.Y && boundary != top)
            {
                Coordinates coordinates = remainder.Coordinates;
                Vector2 textureV = InterpolateEdgeV(coordinates.Texture, top, bottom, boundary);
                Vector2 lightV = InterpolateEdgeV(coordinates.Lightmap, top, bottom, boundary);
                var upper = remainder with
                {
                    Bottom = boundary,
                    Coordinates = coordinates with
                    {
                        NoSplitLower = true,
                        Texture = WithBottomV(coordinates.Texture, textureV),
                        Lightmap = WithBottomV(coordinates.Lightmap, lightV)
                    }
                };
                remainder = remainder with
                {
                    Top = boundary,
                    Coordinates = coordinates with
                    {
                        NoSplitUpper = true,
                        Texture = WithTopV(coordinates.Texture, textureV),
                        Lightmap = WithTopV(coordinates.Lightmap, lightV)
                    }
                };
                Put3DWall(upper, segment, data, bands[index], translucent);
            }
            if (remainder.Top == remainder.Bottom)
                return;
        }
        Put3DWall(remainder, segment, data, bands[^1], translucent);
    }

    private bool SplitWallComplex(Render.Wall wall, Submission.Segment segment, VmDynLight1252 data,
        IReadOnlyList<Band> bands, bool translucent, ref Vector2 boundary)
    {
        return SplitCrossing(wall.Top, ref boundary) || SplitCrossing(wall.Bottom, ref boundary);

        bool SplitCrossing(Vector2 edge, ref Vector2 heights)
        {
            if (!Crosses(heights, edge))
                return false;
            float deltaX = (float)wall.End.X - (float)wall.Start.X;
            float deltaY = (float)wall.End.Y - (float)wall.Start.Y;
            float length = MathF.Max(MathF.Abs(deltaX), MathF.Abs(deltaY));
            float coefficient = (edge.X - heights.X) / ((heights.Y - heights.X) - (edge.Y - edge.X));
            float distance = coefficient * length;
            if (distance < 0.1f)
            {
                heights.X = edge.X;
                return false;
            }
            if (distance > length - 0.1f)
            {
                heights.Y = edge.Y;
                return false;
            }

            Point point = new((float)wall.Start.X + coefficient * deltaX, (float)wall.Start.Y + coefficient * deltaY, 0);
            float top = Lerp(wall.Top.X, wall.Top.Y, coefficient);
            float bottom = Lerp(wall.Bottom.X, wall.Bottom.Y, coefficient);
            Coordinates coordinates = wall.Coordinates;
            float fraction = Lerp(coordinates.LeftFraction, coordinates.RightFraction, coefficient);
            var (textureLeft, textureRight) = SplitQuad(coordinates.Texture, coefficient);
            var (lightLeft, lightRight) = SplitQuad(coordinates.Lightmap, coefficient);
            SplitWall(wall with
            {
                End = point, Top = new Vector2(wall.Top.X, top), Bottom = new Vector2(wall.Bottom.X, bottom),
                Coordinates = coordinates with { RightFraction = fraction, Texture = textureLeft, Lightmap = lightLeft }
            }, segment, data, bands, translucent);
            SplitWall(wall with
            {
                Start = point, Top = new Vector2(top, wall.Top.Y), Bottom = new Vector2(bottom, wall.Bottom.Y),
                Coordinates = coordinates with { LeftFraction = fraction, Texture = textureRight, Lightmap = lightRight }
            }, segment, data, bands, translucent);
            return true;
        }
    }

    private static bool Crosses(Vector2 boundary, Vector2 edge) =>
        (boundary.X < edge.X && boundary.Y > edge.Y) || (boundary.X > edge.X && boundary.Y < edge.Y);

    private static float Lerp(float first, float second, float fraction) => first + fraction * (second - first);

    private static (Quad Left, Quad Right) SplitQuad(Quad quad, float fraction)
    {
        Vector2 upper = quad.UpperLeft + fraction * (quad.UpperRight - quad.UpperLeft);
        Vector2 lower = quad.LowerLeft + fraction * (quad.LowerRight - quad.LowerLeft);
        return (quad with { UpperRight = upper, LowerRight = lower }, quad with { UpperLeft = upper, LowerLeft = lower });
    }

    private static Vector2 InterpolateEdgeV(Quad quad, Vector2 top, Vector2 bottom, Vector2 boundary) =>
        new(EdgeV(quad.UpperLeft.Y, quad.LowerLeft.Y, top.X, bottom.X, boundary.X),
            EdgeV(quad.UpperRight.Y, quad.LowerRight.Y, top.Y, bottom.Y, boundary.Y));

    private static float EdgeV(float upper, float lower, float top, float bottom, float boundary) =>
        top == bottom ? upper : upper + (boundary - top) * (lower - upper) / (bottom - top);

    private static Quad WithTopV(Quad quad, Vector2 values) =>
        quad with { UpperLeft = new(quad.UpperLeft.X, values.X), UpperRight = new(quad.UpperRight.X, values.Y) };

    private static Quad WithBottomV(Quad quad, Vector2 values) =>
        quad with { LowerLeft = new(quad.LowerLeft.X, values.X), LowerRight = new(quad.LowerRight.X, values.Y) };
}
