using System.Numerics;
using Coordinates = HCDE.Client.VmSwWallTexcoords1485Slice.Coordinates;

namespace HCDE.Client;

/// <summary>Draws paletted particle columns and voxel blocks, and prepares wall columns for rasterization.</summary>
public sealed class VmSwPalGeometryDraw1516Slice(ReadOnlyMemory<VmPaletteEntry> palette, VmColorBlendTableSet tables)
{
    private const int FractionBits = 16;
    private const int ParticleSize = 64;
    private const int ParticleStyles = 3;
    private const double UvUnit = 4294967296.0;

    public readonly record struct Particle(int Offset, int Pitch, int Count, int Style,
        uint Color, uint Alpha, uint XFraction);
    public readonly record struct VoxelBlock(int X, int Y, int Width, int Height, int V, int VStep,
        ReadOnlyMemory<byte> Voxels);
    public sealed record Wall(int Left, int Right, ReadOnlyMemory<short> Upper, ReadOnlyMemory<short> Lower,
        Vector2 ViewLeft, Vector2 ViewRight, float CenterY, Coordinates Coordinates, float Light,
        float LightStep, int Shade, float? FixedLight, bool DynamicLights, int TextureWidth, int TextureHeight,
        int FractionBits, ReadOnlyMemory<byte> Pixels);
    public readonly record struct Column(int X, int Y, int Count, uint V, uint VStep,
        int FractionBits, ReadOnlyMemory<byte> Texture, float Light, int Shade);

    public interface WallHost
    {
        void SetLights(int x, int y, Vector3 normal);
        void ClearLights();
        void DrawColumn(Column column);
    }

    public void DrawParticle(Particle column, Span<byte> target, ReadOnlySpan<uint> particleTextures)
    {
        if (column.Count <= 0)
            return;
        var style = Math.Min(column.Style, ParticleStyles - 1);
        var textureOffset = (style * ParticleSize + (int)(column.XFraction >> FractionBits)) * ParticleSize;
        var texture = particleTextures.Slice(textureOffset, ParticleSize);
        var step = (uint)((ParticleSize << FractionBits) / column.Count);
        var fraction = step / 2;
        var red = (column.Color >> 16) & 255;
        var green = (column.Color >> 8) & 255;
        var blue = column.Color & 255;
        var colors = palette.Span;
        var offset = column.Offset;
        for (var y = 0; y < column.Count; y++)
        {
            var alpha = (texture[(int)(fraction >> FractionBits)] * column.Alpha) >> 7;
            var inverse = 256u - alpha;
            var background = colors[target[offset]];
            var r = ParticleChannel(red, background.R, alpha, inverse);
            var g = ParticleChannel(green, background.G, alpha, inverse);
            var b = ParticleChannel(blue, background.B, alpha, inverse);
            target[offset] = tables.Rgb256k[(int)((r << 12) | (g << 6) | b)];
            offset += column.Pitch;
            fraction += step;
        }
    }

    public static void DrawVoxelBlocks(ReadOnlySpan<VoxelBlock> blocks, Span<byte> target, int pitch,
        ReadOnlySpan<byte> colormap)
    {
        foreach (var block in blocks)
        {
            var source = block.Voxels.Span;
            var offset = block.X + block.Y * pitch;
            var v = block.V;
            for (var y = 0; y < block.Height; y++)
            {
                var color = colormap[source[v >> FractionBits]];
                if (block.Width > 0)
                    target.Slice(offset, block.Width).Fill(color);
                offset += pitch;
                v = unchecked(v + block.VStep);
            }
        }
    }

    public static void DrawWallColumns(Wall wall, WallHost host)
    {
        var coords = wall.Coordinates;
        var origin = coords.Origin + coords.StepX * (wall.Left + 0.5f - coords.StartX);
        var light = wall.FixedLight ?? wall.Light;
        var lightStep = wall.FixedLight.HasValue ? 0 : wall.LightStep;
        var normal = Vector3.Zero;
        if (wall.DynamicLights)
        {
            var delta = wall.ViewRight - wall.ViewLeft;
            var length = MathF.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            normal = new(delta.Y / length, -delta.X / length, 0);
        }

        var centerY = wall.CenterY - 0.5f;
        var upper = wall.Upper.Span;
        var lower = wall.Lower.Span;
        for (var x = wall.Left; x < wall.Right; x++)
        {
            var y = upper[x];
            var end = lower[x];
            if (end > y)
            {
                if (wall.DynamicLights)
                    host.SetLights(x, y, normal);
                else
                    host.ClearLights();

                var projected = origin + coords.StepY * (y - centerY);
                var inverseW = 1f / projected.Z;
                var u = projected.X * inverseW;
                var v = projected.Y * inverseW;
                var vStep = coords.StepY.Y * inverseW;
                DrawWallColumn(wall, host, x, y, end, TextureFraction(u), TextureFraction(v),
                    unchecked((uint)(long)(vStep * UvUnit)), light);
            }
            origin += coords.StepX;
            light += lightStep;
        }
    }

    private static void DrawWallColumn(Wall wall, WallHost host, int x, int y, int end, uint u, uint v,
        uint step, float light)
    {
        var width = (uint)wall.TextureWidth;
        var height = (uint)wall.TextureHeight;
        var textureColumn = ((u >> 16) * width) >> 16;
        var texture = wall.Pixels.Slice((int)(textureColumn * height), wall.TextureHeight);
        var period = height << wall.FractionBits;
        var shift = 32 - wall.FractionBits;
        var fraction = (uint)(((ulong)v * height) >> shift);
        var fractionStep = (uint)(((ulong)step * height) >> shift);
        var count = end - y;
        if (period == 0 || fractionStep == 0)
        {
            host.DrawColumn(new(x, y, count, fraction, fractionStep, wall.FractionBits, texture, light, wall.Shade));
            return;
        }

        while (y < end)
        {
            var available = period - fraction;
            var untilWrap = available / fractionStep;
            if (available % fractionStep != 0)
                untilWrap++;
            count = (int)Math.Min((uint)(end - y), untilWrap);
            host.DrawColumn(new(x, y, count, fraction, fractionStep, wall.FractionBits, texture, light, wall.Shade));
            y += count;
            fraction = (uint)(((ulong)fraction + (ulong)fractionStep * (uint)count) % period);
        }
    }

    private static uint ParticleChannel(uint foreground, byte background, uint alpha, uint inverse)
        => (foreground * alpha + background * inverse) >> 10;

    private static uint TextureFraction(float value)
        => unchecked((uint)(long)((value - MathF.Floor(value)) * UvUnit));
}
