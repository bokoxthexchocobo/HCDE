using Dynamic = HCDE.Client.VmSwDynamicColormap1476Slice;

namespace HCDE.Client;

/// <summary>Loads, remaps, and installs software renderer colormaps.</summary>
public sealed class VmSwColormapSetup1477Slice
{
    private const int MapLength = Dynamic.ShadeCount * Dynamic.PaletteSize;
    private readonly Resources _resources;
    private readonly byte[] _remap;
    private readonly IReadOnlyList<FakeColormap> _fakeColormaps;
    private byte[]? _realMaps;
    private byte[]? _fullbrightMaps;

    public sealed record FakeColormap(string Name, int Lump);

    public interface Resources
    {
        int FindColormap(string fullName);
        int FindGlobal(string name);
        bool HasFullName(string name);
        int GetLumpLength(int index);
        ReadOnlyMemory<byte> ReadLump(int index);
        void NotifyGeneratedColormap();
    }

    public VmSwColormapSetup1477Slice(Resources resources, Dynamic lighting, ReadOnlySpan<byte> remap,
        IReadOnlyList<FakeColormap> fakeColormaps)
    {
        if (remap.Length != Dynamic.PaletteSize)
            throw new ArgumentException("Palette remap must contain 256 entries.", nameof(remap));
        if (fakeColormaps.Count == 0)
            throw new ArgumentException("The default colormap descriptor is required.", nameof(fakeColormaps));

        _resources = resources;
        Lighting = lighting;
        _remap = remap.ToArray();
        _fakeColormaps = fakeColormaps.ToArray();
    }

    public Dynamic Lighting { get; }
    public Dynamic.Table FullNormal { get; private set; } = new(0x00ffffff, 0, 0, null);
    public bool NormalHasFixedLights { get; private set; }
    public IReadOnlyList<ReadOnlyMemory<byte>> SpecialColormaps { get; private set; } = [];

    public static bool HasFixedLights(ReadOnlySpan<byte> colormaps)
    {
        if (colormaps.Length < MapLength)
            throw new ArgumentException("A complete shade table is required.", nameof(colormaps));

        var last = colormaps.Slice(MapLength - Dynamic.PaletteSize, Dynamic.PaletteSize);
        Span<byte> frequencies = stackalloc byte[Dynamic.PaletteSize];
        frequencies.Clear();
        foreach (var index in last)
            frequencies[index] = unchecked((byte)(frequencies[index] + 1));

        for (var index = Dynamic.PaletteSize - 1; index >= 0; index--)
        {
            var color = last[index];
            if (frequencies[color] > 10)
                continue;

            var shade = 0;
            while (shade < Dynamic.ShadeCount - 1 && colormaps[shade * Dynamic.PaletteSize + index] == color)
                shade++;
            if (shade == Dynamic.ShadeCount - 1)
                return true;
        }
        return false;
    }

    public void SetDefaultColormap(string name)
    {
        if (ShortNameEquals(_fakeColormaps[0].Name, name))
            return;

        var current = _realMaps ?? throw new InvalidOperationException("Software colormaps have not been initialized.");
        var maps = (Lighting.Normal.Current.Maps ?? current.AsMemory()).ToArray();
        WriteDefaultColormap(name, maps);
        _realMaps = maps;
        Lighting.Normal.InstallMaps(maps);
    }

    private void WriteDefaultColormap(string name, byte[] maps)
    {
        var lump = _resources.FindColormap(name);
        if (lump < 0)
            lump = _resources.FindGlobal(name);
        if (lump < 0 || _resources.HasFullName("palette.dat") || _resources.HasFullName("blood.pal"))
        {
            _resources.NotifyGeneratedColormap();
            var generated = new Dynamic.Colormap(Lighting, new(0x00ffffff, 0, 0, new byte[MapLength]));
            generated.BuildLights();
            generated.Current.Maps!.Value.Span.CopyTo(maps);
        }
        else
        {
            var source = _resources.ReadLump(lump).Span;
            if (source.Length < MapLength)
                throw new InvalidDataException("The default colormap lump is missing shade rows.");
            Remap(source, maps, reserveZero: false);
        }
    }

    private byte[] InitBoomColormaps()
    {
        var maps = new byte[checked(MapLength * _fakeColormaps.Count)];
        if (!ShortNameEquals(_fakeColormaps[0].Name, "COLORMAP"))
            WriteDefaultColormap("COLORMAP", maps);
        for (var index = 1; index < _fakeColormaps.Count; index++)
        {
            var lump = _fakeColormaps[index].Lump;
            if (_resources.GetLumpLength(lump) >= MapLength + Dynamic.PaletteSize)
                Remap(_resources.ReadLump(lump).Span, maps.AsSpan(index * MapLength, MapLength), reserveZero: true);
        }
        return maps;
    }

    public void Deinitialize()
    {
        Lighting.FreeSpecialLights();
        Lighting.Normal.InstallMaps(null);
        _realMaps = null;
        _fullbrightMaps = null;
        FullNormal = FullNormal with { Maps = null };
        SpecialColormaps = [];
        NormalHasFixedLights = false;
    }

    public void Initialize(IReadOnlyList<ReadOnlyMemory<byte>> specialColormaps)
    {
        var maps = InitBoomColormaps();
        _realMaps = maps;
        Lighting.Normal.InstallMaps(maps, resetLighting: true);
        NormalHasFixedLights = HasFixedLights(maps);
        _fullbrightMaps ??= (byte[])maps.Clone();
        FullNormal = new(0x00ffffff, 0, 0, _fullbrightMaps);
        SpecialColormaps = Array.AsReadOnly(specialColormaps.ToArray());
    }

    private void Remap(ReadOnlySpan<byte> source, Span<byte> destination, bool reserveZero)
    {
        Span<byte> inverse = stackalloc byte[Dynamic.PaletteSize];
        inverse.Clear();
        for (var index = 0; index < Dynamic.PaletteSize; index++)
            inverse[_remap[index]] = (byte)index;

        for (var row = 0; row < MapLength; row += Dynamic.PaletteSize)
        {
            var start = 0;
            if (reserveZero)
            {
                destination[row] = 0;
                start = 1;
            }
            for (var index = start; index < Dynamic.PaletteSize; index++)
            {
                var mapped = source[row + inverse[index]];
                destination[row + index] = mapped == 0 ? (byte)0 : _remap[mapped];
            }
        }
    }

    private static bool ShortNameEquals(string left, string right) =>
        ShortName(left).Equals(ShortName(right), StringComparison.OrdinalIgnoreCase);

    private static ReadOnlySpan<char> ShortName(string name)
    {
        var prefix = name.AsSpan(0, Math.Min(8, name.Length));
        var terminator = prefix.IndexOf('\0');
        return terminator < 0 ? prefix : prefix[..terminator];
    }
}
