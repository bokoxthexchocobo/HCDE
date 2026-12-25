namespace HCDE.Client;

/// <summary>Selects the software sprite column drawer and its blend state.</summary>
public sealed class VmSwSpriteStyle1481Slice(VmSwSpriteStyle1481Slice.Host host)
{
    public const int Opaque = 1 << 16;
    public enum Operation { None, Add, Subtract, ReverseSubtract, Fuzz, FuzzOrAdd, FuzzOrSubtract, FuzzOrReverseSubtract, Shadow }
    public enum Alpha { Zero, One, Source, InverseSource, SourceColor, InverseSourceColor,
        DestinationColor, InverseDestinationColor, Destination, InverseDestination }
    [Flags]
    public enum Flags { None = 0, TransSoulsAlpha = 1, AlphaOne = 2, RedIsAlpha = 4, FixedColor = 8,
        InvertSource = 16, InvertOverlay = 32, FadeToBlack = 64 }
    public enum BlendPrecision { Full, Reduced, Inverse }
    public enum Drawer
    {
        None, Fill, Draw, DrawTranslated, FillAdd, DrawAdd, DrawTranslatedAdd,
        FillAddClamp, DrawAddClamp, DrawAddClampTranslated, FillSubClamp, DrawSubClamp,
        DrawSubClampTranslated, FillReverseSubClamp, DrawReverseSubClamp, DrawReverseSubClampTranslated,
        Fuzz, Shaded, AddClampShaded
    }

    public readonly record struct Style(Operation Operation, Alpha Source, Alpha Destination, Flags Flags);
    public readonly record struct BlendTable(BlendPrecision Precision, int Index);
    public sealed record Translation(ReadOnlyMemory<byte> Remap, ReadOnlyMemory<uint> Palette);
    public sealed record Light(ReadOnlyMemory<byte>? BaseColormap, int ColormapNumber);

    public interface Host
    {
        bool DrawTranslucency { get; }
        bool Bgra { get; }
        float TransSouls { get; }
        int FixedLightLevel { get; }
        int FixedLightShade { get; }
        ReadOnlyMemory<byte>? FixedColormap { get; }
        ReadOnlyMemory<byte> IdentityColormap { get; }
        Style CheckFuzz(Style style);
        Translation? FindTranslation(int translation);
        ReadOnlyMemory<byte> GetShadeColormap(int index);
        byte PickFixedColor(int red6, int green6, int blue6);
        void SetLight(Light light);
        void SetLight(int visibility, int shade);
        void SetBaseColormap(ReadOnlyMemory<byte> colormap);
    }

    private static readonly Style Shaded = new(Operation.Add, Alpha.Source, Alpha.InverseSource,
        Flags.RedIsAlpha | Flags.FixedColor);
    private static readonly Style AddShaded = Shaded with { Destination = Alpha.One };
    private static readonly Style TranslucentStencil = Shaded with { Flags = Flags.FixedColor };

    public Drawer ColumnDrawer { get; private set; } = Drawer.Draw;
    public bool NeedsPalettedInput { get; private set; }
    public ReadOnlyMemory<byte>? IndexedTranslation { get; private set; }
    public ReadOnlyMemory<uint>? BgraTranslation { get; private set; }
    public BlendTable SourceBlend { get; private set; }
    public BlendTable DestinationBlend { get; private set; }
    public int SourceAlpha { get; private set; }
    public int DestinationAlpha { get; private set; }
    public byte ColorIndex { get; private set; }
    public uint ColorBgra { get; private set; }
    public uint SourceColorBgra { get; private set; }
    public uint PremultipliedSourceColor { get; private set; }

    public bool SetBlendFunc(Operation op, int foreground, int background, Flags flags)
    {
        var fixedColor = (flags & Flags.FixedColor) != 0;
        var translated = IndexedTranslation.HasValue || BgraTranslation.HasValue;
        var invert = (flags & Flags.InvertSource) != 0;
        if (!host.DrawTranslucency || (op == Operation.Add && foreground == Opaque && background == 0 && !invert))
        {
            Select(Drawer.Fill, Drawer.Draw, Drawer.DrawTranslated);
            return true;
        }

        var safeAdd = op == Operation.Add && foreground + background <= Opaque;
        SourceBlend = new(invert ? BlendPrecision.Inverse : safeAdd ? BlendPrecision.Full : BlendPrecision.Reduced,
            foreground >> 10);
        DestinationBlend = new(!invert && safeAdd ? BlendPrecision.Full : BlendPrecision.Reduced, background >> 10);
        SourceAlpha = foreground;
        DestinationAlpha = background;

        if ((op is Operation.Add or Operation.ReverseSubtract) && foreground == 0 && background == Opaque)
            return false;

        switch (op)
        {
            case Operation.Add when safeAdd:
                Select(Drawer.FillAdd, Drawer.DrawAdd, Drawer.DrawTranslatedAdd);
                return true;
            case Operation.Add:
                Select(Drawer.FillAddClamp, Drawer.DrawAddClamp, Drawer.DrawAddClampTranslated);
                return true;
            case Operation.Subtract:
                Select(Drawer.FillSubClamp, Drawer.DrawSubClamp, Drawer.DrawSubClampTranslated);
                return true;
            case Operation.ReverseSubtract:
                Select(Drawer.FillReverseSubClamp, Drawer.DrawReverseSubClamp, Drawer.DrawReverseSubClampTranslated);
                return true;
            default:
                return false;
        }

        void Select(Drawer fill, Drawer draw, Drawer translatedDraw)
        {
            ColumnDrawer = fixedColor ? fill : translated ? translatedDraw : draw;
            if (!fixedColor && translated)
                NeedsPalettedInput = true;
        }
    }

    public static int GetAlpha(Alpha type, int alpha) => type switch
    {
        Alpha.One => Opaque,
        Alpha.Source => alpha,
        Alpha.InverseSource => Opaque - alpha,
        _ => 0
    };

    public bool SetStyle(Style style, float alpha, int translation, uint color, Light light) =>
        SetStyle(style, (int)Math.Round((double)alpha * Opaque), translation, color, light);

    public bool SetStyle(Style style, int alpha, int translation, uint color, Light light)
    {
        if (light.BaseColormap.HasValue)
            host.SetLight(light);
        var shadedLight = light.ColormapNumber << 16;
        NeedsPalettedInput = false;
        style = host.CheckFuzz(style);
        if (style.Operation == Operation.Shadow)
        {
            style = TranslucentStencil;
            alpha = Opaque / 3;
            color = 0;
        }
        if ((style.Flags & Flags.TransSoulsAlpha) != 0)
            alpha = (int)(host.TransSouls * Opaque);
        else if ((style.Flags & Flags.AlphaOne) != 0)
            alpha = Opaque;
        else
            alpha = Math.Clamp(alpha, 0, Opaque);

        IndexedTranslation = null;
        BgraTranslation = null;
        if (translation != 0 && host.FindTranslation(translation) is { } table)
        {
            if (host.Bgra)
                BgraTranslation = table.Palette;
            else
                IndexedTranslation = table.Remap;
        }

        if (style.Operation == Operation.Fuzz)
        {
            ColumnDrawer = Drawer.Fuzz;
            return true;
        }
        if (style == Shaded || style == AddShaded)
        {
            alpha >>= 12;
            if (alpha == 0 || light.BaseColormap is not { } baseColormap)
                return false;

            ColumnDrawer = style == Shaded ? Drawer.Shaded : Drawer.AddClampShaded;
            NeedsPalettedInput = true;
            var fixedColormap = host.FixedColormap;
            ColorIndex = (fixedColormap ?? baseColormap).Span[(int)(color >> 24)];
            ColorBgra = color;
            var shade = shadedLight;
            if (host.FixedLightLevel >= 0 && !fixedColormap.HasValue && shade == 0)
                shade = host.FixedLightShade;
            host.SetBaseColormap(host.GetShadeColormap(16 - alpha));
            host.SetLight(0, shade);
            return true;
        }

        var foreground = GetAlpha(style.Source, alpha);
        var background = GetAlpha(style.Destination, alpha);
        if ((style.Flags & Flags.FixedColor) != 0)
        {
            var factor = (uint)(foreground >> 10);
            var red = (color >> 16) & 255;
            var green = (color >> 8) & 255;
            var blue = color & 255;
            ColorIndex = host.PickFixedColor((int)(red >> 2), (int)(green >> 2), (int)(blue >> 2));
            ColorBgra = color;
            if ((style.Flags & Flags.InvertSource) != 0)
            {
                red = 255 - red;
                green = 255 - green;
                blue = 255 - blue;
            }
            var opacity = (uint)Math.Clamp(foreground >> 8, 0, 255);
            SourceColorBgra = opacity << 24 | red << 16 | green << 8 | blue;
            PremultipliedSourceColor = ((red * factor >> 4) << 20 | (green * factor >> 4)
                | (blue * factor >> 4) << 10) & 0x3feffbff;
            host.SetBaseColormap(host.IdentityColormap);
            host.SetLight(0, 0);
        }
        return SetBlendFunc(style.Operation, foreground, background, style.Flags);
    }
}
