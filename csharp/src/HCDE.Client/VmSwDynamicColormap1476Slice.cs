namespace HCDE.Client;

/// <summary>Builds and caches the software renderer's dynamic lighting colormaps.</summary>
public sealed class VmSwDynamicColormap1476Slice
{
    public const int PaletteSize = 256;
    public const int ShadeCount = 32;

    public sealed record Table(uint Color, uint Fade, int Desaturation, ReadOnlyMemory<byte>? Maps);

    public sealed class Colormap
    {
        private readonly VmSwDynamicColormap1476Slice _owner;
        private volatile Table _table;
        internal Colormap? Next { get; set; }

        internal Colormap(VmSwDynamicColormap1476Slice owner, Table table)
        {
            _owner = owner;
            _table = table;
        }

        public Table Current => _table;

        public void BuildLights()
        {
            lock (_owner._gate)
            {
                var table = _table;
                if (table.Maps.HasValue)
                    Replace(table);
            }
        }

        public void ChangeColor(uint color, int desaturation)
        {
            lock (_owner._gate)
            {
                var table = _table;
                if (color != table.Color || desaturation != table.Desaturation)
                    Replace(table with { Color = color, Desaturation = Math.Clamp(desaturation, 0, 255) });
            }
        }

        public void ChangeFade(uint fade)
        {
            lock (_owner._gate)
            {
                var table = _table;
                if (fade != table.Fade)
                    Replace(table with { Fade = fade });
            }
        }

        public void ChangeColorFade(uint color, uint fade)
        {
            lock (_owner._gate)
            {
                var table = _table;
                if (color != table.Color || fade != table.Fade)
                    Replace(table with { Color = color, Fade = fade });
            }
        }

        private void Replace(Table table)
        {
            _table = table.Maps.HasValue ? _owner.WithBuiltMaps(table) : table;
        }

        internal void RebuildIfMissing()
        {
            if (!_table.Maps.HasValue)
                _table = _owner.WithBuiltMaps(_table);
        }

        internal void InstallMaps(ReadOnlyMemory<byte>? maps, bool resetLighting = false)
        {
            lock (_owner._gate)
            {
                var table = _table with { Maps = maps };
                _table = resetLighting ? table with { Color = 0x00ffffff, Fade = 0 } : table;
            }
        }
    }

    private readonly object _gate = new();
    private readonly uint[] _palette;
    private readonly Func<int, int, int, byte> _pick;

    public VmSwDynamicColormap1476Slice(ReadOnlySpan<uint> palette, Func<int, int, int, byte> pick,
        Table? normal = null)
    {
        if (palette.Length != PaletteSize)
            throw new ArgumentException("Software colormaps require a 256-color palette.", nameof(palette));
        _palette = palette.ToArray();
        _pick = pick;
        Normal = new(this, normal ?? new(0xffffffff, 0xff000000, 0, null));
    }

    public Colormap Normal { get; }

    public Colormap GetSpecialLights(uint color, uint fade, int desaturation)
    {
        lock (_gate)
        {
            for (Colormap? current = Normal; current is not null; current = current.Next)
            {
                var table = current.Current;
                if (table.Color == color && table.Fade == fade && table.Desaturation == desaturation)
                    return current;
            }

            var built = WithBuiltMaps(new(color, fade, desaturation, null));
            var created = new Colormap(this, built) { Next = Normal.Next };
            Normal.Next = created;
            return created;
        }
    }

    public void FreeSpecialLights()
    {
        lock (_gate)
            Normal.Next = null;
    }

    public void RebuildAllLights()
    {
        lock (_gate)
        {
            for (Colormap? current = Normal; current is not null; current = current.Next)
                current.RebuildIfMissing();
        }
    }

    private Table WithBuiltMaps(Table table)
    {
        Span<uint> baseColors = stackalloc uint[PaletteSize];
        var desaturation = Math.Abs(unchecked(table.Desaturation * 256) / 255);
        if (desaturation == 0)
            _palette.AsSpan().CopyTo(baseColors);
        else
        {
            var inverse = 256 - desaturation;
            for (var index = 0; index < PaletteSize; index++)
            {
                var color = _palette[index];
                var red = Channel(color, 16);
                var green = Channel(color, 8);
                var blue = Channel(color, 0);
                var intensity = ((red * 77 + green * 143 + blue * 37) >> 8) * desaturation;
                baseColors[index] = Pack((red * inverse + intensity) >> 8,
                    (green * inverse + intensity) >> 8, (blue * inverse + intensity) >> 8);
            }
        }

        var redScale = Channel(table.Color, 16) * 256 / 255;
        var greenScale = Channel(table.Color, 8) * 256 / 255;
        var blueScale = Channel(table.Color, 0) * 256 / 255;
        var fadeRed = Channel(table.Fade, 16);
        var fadeGreen = Channel(table.Fade, 8);
        var fadeBlue = Channel(table.Fade, 0);
        var maps = table.Maps is { Length: > ShadeCount * PaletteSize } previous
            ? previous.ToArray() : new byte[ShadeCount * PaletteSize];
        Span<uint> colors = stackalloc uint[PaletteSize];
        colors.Clear();
        for (var shade = 0; shade < ShadeCount; shade++)
        {
            VmPaletteBlend1396Slice.Blend(baseColors, colors, fadeRed, fadeGreen, fadeBlue,
                shade * (256 / ShadeCount));
            var offset = shade * PaletteSize;
            for (var index = 0; index < PaletteSize; index++)
            {
                var color = colors[index];
                maps[offset + index] = _pick(Channel(color, 16) * redScale >> 8,
                    Channel(color, 8) * greenScale >> 8, Channel(color, 0) * blueScale >> 8);
            }
        }
        return table with { Maps = maps };
    }

    private static int Channel(uint color, int shift) => (int)(color >> shift) & 255;

    private static uint Pack(int red, int green, int blue) =>
        ((uint)(byte)red << 16) | ((uint)(byte)green << 8) | (byte)blue;
}
