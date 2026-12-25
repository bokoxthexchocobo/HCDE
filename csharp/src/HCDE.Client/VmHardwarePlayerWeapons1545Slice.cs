using System.Numerics;
using HCDE.Playsim;
using Area = HCDE.Client.VmHardwareFakeFlat1466Slice.Area;
using Bob = HCDE.Client.VmHardwareWeaponBob1542Slice;
using Geometry = HCDE.Client.VmHardwareWeaponGeometry1544Slice;
using Lighting = HCDE.Client.VmHardwareWeaponLighting1543Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;

namespace HCDE.Client;

/// <summary>Prepares and draws hardware weapon sprites and HUD models.</summary>
public sealed class VmHardwarePlayerWeapons1545Slice(VmHardwarePlayerWeapons1545Slice.IHost host, VmLighting1277 lighting)
{
    private const byte FixedColor = 8;
    private const float WeaponTop = 32;

    public sealed record Layer(Geometry.Layer Geometry, Lighting.StyleOptions StyleOptions, int Translation, bool PlayerTranslated);
    public sealed record Frame(Geometry.TargeterState Targeter, Geometry.Viewport View, Lighting.Sector Sector,
        Lighting.Owner CameraOwner, Point ViewPosition, Point CameraPosition, Area Area, double TicFraction,
        Lighting.LightingOptions LightOptions, bool SmoothBob, bool HasDynamicLights, bool SpriteLighting,
        bool NoDynamicOwnerLighting, int OwnerTranslation, uint? OwnerAdditiveColor);
    public sealed record Submission(Layer Layer, Lighting.PreparedStyle Style, Geometry.Quad? Quad,
        object? Model, Bob.SpatialBob Transform, int LightIndex, Vector3 DynamicLight);
    public delegate Vector2 FlatBobHook(Vector2 bob, int id, double fraction);
    public delegate (Vector3 Translation, Vector3 Rotation) SpatialBobHook(Vector3 translation, Vector3 rotation, int id, double fraction);
    public delegate Vector3 PivotHook(Vector3 pivot, int id, double fraction);
    public readonly record struct BobHooks(FlatBobHook? Flat, SpatialBobHook? Spatial, PivotHook? Pivot);

    public interface IHost : Lighting.ILightingHost, Lighting.IStyleHost, Geometry.ITargeterHost
    {
        int LightMode { get; set; }
        bool HasHudModel(Frame frame);
        IEnumerable<Layer> PlayerLayers();
        object? FindModel(Bob.Layer layer);
        BobHooks GetBobOverrides(object caller);
        (int Translation, bool PlayerTranslated) GetTargeterTranslation(Bob.Layer layer);
        Vector3 GetSpriteLight(object owner);
        int UploadModelLights(object owner);
        Vector3? FindOwnerLightProbe(object owner);
        bool IsTextureTranslucent(Geometry.Texture texture);
    }

    public interface IDrawState
    {
        void SetShadowColor(Vector4 color, byte desaturation);
        void SetWeaponColor(int mode, Lighting.WeaponLighting lighting, float alpha, bool fullbrightScene);
        void SetLightIndex(int index);
        void SetRenderStyle(ActorRenderStyle style);
        void SetTextureMode(ActorRenderStyle? style);
        void SetObjectColor(uint color);
        void SetAddColor(uint color);
        void SetDynamicLight(Vector3 color);
        void EnableBrightmap(bool enabled);
        void SetAlphaThreshold(float threshold);
        void DrawModel(object model, Bob.Layer layer, Bob.SpatialBob transform, int lightIndex, double fraction);
        void RestoreSpriteVertexBuffer();
        void SetSpriteMaterial(Geometry.Texture texture, int translation, int overrideShader);
        void DrawTriangleStrip(int vertexIndex, int count);
    }

    public IReadOnlyList<Submission> PreparePlayerSprites(Frame frame)
    {
        var view = frame.Targeter;
        if (!view.HasPlayer || !view.DrawPlayerSprites || !view.CameraHasPlayer || view.ChaseCamera ||
            (view.DeathCamera && view.CameraHealth <= 0))
            return [];

        var sprites = new List<Submission>();
        if (host.HasHudModel(frame))
            PreparePlayerSprites3D(frame, sprites);
        else
            PreparePlayerSprites2D(frame, sprites);
        Geometry.PrepareTargeterSprites(host, view, frame.View, frame.TicFraction, (layer, hud) =>
        {
            var (translation, playerTranslated) = host.GetTargeterTranslation(hud.Weapon);
            var style = new Lighting.PreparedStyle(hud.Style, hud.Alpha, hud.OverrideShader, hud.ObjectColor,
                new Lighting.WeaponLighting(hud.LightLevel, hud.Map, false));
            sprites.Add(new Submission(new Layer(layer, default, translation, playerTranslated), style, hud.Quad,
                null, default, -1, hud.DynamicLight));
        });
        return sprites;
    }

    public void PreparePlayerSprites2D(Frame frame, ICollection<Submission> sprites)
    {
        Bob.FlatPosition weapon = Bob.GetWeaponPosition2D(host, frame.TicFraction, frame.SmoothBob);
        Lighting.WeaponLighting light = GetLighting(frame);
        Vector2 originalBob = weapon.Bob;
        FlatBobHook? hook = weapon.Weapon?.Caller is object caller ? host.GetBobOverrides(caller).Flat : null;
        int previousMode = host.LightMode;
        try
        {
            if (VmLighting1277.IsSoftware(previousMode))
                host.LightMode = VmLighting1277.Doom;
            double bobFraction = host.ModifyFraction(frame.TicFraction);
            foreach (Layer layer in host.PlayerLayers())
            {
                Bob.Layer sprite = layer.Geometry.Sprite;
                if (sprite.Id >= VmSwPlayerSprites1489Slice.TargetCenterLayer)
                    break;
                if (sprite.StateFullbright is null || host.FindModel(sprite) is not null)
                    continue;
                Lighting.PreparedStyle? style = GetStyle(frame, layer, light);
                if (style is not Lighting.PreparedStyle prepared)
                    continue;

                if (hook is not null && (sprite.Flags & Bob.LayerFlags.AddBob) != 0)
                    weapon = weapon with { Bob = hook(originalBob, sprite.Id, bobFraction) };
                double fraction = LayerFraction(sprite, frame.TicFraction);
                Vector2 offset = Bob.BobWeapon2D(weapon, sprite, fraction);
                Vector3 dynamicLight = UsesDynamicLight(frame, prepared) ? host.GetSpriteLight(frame.Targeter.Owner) : Vector3.Zero;
                Geometry.Quad? quad = Geometry.GetWeaponRect(host, layer.Geometry, frame.View, offset, Math.Min(bobFraction, fraction));
                if (quad is not null)
                    sprites.Add(new Submission(layer, prepared, quad, null, default, -1, dynamicLight));
            }
        }
        finally
        {
            host.LightMode = previousMode;
        }
    }

    public void PreparePlayerSprites3D(Frame frame, ICollection<Submission> sprites)
    {
        Bob.SpatialPosition weapon = Bob.GetWeaponPosition3D(host, frame.TicFraction);
        Lighting.WeaponLighting light = GetLighting(frame);
        BobHooks hooks = weapon.Weapon?.Caller is object caller ? host.GetBobOverrides(caller) : default;
        Bob.SpatialPosition original = weapon;
        int previousMode = host.LightMode;
        try
        {
            if (VmLighting1277.IsSoftware(previousMode))
                host.LightMode = VmLighting1277.Doom;
            double bobFraction = host.ModifyFraction(frame.TicFraction);
            foreach (Layer layer in host.PlayerLayers())
            {
                Bob.Layer sprite = layer.Geometry.Sprite;
                if (sprite.Id >= VmSwPlayerSprites1489Slice.TargetCenterLayer)
                    break;
                if (sprite.StateFullbright is null || host.FindModel(sprite) is not object model)
                    continue;

                if ((sprite.Flags & Bob.LayerFlags.AddBob) != 0)
                {
                    if (hooks.Spatial is { } spatial)
                    {
                        var (translation, rotation) = spatial(original.Translation, original.Rotation, sprite.Id, bobFraction);
                        weapon = weapon with { Translation = translation, Rotation = rotation };
                    }
                    if (hooks.Pivot is { } pivot)
                        weapon = weapon with { Pivot = pivot(original.Pivot, sprite.Id, bobFraction) };
                }
                Lighting.PreparedStyle? style = GetStyle(frame, layer, light);
                if (style is not Lighting.PreparedStyle prepared)
                    continue;

                Bob.SpatialBob transform = Bob.BobWeapon3D(weapon, sprite, LayerFraction(sprite, frame.TicFraction));
                int lightIndex = -1;
                Vector3 dynamicLight = Vector3.Zero;
                if (UsesDynamicLight(frame, prepared) && !frame.NoDynamicOwnerLighting)
                {
                    lightIndex = host.UploadModelLights(frame.Targeter.Owner);
                    dynamicLight = host.FindOwnerLightProbe(frame.Targeter.Owner) ?? Vector3.Zero;
                }
                sprites.Add(new Submission(layer, prepared, null, model, transform, lightIndex, dynamicLight));
            }
        }
        finally
        {
            host.LightMode = previousMode;
        }
    }

    public void DrawPlayerSprites(IEnumerable<Submission> sprites, Frame frame, bool modelStep, IDrawState state, float maskThreshold)
    {
        int previousMode = host.LightMode;
        try
        {
            if (!modelStep && VmLighting1277.IsSoftware(previousMode))
                host.LightMode = VmLighting1277.Doom;
            foreach (Submission sprite in sprites)
            {
                if ((sprite.Model is not null) == modelStep)
                    DrawPSprite(sprite, frame, state, maskThreshold);
            }
        }
        finally
        {
            host.LightMode = previousMode;
        }
    }

    public void DrawPSprite(Submission sprite, Frame frame, IDrawState state, float maskThreshold)
    {
        var prepared = sprite.Style;
        if (prepared.Style.Operation == ActorBlendOperation.Shadow)
            state.SetShadowColor(new Vector4(0.2f, 0.2f, 0.2f, 0.33f), prepared.Lighting.Map.Desaturation);
        else
            state.SetWeaponColor(host.LightMode, prepared.Lighting, prepared.Alpha, frame.LightOptions.FullbrightScene);
        state.SetLightIndex(-1);
        state.SetRenderStyle(prepared.Style);
        state.SetTextureMode(prepared.Style);
        state.SetObjectColor(prepared.ObjectColor);
        state.SetAddColor(frame.OwnerAdditiveColor is uint additive ? additive | 0xff000000 : 0);
        state.SetDynamicLight(sprite.DynamicLight);
        state.EnableBrightmap((prepared.Style.Flags & FixedColor) == 0);

        Bob.Layer layer = sprite.Layer.Geometry.Sprite;
        if (sprite.Model is object model)
        {
            state.SetAlphaThreshold(0);
            var transform = sprite.Transform;
            Vector3 alignment = new(transform.Offset.X / 4, (transform.Offset.Y - WeaponTop) / -4, 0);
            state.DrawModel(model, layer, transform with { Rotation = transform.Rotation + alignment }, sprite.LightIndex,
                LayerFraction(layer, frame.TicFraction));
            state.RestoreSpriteVertexBuffer();
        }
        else if (sprite.Quad is Geometry.Quad quad)
        {
            float threshold = host.IsTextureTranslucent(quad.Texture) || prepared.OverrideShader != -1 ? 0 : maskThreshold;
            state.SetAlphaThreshold(threshold);
            int translation = sprite.Layer.PlayerTranslated ? frame.OwnerTranslation : sprite.Layer.Translation;
            state.SetSpriteMaterial(quad.Texture, translation, prepared.OverrideShader);
            state.DrawTriangleStrip(quad.VertexIndex, 4);
        }
        state.SetTextureMode(null);
        state.SetAlphaThreshold(maskThreshold);
        state.SetObjectColor(0xffffffff);
        state.SetAddColor(0);
        state.SetDynamicLight(Vector3.Zero);
        state.EnableBrightmap(false);
    }

    private double LayerFraction(Bob.Layer sprite, double fraction) => ((Bob.IHost)host).ModifyLayerFraction(sprite, fraction);

    private Lighting.WeaponLighting GetLighting(Frame frame) =>
        Lighting.GetWeaponLighting(host, lighting, frame.Sector, frame.ViewPosition, frame.CameraPosition, frame.Area,
            frame.LightOptions with { Mode = host.LightMode });

    private Lighting.PreparedStyle? GetStyle(Frame frame, Layer layer, Lighting.WeaponLighting light) =>
        Lighting.GetWeaponRenderStyle(host, layer.Geometry.Sprite, frame.CameraOwner, frame.Sector, light,
            frame.TicFraction, layer.StyleOptions);

    private static bool UsesDynamicLight(Frame frame, Lighting.PreparedStyle prepared) =>
        prepared.Style.Operation != ActorBlendOperation.Shadow && frame.HasDynamicLights &&
        !frame.LightOptions.FullbrightScene && frame.SpriteLighting;
}
