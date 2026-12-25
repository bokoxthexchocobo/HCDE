using System.Numerics;
using HCDE.Playsim;

namespace HCDE.Client;

/// <summary>Weapon layer brightness, positioning, and bobbing from hw_weapon.cpp.</summary>
public static class VmHardwareWeaponBob1542Slice
{
    [Flags]
    public enum LayerFlags
    {
        AddWeapon = 1,
        AddBob = 1 << 1,
        Mirror = 1 << 9
    }

    public enum BobMode { Flat, Spatial }

    public sealed class Layer
    {
        public int Id { get; init; }
        public LayerFlags Flags { get; init; }
        public bool? StateFullbright { get; init; }
        public int Sprite { get; init; }
        public int Frame { get; init; }
        public double X { get; set; }
        public double Y { get; set; }
        public double OldX { get; set; }
        public double OldY { get; set; }
        public bool FirstTic { get; set; }
        public bool InterpolateTic { get; set; }
        public Vector2[] Vertices { get; init; } = new Vector2[4];
        public Vector2[] PreviousVertices { get; private set; } = new Vector2[4];
        public object? Caller { get; init; }

        internal void ResetInterpolation()
        {
            OldX = X;
            OldY = Y;
            PreviousVertices = (Vector2[])Vertices.Clone();
            InterpolateTic = false;
        }
    }

    public readonly record struct TextureBrightness(bool Disabled, bool Fullbright);
    public readonly record struct FlatPosition(Layer? Weapon, Vector2 Offset, Vector2 Bob);
    public readonly record struct SpatialPosition(Layer? Weapon, Vector2 Offset, Vector3 Translation, Vector3 Rotation, Vector3 Pivot);
    public readonly record struct SpatialBob(Vector2 Offset, Vector3 Translation, Vector3 Rotation, Vector3 Pivot);

    public interface IHost
    {
        void SetBobMode(BobMode mode);
        double ModifyFraction(double fraction);
        double ModifyLayerFraction(Layer layer, double fraction);
        Vector2 InterpolateFlatBob(double fraction);
        (Vector3 Translation, Vector3 Rotation) InterpolateSpatialBob(double fraction);
        Layer? FindWeaponLayer();
        Vector3? GetWeaponBobPivot(object caller);
        TextureBrightness? FindFrameBrightness(int sprite, int frame);
    }

    public static bool IsBright(IHost host, Layer? layer, bool overrides)
    {
        if (layer?.StateFullbright is not bool fullbright)
            return false;

        TextureBrightness? texture = host.FindFrameBrightness(layer.Sprite, layer.Frame);
        return (fullbright || (overrides && texture?.Fullbright == true)) && texture?.Disabled != true;
    }

    public static FlatPosition GetWeaponPosition2D(IHost host, double fraction, bool smooth)
    {
        host.SetBobMode(BobMode.Flat);
        double bobFraction = VmPPSpriteWeaponBob.WeaponBobSmoothFrac(host.ModifyFraction(fraction), smooth);
        Vector2 bob = host.InterpolateFlatBob(bobFraction);
        Layer? weapon = host.FindWeaponLayer();
        return new FlatPosition(weapon, GetWeaponOffset(host, weapon, fraction), bob);
    }

    public static SpatialPosition GetWeaponPosition3D(IHost host, double fraction)
    {
        host.SetBobMode(BobMode.Spatial);
        (Vector3 translation, Vector3 rotation) = host.InterpolateSpatialBob(host.ModifyFraction(fraction));
        Layer? weapon = host.FindWeaponLayer();
        Vector2 offset = GetWeaponOffset(host, weapon, fraction);
        Vector3 pivot = weapon?.Caller is object caller ? host.GetWeaponBobPivot(caller) ?? Vector3.Zero : Vector3.Zero;
        return new SpatialPosition(weapon, offset, translation, rotation, pivot);
    }

    public static Vector2 BobWeapon2D(FlatPosition weapon, Layer layer, double fraction)
    {
        Vector2 offset = GetLayerOffset(layer, fraction);
        if ((layer.Flags & LayerFlags.AddBob) != 0)
        {
            Vector2 bob = weapon.Bob;
            if ((layer.Flags & LayerFlags.Mirror) != 0)
                bob.X = -bob.X;
            offset += bob;
        }
        return AddWeaponOffset(layer, offset, weapon.Offset);
    }

    public static SpatialBob BobWeapon3D(SpatialPosition weapon, Layer layer, double fraction)
    {
        Vector2 offset = AddWeaponOffset(layer, GetLayerOffset(layer, fraction), weapon.Offset);
        if ((layer.Flags & LayerFlags.AddBob) == 0)
            return new SpatialBob(offset, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        if ((layer.Flags & LayerFlags.Mirror) == 0)
            return new SpatialBob(offset, weapon.Translation, weapon.Rotation, weapon.Pivot);

        Vector3 mirror = new(-1, 1, 1);
        return new SpatialBob(offset, weapon.Translation * mirror, weapon.Rotation * mirror, weapon.Pivot * mirror);
    }

    private static Vector2 GetWeaponOffset(IHost host, Layer? weapon, double fraction)
    {
        if (weapon is null)
            return Vector2.Zero;
        if (weapon.FirstTic)
            return new Vector2((float)weapon.X, (float)weapon.Y);
        return InterpolateOffset(weapon, host.ModifyLayerFraction(weapon, fraction));
    }

    private static Vector2 GetLayerOffset(Layer layer, double fraction)
    {
        if (layer.FirstTic)
        {
            layer.FirstTic = false;
            layer.ResetInterpolation();
        }
        return InterpolateOffset(layer, fraction);
    }

    private static Vector2 InterpolateOffset(Layer layer, double fraction) =>
        new((float)(layer.OldX + (layer.X - layer.OldX) * fraction),
            (float)(layer.OldY + (layer.Y - layer.OldY) * fraction));

    private static Vector2 AddWeaponOffset(Layer layer, Vector2 offset, Vector2 weaponOffset) =>
        (layer.Flags & LayerFlags.AddWeapon) != 0 && layer.Id != VmPPSpriteOverlay.PspWeapon
            ? offset + weaponOffset
            : offset;
}
