using System.Numerics;
using HCDE.Playsim;
using Bob = HCDE.Client.VmHardwareWeaponBob1542Slice;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Vertex = HCDE.Client.VmHwFlat1470Slice.Vertex;

namespace HCDE.Client;

/// <summary>Hardware weapon quad projection and targeter submission from hw_weapon.cpp.</summary>
public static class VmHardwareWeaponGeometry1544Slice
{
    [Flags]
    public enum GeometryFlags { Flip = 1 << 6, PivotPercent = 1 << 11, Interpolate = 1 << 12 }
    public enum Alignment { Start, Center, End }

    public sealed record Layer(Bob.Layer Sprite, (double X, double Y) BaseScale, (double X, double Y) Scale,
        (double X, double Y) Pivot, double RotationDegrees, Alignment Horizontal, Alignment Vertical,
        IReadOnlyList<Vector2> Coordinates, GeometryFlags Flags);

    public readonly record struct Viewport(int Width, int Height, int X, int Y, int ScreenWidth, int ScreenHeight,
        float WidescreenRatio, int ScreenBlocks);
    public sealed record Texture(int Id, bool Valid, float Left, float Top, float Width, float Height,
        float UL, float UR, float VT, float VB);
    public readonly record struct Quad(Texture Texture, int VertexIndex);
    public readonly record struct TargeterState(object Owner, bool HasPlayer, bool DrawPlayerSprites, bool CameraHasPlayer,
        bool ChaseCamera, bool DeathCamera, int CameraHealth, bool HasCrosshair);
    public readonly record struct HudSprite(object Owner, Bob.Layer Weapon, Quad Quad, Colormap Map, int LightLevel,
        uint ObjectColor, float Alpha, ActorRenderStyle Style, int OverrideShader, Vector3 DynamicLight);

    public interface IHost
    {
        (int TextureId, bool Mirror)? FindSpriteFrame(int sprite, int frame);
        Texture? FindTexture(int textureId);
        float GetYAdjust(Bob.Layer layer, bool fullscreen);
        int UploadVertices(ReadOnlySpan<Vertex> vertices);
    }

    public interface ITargeterHost : IHost
    {
        IEnumerable<Layer> LayersFromTargetCenter();
        double ModifyLayerFraction(Bob.Layer layer, double fraction);
        void AddHudSprite(HudSprite sprite);
    }

    public static Quad? GetWeaponRect(IHost host, Layer layer, Viewport view, Vector2 offset, double fraction)
    {
        var frame = host.FindSpriteFrame(layer.Sprite.Sprite, layer.Sprite.Frame);
        if (frame is null || host.FindTexture(frame.Value.TextureId) is not { Valid: true } texture)
            return null;

        float viewWidth = view.Width;
        float viewHeight = view.Height;
        float scaleX = (float)(layer.BaseScale.X * (320f / (240f * view.WidescreenRatio)) * (viewWidth / 320));
        bool mirrored = (layer.Sprite.Flags & Bob.LayerFlags.Mirror) != 0;
        float left = mirrored
            ? (160 - texture.Width) - (offset.X + texture.Left)
            : offset.X - (160 - texture.Left);
        float x1 = left * scaleX + viewWidth / 2 + view.X;
        float x2 = (left + texture.Width) * scaleX + viewWidth / 2 + view.X;
        float baseline = (float)(120f / layer.BaseScale.Y - 100f);
        float midpoint = 100f - offset.Y - texture.Top - host.GetYAdjust(layer.Sprite, view.ScreenBlocks >= 11) - baseline;
        float scaleY = (float)(layer.BaseScale.Y * (view.ScreenHeight * viewWidth) / (view.ScreenWidth * 240f));
        float y1 = view.Y + viewHeight / 2 - midpoint * scaleY;
        float y2 = y1 + texture.Height * scaleY + 1;

        bool flip = (layer.Flags & GeometryFlags.Flip) != 0;
        bool reverseU = frame.Value.Mirror != flip;
        float u1 = reverseU ? texture.UR : texture.UL;
        float u2 = reverseU ? texture.UL : texture.UR;
        Span<Vector2> corners = stackalloc Vector2[4] { new(x1, y1), new(x1, y2), new(x2, y1), new(x2, y2) };
        for (int index = 0; index < corners.Length; index++)
        {
            Vector2 adjustment = layer.Coordinates[index];
            corners[index] += new Vector2((flip ? -adjustment.X : adjustment.X) * scaleX, adjustment.Y * scaleY);
        }

        if (layer.RotationDegrees != 0 || layer.Scale != (0, 0))
        {
            float anchorX = Anchor(layer.Horizontal);
            float anchorY = Anchor(layer.Vertical);
            if (flip)
                anchorX = 1 - anchorX;
            float rotation = (float)(flip ? -layer.RotationDegrees : layer.RotationDegrees) * (MathF.PI / 180);
            var (sin, cos) = MathF.SinCos(rotation);
            float width = x2 - x1;
            float height = y2 - y1;
            float pivotX = (float)(flip ? -layer.Pivot.X : layer.Pivot.X);
            float pivotY = (float)layer.Pivot.Y;
            bool percentPivot = (layer.Flags & GeometryFlags.PivotPercent) != 0;
            Vector2 center = new(x1 + (width * anchorX + (percentPivot ? width : scaleX) * pivotX),
                y1 + (height * anchorY + (percentPivot ? height : scaleY) * pivotY));
            for (int index = 0; index < corners.Length; index++)
            {
                Vector2 point = corners[index] - center;
                corners[index] = new Vector2((float)(center.X + layer.Scale.X * (point.X * cos + point.Y * sin)),
                    (float)(center.Y - layer.Scale.Y * (point.X * sin - point.Y * cos)));
            }
        }
        corners.CopyTo(layer.Sprite.Vertices);

        if (layer.Scale.X == 0 || layer.Scale.Y == 0)
            return null;

        if (layer.Sprite.InterpolateTic || (layer.Flags & GeometryFlags.Interpolate) != 0)
        {
            for (int index = 0; index < corners.Length; index++)
            {
                Vector2 previous = layer.Sprite.PreviousVertices[index];
                Vector2 delta = corners[index] - previous;
                corners[index] = previous + delta * (float)fraction;
            }
        }

        Span<Vertex> vertices = stackalloc Vertex[4]
        {
            new(new(corners[0], 0), new(u1, texture.VT)),
            new(new(corners[1], 0), new(u1, texture.VB)),
            new(new(corners[2], 0), new(u2, texture.VT)),
            new(new(corners[3], 0), new(u2, texture.VB))
        };
        return new Quad(texture, host.UploadVertices(vertices));
    }

    public static void PrepareTargeterSprites(ITargeterHost host, TargeterState state, Viewport view, double fraction,
        Action<Layer, HudSprite>? submit = null)
    {
        if (!state.HasPlayer || !state.DrawPlayerSprites || !state.CameraHasPlayer || state.ChaseCamera ||
            (state.DeathCamera && state.CameraHealth <= 0))
            return;

        var map = new Colormap(0xffffff, 0, 0, 0, 0);
        foreach (Layer layer in host.LayersFromTargetCenter())
        {
            Bob.Layer sprite = layer.Sprite;
            if (sprite.StateFullbright is null || (sprite.Id == VmSwPlayerSprites1489Slice.TargetCenterLayer && state.HasCrosshair))
                continue;

            var offset = new Vector2((float)sprite.X, (float)sprite.Y);
            Quad? quad = GetWeaponRect(host, layer, view, offset, host.ModifyLayerFraction(sprite, fraction));
            if (quad is Quad projected)
            {
                var hud = new HudSprite(state.Owner, sprite, projected, map, 255, 0xffffffff,
                    1, ActorRenderStyle.Normal, -1, Vector3.Zero);
                if (submit is null)
                    host.AddHudSprite(hud);
                else
                    submit(layer, hud);
            }
        }
    }

    private static float Anchor(Alignment alignment) => alignment switch
    {
        Alignment.Center => 0.5f,
        Alignment.End => 1,
        _ => 0
    };
}
