using Dispatch = HCDE.Client.VmSwPlayerSprites1489Slice;
using Masked = HCDE.Client.VmSwMaskedSprite1482Slice;
using Render = HCDE.Client.VmSwSpriteStyle1481Slice;
using Table = HCDE.Client.VmSwDynamicColormap1476Slice.Table;

namespace HCDE.Client;

/// <summary>Projects one software-renderer player sprite and chooses its draw path.</summary>
public static class VmSwPlayerSpriteProjection1490Slice
{
    [Flags]
    public enum Flags { None = 0, AddBob = 1, Mirror = 2, AddWeapon = 4, PlayerTranslated = 8,
        Flip = 16, ForceAlpha = 32, ForceStyle = 64 }

    public sealed record Layer(int Id, int Sprite, int Frame, double X, double Y, double BaseScaleX,
        double BaseScaleY, Flags Flags, int Translation, bool StateFullbright)
    {
        public bool FirstTic { get; set; }
        public double OldX { get; set; }
        public double OldY { get; set; }
    }

    public sealed record Frame(int TextureId, bool Flip);
    public sealed record Texture(object Handle, Masked.Image Image, int DisplayLeft, int DisplayWidth,
        int Width, int Height, double ScaleX, double ScaleY, int TopOffset, bool Fullbright, bool FullbrightDisabled);
    public sealed record View(int Width, int Height, int TargetWidth, int TargetHeight, double CenterX,
        double WideCenterX, int ScreenWidth, int ScreenHeight, double WidescreenRatio,
        bool Canvas, bool CameraHasPlayer, bool NoAcceleration, bool FullbrightOverrides);
    public sealed record Owner(Render.Style Style, int Translation, bool FlipY);
    public sealed record Light(Table Base, int Number);
    public sealed record InventoryStyle(float Alpha, Render.Style? Style, bool Invert);
    public sealed record LightRequest(double Depth, int Level, bool Foggy, Table Base, bool Fullbright,
        bool Invert, bool FadeToBlack);

    public interface Host
    {
        IReadOnlyList<IReadOnlyList<Frame>> Sprites { get; }
        bool HasInventory { get; }
        bool HasBoomColormaps { get; }
        Table NormalLight { get; }
        Table InverseLight { get; }
        object? ShaderColormap { get; }
        void ReportInvalidSprite(int sprite, int? frame);
        Texture? GetTexture(int id);
        double InterpolatedAlpha(Owner owner, double fraction);
        double GetYAdjust(Layer layer, bool fullscreen);
        double AspectOffset(double ratio);
        (Render.Style Style, float Alpha) ResolveStyle(Layer layer, Render.Style style, double alpha);
        bool IsVisible(Render.Style style, float alpha);
        Render.Style CheckFuzz(Render.Style style);
        Light SetColormap(LightRequest request);
        InventoryStyle AlterWeaponSprite(float alpha);
        object? GetSpecialColormap(Table table);
        void Enqueue(Dispatch.AcceleratedSprite sprite);
        void DrawSoftware(Dispatch.SoftwareSprite sprite);
    }

    public static void RenderSprite(Host host, View view, Layer layer, Owner owner, double bobX, double bobY,
        double weaponX, double weaponY, double fraction, int lightLevel, Table baseColormap, bool foggy)
    {
        var interpolatedAlpha = host.InterpolatedAlpha(owner, fraction);
        var sprites = host.Sprites;
        if ((uint)layer.Sprite >= (uint)sprites.Count)
        {
            host.ReportInvalidSprite(layer.Sprite, null);
            return;
        }

        var frames = sprites[layer.Sprite];
        if ((uint)layer.Frame >= (uint)frames.Count)
        {
            host.ReportInvalidSprite(layer.Sprite, layer.Frame);
            return;
        }

        var frame = frames[layer.Frame];
        if (host.GetTexture(frame.TextureId) is not { } texture)
            return;

        if (layer.FirstTic)
        {
            layer.FirstTic = false;
            layer.OldX = layer.X;
            layer.OldY = layer.Y;
        }

        var sx = layer.OldX + (layer.X - layer.OldX) * fraction;
        var sy = layer.OldY + (layer.Y - layer.OldY) * fraction + 0.375;
        var mirror = layer.Flags.HasFlag(Flags.Mirror);
        if (layer.Flags.HasFlag(Flags.AddBob))
        {
            sx += mirror ? -bobX : bobX;
            sy += bobY;
        }
        if (layer.Flags.HasFlag(Flags.AddWeapon) && layer.Id != Dispatch.WeaponLayer)
        {
            sx += weaponX;
            sy += weaponY;
        }

        var viewportScale = view.WideCenterX / 160.0;
        var xScale = viewportScale * layer.BaseScaleX;
        var yScale = viewportScale * layer.BaseScaleY * ((double)view.ScreenHeight / view.ScreenWidth)
            * view.WidescreenRatio;
        var left = mirror ? (160 - texture.DisplayWidth) - (sx - texture.DisplayLeft)
            : sx - 160 - texture.DisplayLeft;
        var x1 = (int)Math.Floor(view.CenterX + left * xScale + 0.5);
        if (x1 > view.Width)
            return;
        var x2 = (int)Math.Floor(view.CenterX + (left + texture.DisplayWidth) * xScale + 0.5);
        if (x2 <= 0)
            return;

        var textureAdjustment = 120.0 / layer.BaseScaleY - 100.0;
        var textureMid = (100.0 - sy - textureAdjustment) * texture.ScaleY + texture.TopOffset;
        var fullscreen = view.Canvas || view.Height == view.TargetHeight;
        if (view.CameraHasPlayer && (fullscreen || view.TargetWidth > 320))
            textureMid -= host.GetYAdjust(layer, fullscreen);
        var isWeaponSprite = layer.Id < Dispatch.TargetCenterLayer;
        if (isWeaponSprite)
            textureMid -= host.AspectOffset(view.WidescreenRatio);

        var translation = layer.Flags.HasFlag(Flags.PlayerTranslated) ? owner.Translation : layer.Translation;
        var inverseXScale = (int)Math.Round(texture.ScaleX / xScale * 65536.0);
        if (frame.Flip ^ layer.Flags.HasFlag(Flags.Flip))
            inverseXScale = unchecked(-inverseXScale);

        Render.Style style = default;
        float alpha = 0;
        var light = new Light(baseColormap, 0);
        var overlayTable = baseColormap;
        var noAcceleration = view.NoAcceleration;
        if (isWeaponSprite)
        {
            (style, alpha) = host.ResolveStyle(layer, owner.Style, interpolatedAlpha);
            if (!host.IsVisible(style, alpha))
                return;

            var invert = style.Flags.HasFlag(Render.Flags.InvertOverlay) ^ style.Flags.HasFlag(Render.Flags.InvertSource);
            var fullbright = !foggy && !texture.FullbrightDisabled &&
                (layer.StateFullbright || (view.FullbrightOverrides && texture.Fullbright));
            light = host.SetColormap(new(1.0 / 128, lightLevel, foggy, baseColormap, fullbright, invert,
                style.Flags.HasFlag(Render.Flags.FadeToBlack)));
            overlayTable = light.Base;

            if (host.HasInventory)
            {
                var inventory = host.AlterWeaponSprite(alpha);
                if (!layer.Flags.HasFlag(Flags.ForceAlpha))
                    alpha = inventory.Alpha;
                if (inventory.Style is { } overrideStyle && !layer.Flags.HasFlag(Flags.ForceStyle))
                    style = overrideStyle;
                if (inventory.Invert)
                {
                    light = new(host.InverseLight, 0);
                    noAcceleration = true;
                }
            }
            if (ReferenceEquals(light.Base, host.NormalLight) && host.HasBoomColormaps)
                noAcceleration = true;
        }

        var scaleY = (float)(yScale / texture.ScaleY);
        if (!noAcceleration && !view.Canvas && host.CheckFuzz(style).Operation != Render.Operation.Fuzz)
        {
            var special = host.GetSpecialColormap(light.Base) ?? host.ShaderColormap;
            uint overlay = 0;
            uint lightColor = 0xffffffff;
            byte desaturation = 0;
            if (special is null)
            {
                overlay = (overlayTable.Fade & 0x00ffffff) | ((uint)(byte)(light.Number * 255 / 32) << 24);
                lightColor = overlayTable.Color;
                desaturation = (byte)Math.Clamp(overlayTable.Desaturation, 0, 255);
            }
            var scaleX = (int)Math.Round(xScale / texture.ScaleX * 65536.0);
            host.Enqueue(new(texture.Handle, texture.Width, texture.Height, x1, textureMid, scaleX, scaleY,
                translation, inverseXScale < 0, alpha, style, 0, special, overlay, lightColor, desaturation));
            return;
        }

        // The masked column path derives horizontal sampling from the clipped edges.
        host.DrawSoftware(new(texture.Image, Math.Max(0, x1), Math.Min(view.Width, x2), textureMid, scaleY,
            owner.FlipY, alpha, translation, style, 0, new(light.Base.Maps, light.Number)));
    }
}
