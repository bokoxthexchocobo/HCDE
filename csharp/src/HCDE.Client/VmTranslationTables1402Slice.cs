namespace HCDE.Client;

/// <summary>Standard/player table initialization and blood translations from r_translate.cpp.</summary>
public sealed class VmTranslationTables1402Slice
{
    public const int Players = 1, PlayersExtra = 2, Standard = 3, PlayerCorpses = 6, Blood = 8, RainPillar = 9;
    public const int MaxBloodColors = 65535;

    public sealed class RemapTable
    {
        public byte[] Remap { get; } = new byte[256];
        public uint[] Palette { get; } = new uint[256];

        public RemapTable Clone()
        {
            var copy = new RemapTable();
            Remap.CopyTo(copy.Remap, 0);
            Palette.CopyTo(copy.Palette, 0);
            return copy;
        }
    }

    private readonly uint[] baseColors;
    private readonly RemapTable iceMap;
    private readonly Func<int, int, int, int> pickColor;
    private readonly Dictionary<int, List<RemapTable>> slots = [];
    private readonly List<uint> bloodColors = [];

    public VmTranslationTables1402Slice(ReadOnlySpan<uint> palette, RemapTable ice,
        Func<int, int, int, int> colorMatcher)
    {
        if (palette.Length != 256) throw new ArgumentException("256 palette entries are required.", nameof(palette));
        ArgumentNullException.ThrowIfNull(ice);
        ArgumentNullException.ThrowIfNull(colorMatcher);
        baseColors = palette.ToArray();
        iceMap = ice.Clone();
        pickColor = colorMatcher;
    }

    public IReadOnlyList<RemapTable> GetTranslations(int slot) =>
        slots.TryGetValue(slot, out var tables) ? tables.AsReadOnly() : Array.Empty<RemapTable>();

    public void Initialize(int gameType)
    {
        for (var i = 0; i < 64; i++)
        {
            Store(Players, Identity());
            Store(PlayersExtra, Identity());
            Store(RainPillar, Identity());
        }
        Store(Players, Identity());
        var standard = Enumerable.Range(0, 8).Select(_ => Identity()).ToArray();
        for (var i = 0; i < 32; i++) Store(PlayerCorpses, Identity());
        if ((gameType & VmAmMapPaletteInit1125Slice.GameDoomChex) != 0)
        {
            for (var i = 0x70; i < 0x80; i++)
            {
                Set(standard[0], i, 0x60 + (i & 15));
                Set(standard[1], i, 0x40 + (i & 15));
                Set(standard[2], i, 0x20 + (i & 15));
            }
        }
        else if (gameType == VmAmMapPaletteInit1125Slice.GameHeretic)
        {
            for (var i = 225; i <= 240; i++)
            {
                Set(standard[0], i, 114 + i - 225);
                Set(standard[1], i, 145 + i - 225);
                Set(standard[2], i, 190 + i - 225);
            }
        }
        else if (gameType == VmAmMapPaletteInit1125Slice.GameStrife)
        {
            for (var i = 0x20; i <= 0x3f; i++)
                for (var table = 0; table < 7; table++)
                    standard[table].Remap[i] = (byte)(table is 2 or 3 ? 0xd0 + (i & 15) : i - 0x20);
            for (var i = 0x50; i <= 0x5f; i++)
            {
                standard[4].Remap[i] = (byte)(0x80 + (i & 15));
                standard[5].Remap[i] = (byte)(0x10 + (i & 15));
                standard[6].Remap[i] = (byte)(0x40 + (i & 15));
            }
            int[] ramps = [0x40, 0xb0, 0x10, 0x30, 0x50, 0x60, 0x90];
            for (var i = 0x80; i <= 0x8f; i++)
                for (var table = 0; table < 7; table++) standard[table].Remap[i] = (byte)(ramps[table] + (i & 15));
            for (var i = 0xc0; i <= 0xdf; i++)
            {
                var upper = i >= 0xd0;
                standard[4].Remap[i] = (byte)((upper ? 0xb0 : 0xa0) + (i & 15));
                standard[5].Remap[i] = (byte)((upper ? 0x30 : 0x20) + (i & 15));
                standard[6].Remap[i] = (byte)((upper ? 0x10 : 0) + (i & 15));
            }
            standard[6].Remap[0xc0] = 1;
            for (var i = 0xf1; i <= 0xf6; i++) standard[0].Remap[i] = (byte)(0xdf + (i & 15));
            for (var i = 0xf7; i <= 0xfb; i++) standard[0].Remap[i] = (byte)(i - 6);
            for (var table = 0; table < 7; table++)
                for (var i = 0x20; i <= 0xfb; i++)
                    standard[table].Palette[i] = baseColors[standard[table].Remap[i]] | 0xff000000u;
        }
        standard[7] = iceMap.Clone();
        foreach (var table in standard) Store(Standard, table);
    }

    public int CreateBloodTranslation(uint color)
    {
        if (bloodColors.Count == 0)
        {
            Store(Blood, Identity());
            bloodColors.Add(0);
        }
        for (var i = 1; i < bloodColors.Count; i++)
            if ((bloodColors[i] & 0xffffff) == (color & 0xffffff)) return (Blood << 16) | i;
        if (bloodColors.Count >= MaxBloodColors) throw new InvalidOperationException("Too many blood colors");
        var table = new RemapTable();
        for (var i = 1; i < 256; i++)
        {
            var source = baseColors[i];
            var brightness = Math.Max((int)((source >> 16) & 255), Math.Max((int)((source >> 8) & 255), (int)(source & 255)));
            var r = (int)((color >> 16) & 255) * brightness / 255;
            var g = (int)((color >> 8) & 255) * brightness / 255;
            var b = (int)(color & 255) * brightness / 255;
            var index = pickColor(r, g, b);
            if ((uint)index >= 256) throw new InvalidOperationException("Color matcher returned an invalid palette index.");
            table.Remap[i] = (byte)index;
            table.Palette[i] = 0xff000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
        }
        Store(Blood, table);
        var id = (Blood << 16) | bloodColors.Count;
        bloodColors.Add(color);
        return id;
    }

    private RemapTable Identity()
    {
        var table = new RemapTable();
        for (var i = 0; i < 256; i++)
        {
            table.Remap[i] = (byte)i;
            table.Palette[i] = i == 0 ? baseColors[i] : baseColors[i] | 0xff000000u;
        }
        return table;
    }

    private void Set(RemapTable table, int index, int target)
    {
        table.Remap[index] = (byte)target;
        table.Palette[index] = baseColors[target] | 0xff000000u;
    }

    private void Store(int slot, RemapTable table)
    {
        if (!slots.TryGetValue(slot, out var tables)) slots.Add(slot, tables = []);
        tables.Add(table);
    }
}
