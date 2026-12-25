using System.Numerics;
using HCDE.Gamedata;
using HCDE.Playsim;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;
using Split = HCDE.Client.VmHardwareWallSplit1549Slice;
using Submission = HCDE.Client.VmHardwareWallSubmission1547Slice;
using Texture = HCDE.Client.VmHardwareWallTexture1550Slice;

namespace HCDE.Client;

/// <summary>Builds two-sided middle textures and translucent fog boundaries.</summary>
public sealed class VmHardwareWallMidTexture1551Slice(Submission submission, Split splitter)
{
    private const int ClampX = 1;
    private const int ClampY = 2;

    public readonly record struct Heights(Vector2 Ceiling, Vector2 Floor, float CeilingTextureZ,
        float FloorTextureZ, bool CeilingIsSky);
    public readonly record struct Volume(float Top, float Height);
    public sealed record Opening(Heights Front, Heights Back, bool SameRealSector, bool SameLineSector,
        bool FrontHasHeightTransfer, bool LineFrontCeilingIsSky, bool LineBackCeilingIsSky,
        bool HasUpperTexture, bool HasLowerTexture);
    public sealed record Options(bool DrawFogBoundary, bool LineWrap, bool SideWrap, bool DontPegBottom,
        bool VisualPortal, float BackAlignment, float Skew, float LineAlpha, float? SideAlpha, bool Additive, bool Fullbright);
    public sealed record Material(Texture.Material? Image, Texture.Part Part, float TexelLength, bool ForceWorldPanning,
        Texture.Lightmap? Lightmap, IReadOnlyList<Volume> VisibleAreas);

    public int TextureSplitCount { get; private set; }

    public void DoMidTexture(Render.Wall wall, Submission.Segment segment, VmDynLight1252 lights,
        Opening opening, Options options, Material material, IReadOnlyList<Split.Band> bands)
    {
        bool wrap = options.LineWrap || options.SideWrap;
        Texture.TextureInfo? signedInfo = null;
        float textureTop = 0;
        float textureBottom = 0;
        if (material.Image is Texture.Material texture)
        {
            var info = Texture.GetTexCoordInfo(texture, material.Part, material.ForceWorldPanning);
            signedInfo = info;
            float textureHeight = MathF.Abs(info.Height);
            float rowOffset = info.RowOffset(material.Part.Offset.Y);
            if (options.DontPegBottom)
            {
                textureBottom = MathF.Max(opening.Front.FloorTextureZ, opening.Back.FloorTextureZ + options.BackAlignment) + rowOffset;
                textureTop = textureBottom + textureHeight;
            }
            else
            {
                textureTop = MathF.Min(opening.Front.CeilingTextureZ, opening.Back.CeilingTextureZ + options.BackAlignment) + rowOffset;
                textureBottom = textureTop - textureHeight;
            }
        }

        var (top, bottom) = GetBounds(opening, options, wrap, textureTop, textureBottom);
        if (top.X <= bottom.X && top.Y <= bottom.Y)
            return;

        int clamp = wall.MaterialClamp;
        float xOffset = material.Part.Offset.X;
        bool mirrorY = false;
        if (signedInfo is { } mapped && material.Image is { } image)
        {
            float partScale = MathF.Abs(material.Part.Scale.X);
            float offsetWidth = mapped.WorldPanning
                ? partScale == 1 ? mapped.Width : image.TexelWidth / partScale
                : image.TexelWidth;
            float division = MathF.Abs(xOffset) / offsetWidth;
            float normalized = (division - MathF.Floor(division)) * offsetWidth;
            xOffset = xOffset >= 0 ? normalized : offsetWidth - normalized;
            float textureOffset = mapped.TextureOffset(xOffset);
            int rightTexel = (int)textureOffset + (int)material.TexelLength;
            bool clampX = (textureOffset == 0 && rightTexel <= mapped.Width) || (textureOffset >= 0 && rightTexel == mapped.Width);
            clamp = clampX ? clamp | ClampX : clamp & ~ClampX;
            if (!wrap)
                clamp |= ClampY;
            mirrorY = mapped.Height < 0;
        }

        var projected = Texture.SetWallCoordinates(wall with
        {
            Texture = material.Image?.Texture,
            MaterialClamp = clamp,
            ClampY = wall.ClampY || (clamp & ClampY) != 0,
            NoSlice = wall.NoSlice || mirrorY,
            SkyHack = wall.SkyHack || options.VisualPortal
        }, signedInfo, material.TexelLength, material.Lightmap, top, bottom, textureTop, xOffset, options.Skew);

        if (options.DrawFogBoundary)
        {
            projected = projected with
            {
                Coordinates = projected.Coordinates with { NoSplitUpper = true, NoSplitLower = true }
            };
            submission.PutWall(projected with { Type = Render.Kind.FogBoundary, Texture = null }, segment, lights, true);
        }
        if (projected.Texture is not Render.Texture surfaceTexture || (options.SideAlpha is null && options.LineAlpha == 0))
            return;

        float alpha = options.SideAlpha ?? options.LineAlpha;
        bool translucent = options.Additive || alpha < 1 || surfaceTexture.Translucent;
        projected = projected with
        {
            Type = options.DrawFogBoundary ? Render.Kind.MiddleNoFog : Render.Kind.Middle,
            Alpha = alpha,
            Style = options.Additive ? ActorRenderStyle.FromDehacked(DehackedRenderStyle.Add) : ActorRenderStyle.Translucent,
            NoSplitVertices = projected.NoSplitVertices || opening.SameLineSector
        };
        if (material.VisibleAreas.Count > 0 && !options.DrawFogBoundary && !options.LineWrap && !projected.NoSlice && options.Skew == 0)
            SubmitVisibleAreas(projected, segment, lights, bands, material.VisibleAreas, options.Fullbright, translucent);
        else
            Submit(projected, segment, lights, bands, options.Fullbright, translucent);
    }

    private static (Vector2 Top, Vector2 Bottom) GetBounds(Opening opening, Options options, bool wrap,
        float textureTop, float textureBottom)
    {
        if (opening.SameRealSector && !options.DrawFogBoundary && !wrap && !opening.FrontHasHeightTransfer)
            return (new Vector2(textureTop, textureTop + options.Skew), new Vector2(textureBottom, textureBottom + options.Skew));

        Vector2 frontCeiling = opening.Front.Ceiling;
        Vector2 backCeiling = opening.Back.Ceiling;
        Vector2 top;
        if (!opening.HasUpperTexture)
        {
            bool intraSky = opening.Front.CeilingIsSky && opening.Back.CeilingIsSky && !wrap && options.Skew == 0;
            top = intraSky ? new Vector2(textureTop) : Vector2.Max(backCeiling, frontCeiling);
        }
        else if ((backCeiling.X > frontCeiling.X || backCeiling.Y > frontCeiling.Y) &&
                 (!opening.LineFrontCeilingIsSky || opening.LineBackCeilingIsSky))
        {
            top = backCeiling;
        }
        else
        {
            top = Vector2.Min(backCeiling, frontCeiling);
        }

        Vector2 frontFloor = opening.Front.Floor;
        Vector2 backFloor = opening.Back.Floor;
        Vector2 bottom;
        if (!opening.HasLowerTexture)
            bottom = Vector2.Min(backFloor, frontFloor);
        else if (backFloor.X < frontFloor.X || backFloor.Y < frontFloor.Y)
            bottom = backFloor;
        else
            bottom = Vector2.Max(backFloor, frontFloor);

        if (!options.DrawFogBoundary && !wrap && options.Skew == 0)
        {
            if (textureTop < top.X && textureTop < top.Y)
                top = new Vector2(textureTop);
            if (textureBottom > bottom.X && textureBottom > bottom.Y)
                bottom = new Vector2(textureBottom);
        }
        return (top, bottom);
    }

    private void SubmitVisibleAreas(Render.Wall wall, Submission.Segment segment, VmDynLight1252 lights,
        IReadOnlyList<Split.Band> bands, IReadOnlyList<Volume> areas, bool fullbright, bool translucent)
    {
        var uv = wall.Coordinates.Texture;
        float topV = MathF.Max(uv.UpperLeft.Y, uv.UpperRight.Y);
        float bottomV = MathF.Min(uv.LowerLeft.Y, uv.LowerRight.Y);
        float leftSpan = uv.LowerLeft.Y - uv.UpperLeft.Y;
        float heightPerV = leftSpan == 0 ? 0 : (wall.Bottom.X - wall.Top.X) / leftSpan;
        bool submitted = false;
        foreach (Volume area in areas)
        {
            if (area.Top >= bottomV)
                break;
            float areaBottom = area.Top + area.Height;
            if (areaBottom <= topV)
                continue;
            var split = wall with { };
            var part = uv;
            if (area.Top > topV)
            {
                split = split with { Top = new Vector2(wall.Top.X + heightPerV * (area.Top - uv.UpperLeft.Y)) };
                part = part.WithTopV(area.Top);
            }
            if (areaBottom <= bottomV)
            {
                split = split with { Bottom = new Vector2(wall.Top.X + heightPerV * (areaBottom - uv.UpperLeft.Y)) };
                part = part.WithBottomV(areaBottom);
            }
            split = split with { Coordinates = wall.Coordinates with { Texture = part } };
            Submit(split, segment, lights, bands, fullbright, translucent);
            submitted = true;
        }
        if (submitted)
            TextureSplitCount++;
    }

    private void Submit(Render.Wall wall, Submission.Segment segment, VmDynLight1252 lights,
        IReadOnlyList<Split.Band> bands, bool fullbright, bool translucent)
    {
        if (bands.Count == 0 || fullbright)
            submission.PutWall(wall, segment, lights, translucent);
        else
            splitter.SplitWall(wall, segment, lights, bands, translucent);
    }
}
