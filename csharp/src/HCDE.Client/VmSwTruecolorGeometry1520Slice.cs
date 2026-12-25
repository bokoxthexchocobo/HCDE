using System.Numerics;
using Paletted = HCDE.Client.VmSwPalGeometryDraw1516Slice;
using Coordinates = HCDE.Client.VmSwWallTexcoords1485Slice.Coordinates;

namespace HCDE.Client;

/// <summary>Draws truecolor particles and prepares voxel and wall column rasterization.</summary>
public static class VmSwTruecolorGeometry1520Slice
{
    private const int FractionUnit = 1 << 16;
    private const int VoxelUnit = 1 << 30;
    private const double TextureUnit = 4294967296.0;
    private const int ParticleSize = 64;
    private const int LastParticleStyle = 2;

    public readonly record struct VoxelColumn(int X, int Y, int Count, int V, int VStep, ReadOnlyMemory<byte> Source);
    public sealed record Wall(int Left, int Right, ReadOnlyMemory<short> Upper, ReadOnlyMemory<short> Lower,
        Vector2 ViewLeft, Vector2 ViewRight, float CenterY, Coordinates Coordinates, float Light,
        float LightStep, int Shade, float? FixedLight, bool DynamicLights, int Width, int Height,
        ReadOnlyMemory<uint> Pixels, bool Mipmapped, double LodBias, bool MagnificationFilter, bool MinificationFilter);
    public readonly record struct WallColumn(int X, int Y, int Count, uint V, uint VStep, int FractionX,
        ReadOnlyMemory<uint> Source, ReadOnlyMemory<uint> Source2, float Light, int Shade);

    public interface WallHost
    {
        void SetLights(int x, int y, Vector3 normal);
        void ClearLights();
        void DrawColumn(WallColumn column);
    }

    public static void DrawParticle(Paletted.Particle column, Span<uint> framebuffer, ReadOnlySpan<uint> textures)
    {
        if (column.Count <= 0)
            return;
        var style = Math.Min(column.Style, LastParticleStyle);
        var textureOffset = (style * ParticleSize + (int)(column.XFraction >> 16)) * ParticleSize;
        var texture = textures.Slice(textureOffset, ParticleSize);
        var step = (uint)(ParticleSize * FractionUnit / column.Count);
        var fraction = step / 2;
        var offset = column.Offset;
        for (var y = 0; y < column.Count; y++)
        {
            var alpha = (texture[(int)(fraction >> 16)] * column.Alpha) >> 7;
            var background = framebuffer[offset];
            var red = BlendChannel(column.Color >> 16, background >> 16, alpha);
            var green = BlendChannel(column.Color >> 8, background >> 8, alpha);
            var blue = BlendChannel(column.Color, background, alpha);
            framebuffer[offset] = 0xff000000u | (red << 16) | (green << 8) | blue;
            fraction += step;
            offset += column.Pitch;
        }
    }

    public static void DrawVoxelBlocks(ReadOnlySpan<Paletted.VoxelBlock> blocks, Action<VoxelColumn> draw)
    {
        foreach (var block in blocks)
        {
            var height = (double)block.Voxels.Length;
            var v = (int)(block.V / height / FractionUnit * VoxelUnit);
            var step = (int)(block.VStep / height / FractionUnit * VoxelUnit);
            for (var x = 0; x < block.Width; x++)
                draw(new(block.X + x, block.Y, block.Height, v, step, block.Voxels));
        }
    }

    public static void DrawWallColumns(Wall wall, WallHost host)
    {
        var coords = wall.Coordinates;
        var origin = coords.Origin + coords.StepX * (wall.Left + 0.5f - coords.StartX);
        var light = wall.FixedLight ?? wall.Light;
        var lightStep = wall.FixedLight.HasValue ? 0 : wall.LightStep;
        var centerY = wall.CenterY - 0.5f;
        var normal = Vector3.Zero;
        if (wall.DynamicLights)
        {
            var delta = wall.ViewRight - wall.ViewLeft;
            var length = MathF.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            normal = new(delta.Y / length, -delta.X / length, 0);
        }

        for (var x = wall.Left; x < wall.Right; x++)
        {
            var y = wall.Upper.Span[x];
            var bottom = wall.Lower.Span[x];
            if (bottom > y)
            {
                if (wall.DynamicLights)
                    host.SetLights(x, y, normal);
                else
                    host.ClearLights();
                var point = origin + coords.StepY * (y - centerY);
                var inverseW = 1f / point.Z;
                var u = Fraction(point.X * inverseW);
                var v = Fraction(point.Y * inverseW);
                var du = ToFixed(coords.StepX.X * inverseW);
                var dv = ToFixed(coords.StepY.Y * inverseW);
                host.DrawColumn(PrepareWallColumn(wall, x, y, bottom, u, v, du, dv, light));
            }
            origin += coords.StepX;
            light += lightStep;
        }
    }

    private static WallColumn PrepareWallColumn(Wall wall, int x, int y, int bottom, uint u, uint v,
        uint du, uint dv, float light)
    {
        // The wrapped texture steps are interpreted as signed magnitudes for mip selection.
        var magnitude = Math.Max(Math.Abs(unchecked((int)du) / TextureUnit), Math.Abs(unchecked((int)dv) / TextureUnit));
        var lod = Math.Max(Math.Log2(magnitude) + wall.LodBias, -1000);
        var width = wall.Width;
        var height = wall.Height;
        var offset = 0;
        if (wall.Mipmapped)
        {
            for (var level = (int)lod; level > 0 && width > 1 && height > 1; level--)
            {
                offset += width * height;
                width >>= 1;
                height >>= 1;
            }
        }

        var fixedX = (int)(u >> 16) * width;
        var filter = lod < 0 ? wall.MagnificationFilter : wall.MinificationFilter;
        if (!filter)
        {
            var column = (fixedX >> 16) % width;
            return new(x, y, bottom - y, v, dv, 0, wall.Pixels.Slice(offset + column * height, height),
                default, light, wall.Shade);
        }

        fixedX -= FractionUnit / 2;
        var left = (fixedX >> 16) % width;
        if (left < 0)
            left += width;
        var right = (left + 1) % width;
        var fractionX = (fixedX >> 12) & 15;
        return new(x, y, bottom - y, v, dv, fractionX, wall.Pixels.Slice(offset + left * height, height),
            wall.Pixels.Slice(offset + right * height, height), light, wall.Shade);
    }

    private static uint Fraction(float value) => ToFixed(value - MathF.Floor(value));

    private static uint ToFixed(float value) => unchecked((uint)(long)(value * TextureUnit));

    private static uint BlendChannel(uint foreground, uint background, uint alpha)
        => (((foreground & 255) * alpha) + ((background & 255) * (256 - alpha))) >> 8;
}
