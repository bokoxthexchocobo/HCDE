using System.Runtime.InteropServices;
using RemapTable = HCDE.Client.VmTranslationTables1402Slice.RemapTable;
using PlayerTable = HCDE.Client.VmPlayerTranslation1403Slice.PlayerTable;

namespace HCDE.Client;

/// <summary>Palette initialization and translation ownership from palettecontainer.cpp.</summary>
public sealed class VmPaletteContainer1407Slice
{
    public interface IColorMatcher
    {
        void SetPalette(uint[] colors);
        void SetIndexMap(byte[]? indices);
        int Pick(int r, int g, int b);
    }

    public sealed class Entry
    {
        public RemapTable Colors { get; } = new();
        public int NumEntries { get; set; } = 256;
        public bool Inactive { get; set; }
        public uint Checksum { get; internal set; }
        public int Index { get; internal set; }

        public static Entry FromPlayerTable(PlayerTable source)
        {
            var entry = new Entry { Inactive = source.Inactive };
            source.Colors.Remap.CopyTo(entry.Colors.Remap, 0);
            source.Colors.Palette.CopyTo(entry.Colors.Palette, 0);
            return entry;
        }

        public PlayerTable ToPlayerTable()
        {
            if (NumEntries != 256) throw new NotSupportedException("Player tables require 256 entries.");
            var table = new PlayerTable { Inactive = Inactive };
            Colors.Remap.CopyTo(table.Colors.Remap, 0);
            Colors.Palette.CopyTo(table.Colors.Palette, 0);
            return table;
        }
    }

    private readonly IColorMatcher matcher;
    private readonly byte[] icePalette;
    private readonly List<Entry> unique = [];
    private readonly List<List<Entry?>> slots = [];
    public uint[] BaseColors { get; } = new uint[256];
    public uint[] RawColors { get; } = new uint[256];
    public byte[] Remap { get; } = new byte[256];
    public byte[] GrayMap { get; } = new byte[256];
    public Entry GrayRamp { get; } = new();
    public Entry GrayscaleMap { get; } = new();
    public Entry IceMap { get; } = new();
    public int WhiteIndex { get; private set; }
    public int BlackIndex { get; private set; }
    public bool HasGlobalBrightmap { get; set; }
    public IReadOnlyList<Entry> Unique => unique.AsReadOnly();

    public VmPaletteContainer1407Slice(IColorMatcher matcher, ReadOnlySpan<byte> icePalette)
    {
        ArgumentNullException.ThrowIfNull(matcher);
        if (icePalette.Length != 48) throw new ArgumentException("16 RGB ice colors required.", nameof(icePalette));
        this.matcher = matcher;
        this.icePalette = icePalette.ToArray();
    }

    public void Init(int numSlots, byte[]? indexMap = null)
    {
        if (indexMap is not null && indexMap.Length != 256) throw new ArgumentException("256 indices required.", nameof(indexMap));
        Clear();
        HasGlobalBrightmap = false;
        for (var i = 0; i < Math.Max(1, numSlots); i++) slots.Add([]);
        var identity = new Entry { Inactive = true };
        for (var i = 0; i < 256; i++)
        {
            identity.Colors.Remap[i] = (byte)i;
            identity.Colors.Palette[i] = i == 0 ? BaseColors[i] : BaseColors[i] | 0xff000000u;
        }
        StoreTranslation(0, identity);
        matcher.SetPalette(BaseColors);
        matcher.SetIndexMap(indexMap?.ToArray());
    }

    public void SetPalette(ReadOnlySpan<byte> colors, int transparentIndex = -1)
    {
        if (colors.Length < 768) throw new ArgumentException("256 RGB colors required.", nameof(colors));
        if (unique.Count == 0) throw new InvalidOperationException("Initialize the palette container first.");
        var identity = unique[0];
        for (var i = 0; i < 256; i++)
        {
            var color = Pack(255, colors[i * 3], colors[i * 3 + 1], colors[i * 3 + 2]);
            identity.Colors.Palette[i] = BaseColors[i] = RawColors[i] = color;
            identity.Colors.Remap[i] = Remap[i] = (byte)i;
        }
        if ((uint)transparentIndex < 256) identity.Colors.Palette[transparentIndex] = BaseColors[transparentIndex] = 0;
        identity.Checksum = Checksum(identity);
        WhiteIndex = VmPaletteBestColor.BestColor(RawColors, 255, 255, 255, 0, 255);
        BlackIndex = VmPaletteBestColor.BestColor(RawColors, 0, 0, 0, 0, 255);
        GrayRamp.Colors.Remap[0] = GrayscaleMap.Colors.Remap[0] = IceMap.Colors.Remap[0] = 0;
        GrayRamp.Colors.Palette[0] = GrayscaleMap.Colors.Palette[0] = IceMap.Colors.Palette[0] = 0;
        for (var i = 1; i < 256; i++)
        {
            GrayRamp.Colors.Remap[i] = (byte)i;
            GrayRamp.Colors.Palette[i] = Pack(255, i, i, i);
            var color = BaseColors[i];
            var value = (int)((((color >> 16) & 255) * 77 + ((color >> 8) & 255) * 143 + (color & 255) * 37) >> 8);
            GrayscaleMap.Colors.Remap[i] = (byte)value;
            GrayscaleMap.Colors.Palette[i] = Pack(255, value, value, value);
        }
        for (var i = 0; i < 256; i++) GrayMap[i] = Pick(i, i, i);
        var iceRemap = new byte[16];
        for (var i = 0; i < 16; i++) iceRemap[i] = Pick(icePalette[i * 3], icePalette[i * 3 + 1], icePalette[i * 3 + 2]);
        for (var i = 1; i < 256; i++)
        {
            var color = BaseColors[i];
            var value = (int)((((color >> 16) & 255) * 77 + ((color >> 8) & 255) * 143 + (color & 255) * 37) >> 12);
            IceMap.Colors.Remap[i] = iceRemap[value];
            IceMap.Colors.Palette[i] = Pack(255, icePalette[value * 3], icePalette[value * 3 + 1], icePalette[value * 3 + 2]);
        }
    }

    public void Clear() { unique.Clear(); slots.Clear(); }

    public Entry AddRemap(Entry? entry)
    {
        if (entry is null) return unique[0];
        if ((uint)entry.NumEntries > 256) throw new ArgumentOutOfRangeException(nameof(entry));
        entry.Checksum = Checksum(entry);
        foreach (var existing in unique)
            if (existing.Checksum == entry.Checksum && existing.NumEntries == entry.NumEntries
                && existing.Inactive == entry.Inactive && Equal(existing, entry)) return existing;
        var copy = new Entry { Inactive = entry.Inactive };
        entry.Colors.Remap.CopyTo(copy.Colors.Remap, 0);
        entry.Colors.Palette.CopyTo(copy.Colors.Palette, 0);
        copy.NumEntries = entry.NumEntries;
        copy.Checksum = entry.Checksum;
        copy.Index = unique.Count;
        unique.Add(copy);
        return copy;
    }

    public void UpdateTranslation(int id, Entry? entry) => Set(id, AddRemap(entry));

    public int AddTranslation(int slot, params Entry?[] entries)
    {
        var target = Slot(slot);
        if (target.Count + (long)entries.Length > 65536) throw new InvalidOperationException("Translation index overflow.");
        var id = 0;
        foreach (var entry in entries) { id = target.Count; target.Add(AddRemap(entry)); }
        return (slot << 16) | id;
    }

    public void CopyTranslation(int destination, int source) => Set(destination, TranslationToTable(source));

    public Entry? TranslationToTable(int id)
    {
        if (id > 0 && (id & (1 << 30)) != 0) return null;
        var type = (id >> 16) & 255;
        var index = id & 65535;
        if (type >= slots.Count || index >= slots[type].Count) return unique[0];
        return slots[type][index];
    }

    public int StoreTranslation(int slot, Entry entry)
    {
        var target = Slot(slot);
        for (var i = 0; i < target.Count; i++)
            if (target[i] is { } previous && Equal(previous, entry)) return (slot << 16) | i;
        if (target.Count >= 65535) throw new InvalidOperationException("Too many DECORATE translations");
        return AddTranslation(slot, entry);
    }

    public void ClearTranslationSlot(int slot) => Slot(slot).Clear();
    public int NumTranslations(int slot) => Slot(slot).Count;

    private List<Entry?> Slot(int slot)
    {
        if ((uint)slot >= slots.Count) throw new ArgumentOutOfRangeException(nameof(slot));
        return slots[slot];
    }

    private void Set(int id, Entry? entry)
    {
        var target = Slot((id >> 16) & 255);
        var index = id & 65535;
        while (target.Count <= index) target.Add(null);
        target[index] = entry;
    }

    private byte Pick(int r, int g, int b)
    {
        var index = matcher.Pick(r, g, b);
        if ((uint)index >= 256) throw new InvalidOperationException("Invalid matched palette index.");
        return (byte)index;
    }

    private static uint Pack(int a, int r, int g, int b) => ((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
    private static uint Checksum(Entry entry) => VmNativeCrc32.Calc(MemoryMarshal.AsBytes(entry.Colors.Palette.AsSpan()));
    private static bool Equal(Entry first, Entry second) =>
        VmRemapParser1406Slice.TablesEqual(first.Colors, second.Colors, first.NumEntries, second.NumEntries);
}
