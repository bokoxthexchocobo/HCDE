using System.Numerics;

namespace HCDE.Client;

/// <summary>Sky cap color sampling, matrices, and draw submission.</summary>
public sealed class VmSkyRender1460Slice(VmSkyGeometry1459Slice geometry, VmSkyRender1460Slice.Host host)
{
    public enum Layer { Main, Overlay, Fog }
    public enum Primitive { TriangleFan, TriangleStrip }
    public enum Clamp { None, XY }

    public readonly record struct Bitmap(int Width, int Height, ReadOnlyMemory<uint> Pixels);
    public readonly record struct CapColors(uint Top, uint Bottom);
    public sealed record Texture(int Id, float Width, float Height, float SkyOffset = 0, bool IsValid = true);
    public sealed record Skybox(IReadOnlyList<Texture?> Faces, bool FlipTop = false)
    {
        public Texture? GetFace(int index) => (uint)index < Faces.Count ? Faces[index] : null;
    }

    public interface Host
    {
        VmVsMatrix ModelMatrix { get; }
        VmVsMatrix TextureMatrix { get; }
        Bitmap? ReadBitmap(Texture texture);
        void SetMaterial(Texture? texture, Clamp clamp);
        void SetObjectColor(uint argb);
        void EnableTexture(bool enabled);
        void EnableModelMatrix(bool enabled);
        void EnableTextureMatrix(bool enabled);
        void Draw(Primitive primitive, int start, int count);
    }

    private const float SkyOffsetFactor = 57;
    private readonly Dictionary<int, CapColors> capColors = [];
    public float SkyOffset { get; set; }

    public CapColors GetCapColors(Texture texture)
    {
        if (capColors.TryGetValue(texture.Id, out var cached)) return cached;
        var result = new CapColors(0xffffffff, 0xffffffff);
        if (host.ReadBitmap(texture) is { } bitmap)
        {
            var pixels = bitmap.Pixels.Span;
            if (bitmap.Width <= 0 || bitmap.Height <= 0 || (long)bitmap.Width * bitmap.Height > pixels.Length)
                throw new InvalidOperationException($"Sky texture {texture.Id} has invalid bitmap dimensions or pixel data.");
            var top = VmPaletteBlend1396Slice.AverageColor(pixels[..checked(bitmap.Width * Math.Min(30, bitmap.Height))]);
            var bottom = bitmap.Height <= 30 ? top :
                VmPaletteBlend1396Slice.AverageColor(pixels.Slice(checked((bitmap.Height - 30) * bitmap.Width),
                    checked(bitmap.Width * 30)));
            result = new(top, bottom);
        }
        capColors.Add(texture.Id, result);
        return result;
    }

    public void SetupMatrices(Texture texture, float xOffset, float yOffset, bool mirror, bool tiled,
        float xScale = 0, float yScale = 0)
    {
        var width = texture.Width;
        var height = texture.Height;
        if (width <= 0 || height <= 0)
            throw new ArgumentException("Sky texture display dimensions must be positive.", nameof(texture));

        var model = host.ModelMatrix;
        model.LoadIdentity();
        model.Rotate(-180f + xOffset, 0, 1, 0);
        if (xScale == 0) xScale = width < 1024 ? MathF.Floor(1024 / width) : 1;
        var offset = texture.SkyOffset + SkyOffset;
        float translation, scale;
        if (yScale != 0 || height > 240 || (height <= 128 && tiled))
        {
            translation = (-40 + offset) * SkyOffsetFactor;
            scale = 1.2f * 1.17f;
            if (yScale == 0) yScale = 240 / height;
        }
        else if (height < 200)
        {
            translation = -1250;
            scale = MathF.Max(height, 128) / 230;
            yScale = height < 128 ? 128 / height : 1;
        }
        else
        {
            translation = (200 - height + offset) * SkyOffsetFactor;
            scale = 1 + (height - 200) / 200 * 1.17f;
            yScale = 1;
        }
        model.Translate(0, translation, 0);
        model.Scale(1, scale, 1);

        var mapping = host.TextureMatrix;
        mapping.LoadIdentity();
        mapping.Scale(mirror ? -xScale : xScale, yScale, 1);
        mapping.Translate(1, yOffset / height, 1);
    }

    public void RenderDome(Texture? texture, float xOffset, float yOffset, bool mirror, Layer layer,
        bool tiled, float xScale, float yScale, uint color)
    {
        if (texture is not null) SetupMatrices(texture, xOffset, yOffset, mirror, tiled, xScale, yScale);
        DrawDome(texture, layer, build: false, color);
    }

    public void DrawDome(Texture? texture, Layer layer, bool build, uint color = 0xffffffff)
    {
        var starts = build ? geometry.BuildPrimitiveStarts : geometry.DoomPrimitiveStarts;
        const int lower = VmSkyGeometry1459Slice.Rows + 1;
        try
        {
            if (texture is { IsValid: true })
            {
                host.SetMaterial(texture, layer == Layer.Fog ? Clamp.XY : Clamp.None);
                host.EnableModelMatrix(true);
                host.EnableTextureMatrix(true);
            }
            if (layer == Layer.Main && texture is not null)
            {
                var caps = GetCapColors(texture);
                host.SetObjectColor(Modulate(caps.Top, color));
                host.EnableTexture(false);
                try
                {
                    RenderRow(Primitive.TriangleFan, 0, starts);
                    host.SetObjectColor(Modulate(caps.Bottom, color));
                    RenderRow(Primitive.TriangleFan, lower, starts);
                }
                finally
                {
                    host.EnableTexture(true);
                }
            }
            host.SetObjectColor(color);
            for (var row = 1; row <= VmSkyGeometry1459Slice.Rows; row++)
            {
                RenderRow(Primitive.TriangleStrip, row, starts);
                RenderRow(Primitive.TriangleStrip, lower + row, starts);
            }
        }
        finally
        {
            host.EnableTextureMatrix(false);
            host.EnableModelMatrix(false);
        }
    }

    private void RenderRow(Primitive primitive, int row, IReadOnlyList<int> starts) =>
        host.Draw(primitive, starts[row], starts[row + 1] - starts[row]);

    public void RenderBox(Skybox box, float xOffset, bool secondSky, float stretch,
        Vector3 firstAxis, Vector3 secondAxis, uint color)
    {
        if (stretch == 0) throw new ArgumentOutOfRangeException(nameof(stretch));
        host.SetObjectColor(color);
        host.EnableModelMatrix(true);
        try
        {
            var model = host.ModelMatrix;
            model.LoadIdentity();
            model.Scale(1, 1 / stretch, 1);
            var axis = secondSky ? secondAxis : firstAxis;
            model.Rotate(-180 + xOffset, axis.X, axis.Z, axis.Y);

            var sides = box.GetFace(5) is null ? 1 : 4;
            if (sides == 1)
                DrawFace(0, geometry.SideStart, 10);
            else
                for (var side = 0; side < sides; side++)
                    DrawFace(side, geometry.FaceStarts[side], 4);
            DrawFace(sides, geometry.FaceStarts[box.FlipTop ? 6 : 5], 4);
            DrawFace(sides + 1, geometry.FaceStarts[4], 4);
        }
        finally
        {
            host.EnableModelMatrix(false);
            host.SetObjectColor(0xffffffff);
        }

        void DrawFace(int face, int start, int count)
        {
            host.SetMaterial(box.GetFace(face), Clamp.XY);
            host.Draw(Primitive.TriangleStrip, start, count);
        }
    }

    private static uint Modulate(uint value, uint tint) =>
        (value & 0xff000000) |
        ((((value >> 16) & 255) * ((tint >> 16) & 255) / 255) << 16) |
        ((((value >> 8) & 255) * ((tint >> 8) & 255) / 255) << 8) |
        ((value & 255) * (tint & 255) / 255);
}
