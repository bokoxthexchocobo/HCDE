using RemapTable = HCDE.Client.VmTranslationTables1402Slice.RemapTable;

namespace HCDE.Client;

/// <summary>Player, rain-pillar and lifegem recoloring from r_translate.cpp.</summary>
public sealed class VmPlayerTranslation1403Slice
{
    public sealed class PlayerTable
    {
        public RemapTable Colors { get; } = new();
        public bool Inactive { get; set; }
    }

    public sealed record Skin(byte Start, byte End, bool OtherGame, string SpriteName, RemapTable? OtherGameMap = null);
    public sealed record ColorRange(byte Start, byte End, byte First, byte Last);
    public sealed record ColorSet(byte First, byte Last, IReadOnlyList<ColorRange> Extra, byte[]? Lump = null);
    private readonly uint[] palette;
    private readonly byte[] paletteRemap;
    private readonly Func<int, int, int, int> match;

    public VmPlayerTranslation1403Slice(ReadOnlySpan<uint> baseColors, ReadOnlySpan<byte> remap,
        Func<int, int, int, int> colorMatcher)
    {
        if (baseColors.Length != 256 || remap.Length != 256) throw new ArgumentException("256 palette and remap entries are required.");
        ArgumentNullException.ThrowIfNull(colorMatcher);
        palette = baseColors.ToArray();
        paletteRemap = remap.ToArray();
        match = colorMatcher;
    }

    public void Create(int gameType, float hue, float saturation, float value, ColorSet? colorSet,
        Skin skin, PlayerTable table, PlayerTable? alternate = null, PlayerTable? pillar = null)
    {
        if (!float.IsFinite(hue) || !float.IsFinite(saturation) || !float.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(hue), "HSV values must be finite.");
        if (skin.Start > skin.End) throw new ArgumentException("Skin color range is reversed.", nameof(skin));
        if (skin.OtherGame && skin.OtherGameMap is null) throw new ArgumentException("Foreign skins require a palette map.", nameof(skin));
        if (gameType == 2 && alternate is not null && pillar is null)
            throw new ArgumentException("Heretic alternate colors require a rain-pillar table.", nameof(pillar));
        if (alternate is not null) Identity(alternate);
        if (pillar is not null) Identity(pillar);
        if (skin.OtherGame)
        {
            skin.OtherGameMap!.Remap.CopyTo(table.Colors.Remap, 0);
            skin.OtherGameMap.Palette.CopyTo(table.Colors.Palette, 0);
        }
        else Identity(table);
        for (var i = 1; i < 256; i++) table.Colors.Palette[i] |= 0xff000000u;
        if (skin.Start == 0 && skin.End == 0)
        {
            table.Inactive = true;
            return;
        }
        table.Inactive = false;
        var start = (int)skin.Start;
        var end = (int)skin.End;
        var range = (float)(end - start + 1);
        var baseS = saturation;
        var baseV = value;
        if (colorSet?.Lump is { Length: < 256 }) colorSet = null;
        if (colorSet is not null)
        {
            var identity = true;
            if (colorSet.Lump is null)
            {
                identity &= SetRange(table, start, end, colorSet.First, colorSet.Last);
                foreach (var extra in colorSet.Extra) identity &= SetRange(table, extra.Start, extra.End, extra.First, extra.Last);
            }
            else
            {
                for (var i = start; i <= end; i++)
                {
                    var source = colorSet.Lump[i];
                    SetIndex(table, i, paletteRemap[source]);
                    identity &= source == i;
                }
            }
            table.Inactive = identity;
        }
        else if ((gameType & (VmAmMapPaletteInit1125Slice.GameDoomChex | VmAmMapPaletteInit1125Slice.GameStrife)) != 0)
        {
            saturation -= 0.23f;
            value += 0.1f;
            var sDelta = 0.23f / range;
            var vDelta = -0.94112f / range;
            for (var i = start; i <= end; i++)
            {
                SetHsv(table, i, hue, Math.Clamp(saturation, 0, 1), Math.Clamp(value, 0, 1));
                saturation += sDelta;
                value += vDelta;
            }
        }
        else if (gameType == 2)
        {
            var delta = 0.418916f / range;
            for (var i = start; i <= end; i++)
                SetHsv(table, i, hue, saturation, Math.Clamp(delta * (i - start) + baseV - 0.2352937f, 0, 1));
        }
        else if (gameType == 4)
        {
            if (skin.SpriteName.StartsWith("PLAY", StringComparison.Ordinal))
            {
                float[] brightness = [0.28f, 0.32f, 0.38f, 0.42f, 0.47f, 0.5f, 0.58f, 0.71f, 0.83f];
                for (var i = start; i <= end; i++) SetHsv(table, i, hue, saturation, brightness[(i - start) * 9 / (int)range] * baseV);
            }
            else
            {
                // Native's 18-element saturation initializer leaves the final element zero.
                float[] sat = [0.95f, 0.96f, 0.89f, 0.97f, 0.97f, 1, 1, 1, 0.97f, 0.99f, 0.87f, 0.77f, 0.69f, 0.62f, 0.57f, 0.47f, 0.43f, 0];
                float[] val = [0.16f, 0.19f, 0.22f, 0.25f, 0.31f, 0.35f, 0.38f, 0.41f, 0.47f, 0.54f, 0.60f, 0.65f, 0.71f, 0.77f, 0.83f, 0.89f, 0.94f, 1];
                for (var i = start; i <= end; i++)
                {
                    var index = (i - start) * 18 / (int)range;
                    SetHsv(table, i, hue, sat[index] * baseS, val[index] * baseV);
                }
            }
        }
        if (alternate is null) return;
        if (gameType == 2)
        {
            baseS = Math.Min(baseS * 1.3f, 1);
            baseV = Math.Min(baseV * 1.3f, 1);
            for (var i = 145; i <= 168; i++)
            {
                var s = Math.Min(baseS, 0.8965f - 0.0962f * (i - 161));
                var v = Math.Min(1, (0.2102f + 0.0489f * (i - 144)) * baseV);
                SetHsv(alternate, i, hue, s, v);
                SetPillarRemap(pillar!, i, hue, s, v);
            }
        }
        else if (gameType == 4)
        {
            if (colorSet is not null && start == 164 && end == 185)
            {
                table.Colors.Remap.CopyTo(alternate.Colors.Remap, 0);
                table.Colors.Palette.CopyTo(alternate.Colors.Palette, 0);
                alternate.Inactive = table.Inactive;
            }
            else
                for (var i = 164; i <= 185; i++)
                {
                    var hsv = BaseHsv(i);
                    SetHsv(alternate, i, hue, hsv.S * baseS, hsv.V * baseV);
                }
        }
    }

    public bool SetRange(PlayerTable table, int start, int end, int first, int last)
    {
        if ((uint)start >= 256 || (uint)end >= 256 || (uint)first >= 256 || (uint)last >= 256 || start > end)
            throw new ArgumentOutOfRangeException(nameof(start), "Palette ranges must be ordered byte indices.");
        var identity = true;
        for (var i = start; i <= end; i++)
        {
            var source = start == end ? (first + last) / 2 : first + (last - first) * (i - start) / (end - start);
            SetIndex(table, i, paletteRemap[source]);
            identity &= source == i;
        }
        return identity;
    }

    public void SetPillarRemap(PlayerTable table, int index, float hue, float saturation, float value) =>
        SetHsv(table, index, hue, saturation, value * 0.2f + BaseHsv(index).V * 0.8f);

    private (float H, float S, float V) BaseHsv(int index)
    {
        var color = palette[index];
        return VmPalette1395Slice.RgbToHsv(((color >> 16) & 255) / 255f, ((color >> 8) & 255) / 255f, (color & 255) / 255f);
    }

    private void SetHsv(PlayerTable table, int index, float hue, float saturation, float value)
    {
        var rgb = VmAmMapPlayerArrow1140Slice.HsvToRgb(hue, saturation, value);
        SetRemap(table, index, rgb.R, rgb.G, rgb.B);
    }

    public void SetRemap(PlayerTable table, int index, float r, float g, float b)
    {
        if ((uint)index >= 256) throw new ArgumentOutOfRangeException(nameof(index));
        if (!float.IsFinite(r) || !float.IsFinite(g) || !float.IsFinite(b)) throw new ArgumentOutOfRangeException(nameof(r));
        var red = VmAmMapPlayerArrow1140Slice.ScaleByte(r);
        var green = VmAmMapPlayerArrow1140Slice.ScaleByte(g);
        var blue = VmAmMapPlayerArrow1140Slice.ScaleByte(b);
        var picked = match(red, green, blue);
        if ((uint)picked >= 256) throw new InvalidOperationException("Color matcher returned an invalid palette index.");
        table.Colors.Remap[index] = (byte)picked;
        table.Colors.Palette[index] = 0xff000000u | ((uint)red << 16) | ((uint)green << 8) | blue;
    }

    private void SetIndex(PlayerTable table, int index, byte target)
    {
        table.Colors.Remap[index] = target;
        table.Colors.Palette[index] = palette[target] | 0xff000000u;
    }

    private void Identity(PlayerTable table)
    {
        for (var i = 0; i < 256; i++)
        {
            table.Colors.Remap[i] = (byte)i;
            table.Colors.Palette[i] = i == 0 ? palette[i] : palette[i] | 0xff000000u;
        }
    }
}
