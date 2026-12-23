namespace HCDE.Client;

/// <summary>Character drawing and shared text layout from common/2d/v_drawtext.cpp.</summary>
public static class VmDrawText1413Slice
{
    public const int NativePalette = -1, UndefinedColor = -1;
    public const int Untranslated = VmVFontLuminosity1061Slice.UntranslatedTableIndex;
    public enum Monospacing { Off, CellLeft, CellCenter, CellRight }
    public sealed record Texture(int Id, int Width, int Height, double Left, double Top);
    public sealed record Glyph(Texture? Picture, int Advance);
    public readonly record struct Translation(int Id, uint Color);
    public sealed record Font(int Height, int Kerning, Func<int, int, Glyph> GetChar, Func<int, Translation> GetTranslation);
    public sealed record Parameters
    {
        public int ScaleX { get; set; } = 1;
        public int ScaleY { get; set; } = 1;
        public double PatchScaleX { get; set; } = 1;
        public double PatchScaleY { get; set; } = 1;
        public int CellX { get; set; }
        public int CellY { get; set; }
        public Monospacing Monospace { get; set; }
        public int Spacing { get; set; }
        public int MaxStringLength { get; set; } = int.MaxValue;
        public int TranslationId { get; set; }
        public uint Color { get; set; } = 0xffffffff;
        public double X { get; set; }
        public double Y { get; set; }
        public double DestWidth { get; set; }
        public double DestHeight { get; set; }
        public double Left { get; set; }
    }
    public sealed class TagArguments(IReadOnlyList<int> values)
    {
        public int Position { get; private set; }
        public int Remaining => values.Count - Position;
        public int ReadInt()
        {
            if (Position >= values.Count) throw new InvalidOperationException("Missing VM draw tag.");
            return values[Position++];
        }
    }
    public sealed record DrawCall(Texture Picture, Parameters Parameters);
    public delegate bool ParseTags(Texture picture, double x, double y, int firstTag, TagArguments args, Parameters parameters);
    public sealed record Host(int NumTextColors, ParseTags ParseDrawTags,
        Action<Texture, double, double, Parameters> SetTextureParameters, Action<DrawCall> AddTexture);

    public readonly record struct ParsedColor(int Color, int Consumed);
    public abstract class TextInput
    {
        internal abstract int Read(ref int offset);
        internal abstract int ParseColor(ref int offset, int normal, int bold);
    }
    public sealed class ByteText(ReadOnlyMemory<byte> data, Func<ReadOnlyMemory<byte>, int, int, ParsedColor> parseColor) : TextInput
    {
        internal override int Read(ref int offset)
        {
            var remaining = data.Span[offset..];
            var size = remaining.Length;
            var codepoint = VmUtf8MixedEncoding.GetCharFromString(ref remaining);
            offset += size - remaining.Length;
            return codepoint;
        }
        internal override int ParseColor(ref int offset, int normal, int bold)
        {
            var remaining = data[offset..];
            var result = parseColor(remaining, normal, bold);
            if ((uint)result.Consumed > remaining.Length) throw new InvalidOperationException("Color parser consumed beyond the text.");
            offset += result.Consumed;
            return result.Color;
        }
    }
    public sealed class WideText(ReadOnlyMemory<uint> data) : TextInput
    {
        internal override int Read(ref int offset) => offset < data.Length ? unchecked((int)data.Span[offset++]) : 0;
        internal override int ParseColor(ref int offset, int normal, int bold) => Untranslated;
    }

    public static void DrawChar(Host host, Font? font, int normalColor, double x, double y, int character, int firstTag, TagArguments tags) =>
        DrawCharacter(host, font, normalColor, x, y, character, () => firstTag, tags);

    public static void DrawCharVm(Host host, Font? font, int normalColor, double x, double y, int character, TagArguments tags) =>
        DrawCharacter(host, font, normalColor, x, y, character, tags.ReadInt, tags);

    private static void DrawCharacter(Host host, Font? font, int normalColor, double x, double y, int character, Func<int> firstTag, TagArguments tags)
    {
        if (font is null) return;
        if (normalColor >= host.NumTextColors) normalColor = Untranslated;
        var glyph = font.GetChar(character, normalColor);
        if (glyph.Picture is not { } picture) return;
        var parameters = new Parameters();
        if (!host.ParseDrawTags(picture, x, y, firstTag(), tags, parameters)) return;
        var paletteTranslation = normalColor == NativePalette && parameters.TranslationId != 0;
        uint color = 0xffffffff;
        if (!paletteTranslation)
        {
            var translation = font.GetTranslation(normalColor);
            parameters.TranslationId = translation.Id;
            color = translation.Color;
        }
        parameters.Color = MultiplyColor(color, parameters.Color, true);
        host.AddTexture(new(picture, parameters with { }));
    }

    public static void DrawTextCommon(Host host, Font font, int normalColor, double x, double y, TextInput text, Parameters parameters)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(text);
        var scaleX = parameters.ScaleX * parameters.PatchScaleX;
        var scaleY = parameters.ScaleY * parameters.PatchScaleY;
        if (parameters.CellY == 0) parameters.CellY = font.Height + 1;
        parameters.CellY = (int)(parameters.CellY * scaleY);
        var paletteTranslation = normalColor == NativePalette && parameters.TranslationId != 0;
        if (normalColor >= host.NumTextColors) normalColor = Untranslated;
        var boldColor = normalColor != 0 ? normalColor - 1 : host.NumTextColors - 1;
        var originalColor = parameters.Color;
        uint color = 0xffffffff;
        var translationId = -1;
        if (!paletteTranslation)
        {
            var translation = font.GetTranslation(normalColor);
            translationId = translation.Id;
            color = translation.Color;
        }
        parameters.Color = MultiplyColor(color, originalColor, false);
        var cx = x;
        var cy = y;
        if (parameters.Monospace == Monospacing.CellCenter) cx += parameters.Spacing / 2;
        else if (parameters.Monospace == Monospacing.CellRight) cx += parameters.Spacing;
        var currentColor = normalColor;
        var offset = 0;
        while (offset < parameters.MaxStringLength)
        {
            var character = text.Read(ref offset);
            if (character == 0) break;
            if (character == VmSbarinfoDrawString1071Slice.TextColorEscape)
            {
                var newColor = text.ParseColor(ref offset, normalColor, boldColor);
                if (newColor != UndefinedColor)
                {
                    var translation = font.GetTranslation(newColor);
                    translationId = translation.Id;
                    color = translation.Color;
                    parameters.Color = MultiplyColor(color, originalColor, false);
                    currentColor = newColor;
                }
                continue;
            }
            if (character == '\n')
            {
                cx = x;
                cy += parameters.CellY;
                continue;
            }
            var glyph = font.GetChar(character, currentColor);
            var width = glyph.Advance;
            if (glyph.Picture is { } picture)
            {
                if (!paletteTranslation) parameters.TranslationId = translationId;
                host.SetTextureParameters(picture, cx, cy, parameters);
                if (parameters.CellX != 0)
                {
                    width = parameters.CellX;
                    parameters.DestWidth = parameters.CellX;
                    parameters.DestHeight = parameters.CellY;
                }
                if (parameters.Monospace == Monospacing.CellLeft) parameters.Left = 0;
                else if (parameters.Monospace == Monospacing.CellCenter) parameters.Left = width / 2.0;
                else if (parameters.Monospace == Monospacing.CellRight) parameters.Left = width;
                host.AddTexture(new(picture, parameters with { }));
            }
            cx += parameters.Monospace == Monospacing.Off ? (width + font.Kerning + parameters.Spacing) * scaleX : parameters.Spacing * scaleX;
        }
    }

    private static uint MultiplyColor(uint color, uint original, bool multiplyAlpha)
    {
        var alpha = multiplyAlpha ? (color >> 24) * (original >> 24) / 255 : original >> 24;
        var red = (color >> 16 & 255) * (original >> 16 & 255) / 255;
        var green = (color >> 8 & 255) * (original >> 8 & 255) / 255;
        var blue = (color & 255) * (original & 255) / 255;
        return alpha << 24 | red << 16 | green << 8 | blue;
    }
}
