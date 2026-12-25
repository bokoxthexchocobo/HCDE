using System.Numerics;

namespace HCDE.Client;

/// <summary>Builds the column-major BGRA mipmap chain used by software textures.</summary>
public static class VmSwBgraMipmaps1480Slice
{
    public static uint[] TransposeBitmap(ReadOnlySpan<uint> rowMajor, int width, int height)
    {
        ValidateSize(width, height);
        var count = checked(width * height);
        if (rowMajor.Length < count)
            throw new ArgumentException("The bitmap does not contain all base pixels.", nameof(rowMajor));

        var pixels = new uint[count];
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
                pixels[y + x * height] = rowMajor[x + y * width];
        }
        return pixels;
    }

    public static int MipmapLevels(int width, int height)
    {
        ValidateSize(width, height);
        return BitOperations.Log2((uint)Math.Max(width, height)) + 1;
    }

    public static int PixelCount(int width, int height)
    {
        var levels = MipmapLevels(width, height);
        var count = 0;
        for (var level = 0; level < levels; level++)
            count = checked(count + Math.Max(width >> level, 1) * Math.Max(height >> level, 1));
        return count;
    }

    public static uint[] Generate(ReadOnlySpan<uint> basePixels, int width, int height)
    {
        var levels = MipmapLevels(width, height);
        var baseCount = checked(width * height);
        if (basePixels.Length < baseCount)
            throw new ArgumentException("The bitmap does not contain all base pixels.", nameof(basePixels));

        var pixels = new uint[PixelCount(width, height)];
        basePixels[..baseCount].CopyTo(pixels);
        if (levels == 1)
            return pixels;

        var previous = new Vector4[baseCount];
        for (var index = 0; index < baseCount; index++)
        {
            var pixel = pixels[index];
            previous[index] = new(Linear(pixel >> 24), Linear((pixel >> 16) & 255),
                Linear((pixel >> 8) & 255), Linear(pixel & 255));
        }

        var offset = baseCount;
        for (var level = 1; level < levels; level++)
        {
            var sourceWidth = Math.Max(width >> (level - 1), 1);
            var sourceHeight = Math.Max(height >> (level - 1), 1);
            var targetWidth = Math.Max(width >> level, 1);
            var targetHeight = Math.Max(height >> level, 1);
            var count = targetWidth * targetHeight;
            var downscaled = new Vector4[count];
            for (var x = 0; x < targetWidth; x++)
            {
                var x0 = x * 2;
                var x1 = Math.Min((x + 1) * 2, sourceWidth - 1);
                for (var y = 0; y < targetHeight; y++)
                {
                    var y0 = y * 2;
                    var y1 = Math.Min((y + 1) * 2, sourceHeight - 1);
                    downscaled[y + x * targetHeight] = (previous[y0 + x0 * sourceHeight]
                        + previous[y1 + x0 * sourceHeight] + previous[y0 + x1 * sourceHeight]
                        + previous[y1 + x1 * sourceHeight]) * 0.25f;
                }
            }

            // Read the unsharpened level throughout the wrapped 3x3 filter.
            previous = new Vector4[count];
            for (var x = 0; x < targetWidth; x++)
            {
                for (var y = 0; y < targetHeight; y++)
                {
                    var index = y + x * targetHeight;
                    var sum = Vector4.Zero;
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var wrappedX = WrapNeighbor(x + dx, targetWidth);
                        for (var dy = -1; dy <= 1; dy++)
                        {
                            var wrappedY = WrapNeighbor(y + dy, targetHeight);
                            sum += downscaled[wrappedY + wrappedX * targetHeight];
                        }
                    }
                    var value = downscaled[index];
                    var sharpened = value + (value - sum * (1f / 9f)) * 0.08f;
                    previous[index] = sharpened;
                    pixels[offset + index] = Encode(sharpened.X) << 24 | Encode(sharpened.Y) << 16
                        | Encode(sharpened.Z) << 8 | Encode(sharpened.W);
                }
            }
            offset += count;
        }
        return pixels;
    }

    private static int WrapNeighbor(int coordinate, int size) =>
        coordinate < 0 ? size - 1 : coordinate == size ? 0 : coordinate;

    private static float Linear(uint component) => MathF.Pow(component * (1f / 255f), 2.2f);

    private static uint Encode(float component) =>
        (uint)Math.Clamp(MathF.Pow(Math.Max(component, 0f), 1f / 2.2f) * 255f + 0.5f, 0f, 255f);

    private static void ValidateSize(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
    }
}
