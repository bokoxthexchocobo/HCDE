using Texture = HCDE.Client.VmSwTexture1479Slice;
using Style = HCDE.Client.VmSwSpriteStyle1481Slice;

namespace HCDE.Client;

/// <summary>Projects masked sprites and emits clipped software column draws.</summary>
public sealed class VmSwMaskedSprite1482Slice(VmSwMaskedSprite1482Slice.Host host, Style style)
{
    private const int FracUnit = 1 << 16;
    private const int BgraUnit = 1 << 30;
    private const double TexelUnit = 4294967296.0;

    public readonly record struct Wall(int X1, int X2, float Depth1, float Depth2, float U1, float U2);
    public sealed record WallLight(Func<int, float> PositionAt, float Step, int Level, bool Foggy, bool IsSpriteLight);
    public sealed record Image(Texture Texture, int LogicalHeight, bool Mipmapped);
    public sealed record Column(int X, int Y, int Count, int TextureHeight, int FractionX,
        uint FractionY, uint StepY, ReadOnlyMemory<byte> Indexed, ReadOnlyMemory<uint> Bgra,
        ReadOnlyMemory<uint> NextBgra, Style.Drawer Drawer);

    public interface Host
    {
        int Width { get; }
        int Height { get; }
        int CurrentUpdate { get; }
        float CenterY { get; }
        float InverseZScale { get; }
        double ViewZ { get; }
        bool Bgra { get; }
        bool HasFixedLight { get; }
        bool HasFixedColormap { get; }
        bool Mipmaps { get; }
        bool MagnificationFilter { get; }
        bool MinificationFilter { get; }
        double LodBias { get; }
        void SetColumnLight(float position, int level, bool foggy);
        void DrawColumn(Column column);
    }

    public void DrawMasked(double topZ, double scale, bool flipX, bool flipY, Wall wall, int clipX1, int clipX2,
        WallLight light, Image image, ReadOnlySpan<short> ceilingClip, ReadOnlySpan<short> floorClip, Style.Style renderStyle)
    {
        var calculateLighting = !host.HasFixedLight && !host.HasFixedColormap && !light.IsSpriteLight;
        var w = 1f / wall.Depth1;
        var wStep = (1f / wall.Depth2 - w) / (wall.X2 - wall.X1);
        var u = (flipX ? 1f - wall.U1 : wall.U1) / wall.Depth1;
        var uStep = ((flipX ? 1f - wall.U2 : wall.U2) / wall.Depth2 - u) / (wall.X2 - wall.X1);
        var inverseScale = (float)(1.0 / scale);
        if (flipY)
            inverseScale = -inverseScale;
        var vStep = inverseScale / wall.Depth1 / (host.InverseZScale / wall.Depth1);
        var start = Math.Max(wall.X1, clipX1);
        var end = Math.Min(wall.X2, clipX2);
        if (start >= end)
            return;

        var centerY = host.CenterY;
        topZ -= host.ViewZ;
        if (flipY)
            topZ -= image.LogicalHeight * scale;

        var lightPosition = light.PositionAt(start);
        if (start > wall.X1)
        {
            var dx = start - wall.X1;
            u += uStep * dx;
            w += wStep * dx;
            lightPosition += light.Step * dx;
        }

        var bgra = host.Bgra && !style.NeedsPalettedInput;
        for (var x = start; x < end; x++)
        {
            if (calculateLighting)
                host.SetColumnLight(lightPosition, light.Level, light.Foggy);

            var reciprocal = 1f / w;
            var y = (float)(centerY - topZ * w * host.InverseZScale);
            var coordinate = u * reciprocal;
            var scaleU = uStep * reciprocal;
            var scaleV = vStep * reciprocal;
            DrawMaskedColumn(x, y, ceilingClip[x], floorClip[x], Texel(coordinate - MathF.Floor(coordinate)),
                Texel(scaleU), Texel(scaleV), scaleV, flipY, image, bgra, renderStyle);
            u += uStep;
            w += wStep;
            lightPosition += light.Step;
        }
    }

    public void DrawMasked2D(double x0, double x1, double y0, double y1, Image image, Style.Style renderStyle)
    {
        var startX = Math.Max((int)x0, 0);
        var endX = Math.Min((int)x1, host.Width);
        var startY = Math.Max((int)y0, 0);
        var endY = Math.Min((int)y1, host.Height);
        if (startX >= endX || startY >= endY)
            return;

        var uStep = (float)(1.0 / (x1 - x0));
        var vStep = (float)(1.0 / (y1 - y0));
        var u = (float)(uStep * (startX + 0.5f - x0));
        var texelStepX = Texel(uStep);
        var texelStepY = Texel(vStep);
        var bgra = host.Bgra && !style.NeedsPalettedInput;
        vStep *= image.Texture.Height;

        for (var x = startX; x < endX; x++)
        {
            DrawMaskedColumn(x, startY, startY, endY, Texel(u - MathF.Floor(u)), texelStepX, texelStepY,
                vStep, false, image, bgra, renderStyle);
            u += uStep;
        }
    }

    private void DrawMaskedColumn(int x, float y, int clipTop, int clipBottom, uint texelX, uint stepX, uint stepY,
        float scaleV, bool flipY, Image image, bool bgra, Style.Style renderStyle)
    {
        var texture = image.Texture;
        var width = texture.Width;
        var height = texture.Height;
        var baseColumn = (int)(((texelX >> 16) * (uint)width) >> 16);
        var input = bgra ? Texture.Style.Bgra : (renderStyle.Flags & Style.Flags.RedIsAlpha) != 0
            ? Texture.Style.Luminance : Texture.Style.Paletted;
        var frame = texture.UpdatePixels(input, host.CurrentUpdate);
        var spans = frame.Columns[baseColumn];

        var sampleHeight = height;
        var fractionX = 0;
        ReadOnlyMemory<byte> indexed = default;
        ReadOnlyMemory<uint> pixels = default;
        ReadOnlyMemory<uint> nextPixels = default;
        var increment = bgra ? 0 : Fixed(scaleV);
        uint storedStep = unchecked((uint)increment);

        if (bgra)
        {
            var magnitude = Math.Max(Math.Abs(unchecked((int)stepX) / TexelUnit),
                Math.Abs(unchecked((int)stepY) / TexelUnit));
            var lod = Math.Max(Math.Log2(magnitude) + host.LodBias, -1000);
            var magnifying = lod < 0;
            var mipWidth = width;
            var offset = 0;
            if (host.Mipmaps && image.Mipmapped)
            {
                for (var level = (int)lod; level > 0 && mipWidth > 1 && sampleHeight > 1; level--)
                {
                    offset += mipWidth * sampleHeight;
                    mipWidth >>= 1;
                    sampleHeight >>= 1;
                }
            }

            var nearest = magnifying ? !host.MagnificationFilter : !host.MinificationFilter;
            var fixedX = (int)((texelX >> 16) * (uint)mipWidth) - (nearest ? 0 : FracUnit / 2);
            fixedX = Math.Clamp(fixedX, 0, (mipWidth << 16) - 1);
            var first = fixedX >> 16;
            pixels = frame.Bgra.Slice(offset + first * sampleHeight, sampleHeight);
            if (!nearest)
            {
                var second = Math.Min(first + 1, mipWidth - 1);
                nextPixels = frame.Bgra.Slice(offset + second * sampleHeight, sampleHeight);
                fractionX = (fixedX >> 12) & 15;
            }
            storedStep = unchecked((uint)(long)(scaleV / height * BgraUnit));
        }
        else
            indexed = frame.Indexed.Slice(baseColumn * height, height);

        foreach (var span in spans)
        {
            if (span.Length == 0)
                break;
            var top = HalfUp(y + span.TopOffset / scaleV);
            var bottom = HalfUp(y + (span.TopOffset + span.Length) / scaleV);
            if (flipY)
                (top, bottom) = (bottom, top);
            top = Math.Max(top, clipTop);
            bottom = Math.Min(bottom, clipBottom);
            if (bgra ? top > bottom : top >= bottom)
                continue;

            var count = bottom - top;
            var v = (top + 0.5f - y) * scaleV;
            uint fractionY;
            if (bgra)
                fractionY = unchecked((uint)(long)((double)(v / height) * BgraUnit));
            else
            {
                var maxFraction = ((span.TopOffset + span.Length) << 16) - 1;
                var fraction = Math.Clamp(Fixed(v), 0, maxFraction);
                if (increment > 0)
                    count = Math.Min(count, (maxFraction - fraction + increment - 1) / increment);
                else if (increment < 0)
                    count = Math.Min(count, (fraction - increment) / -increment);
                fractionY = (uint)fraction;
            }

            host.DrawColumn(new(x, top, count, sampleHeight, fractionX, fractionY, storedStep,
                indexed, pixels, nextPixels, style.ColumnDrawer));
        }
    }

    private static int Fixed(float value) => (int)Math.Round((double)value * FracUnit);
    private static int HalfUp(float value) => (int)Math.Floor((double)value + 0.5);
    private static uint Texel(float value) => unchecked((uint)(long)(value * TexelUnit));
}
