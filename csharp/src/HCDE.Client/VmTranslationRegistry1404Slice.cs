using HCDE.Scripting;
using PlayerTable = HCDE.Client.VmPlayerTranslation1403Slice.PlayerTable;
using Skin = HCDE.Client.VmPlayerTranslation1403Slice.Skin;
using ColorSet = HCDE.Client.VmPlayerTranslation1403Slice.ColorSet;

namespace HCDE.Client;

/// <summary>TRNSLATE registry and player/user translation dispatch from r_translate.cpp.</summary>
public sealed class VmTranslationRegistry1404Slice
{
    public const int Custom = 10, User = 11;
    public sealed record Selection(ColorSet Definition, uint RepresentativeColor);
    public sealed record PlayerColor(float Hue, float Saturation, float Value, Skin Skin, Selection? ColorSet);
    public sealed record Lump(string Name, string Text);
    public sealed record PaletteResource(int Index, byte[] Data, string Name);
    public sealed class RecoverableRangeException(string message) : Exception(message);

    public sealed class Host
    {
        public required Func<int, PlayerTable> Get { get; init; }
        public required Action<int, PlayerTable> Update { get; init; }
        public required Func<int, PlayerTable, int> Store { get; init; }
        public required Action<int> ClearSlot { get; init; }
        public required Func<int, PlayerColor> GetPlayerColor { get; init; }
        public required Func<string, PaletteResource?> ResolvePalette { get; init; }
        public required Action<PlayerTable, int, int, byte[]> AddColors { get; init; }
        public required Action<PlayerTable, string> AddRange { get; init; }
        public required Func<int, int, int, int> MatchColor { get; init; }
        public required Action<string> Diagnostic { get; init; }
    }

    private readonly Dictionary<string, int> custom = new(StringComparer.OrdinalIgnoreCase);
    private readonly uint[] palette;
    private readonly VmPlayerTranslation1403Slice playerTranslations;
    private readonly Host host;
    private readonly int gameType;

    public VmTranslationRegistry1404Slice(int gameType, ReadOnlySpan<uint> baseColors,
        VmPlayerTranslation1403Slice playerTranslations, Host host)
    {
        if (baseColors.Length != 256) throw new ArgumentException("256 palette entries required.", nameof(baseColors));
        ArgumentNullException.ThrowIfNull(playerTranslations);
        ArgumentNullException.ThrowIfNull(host);
        palette = baseColors.ToArray();
        this.gameType = gameType;
        this.playerTranslations = playerTranslations;
        this.host = host;
    }

    public void BuildPlayerTranslation(int player)
    {
        if ((uint)player >= 64) throw new ArgumentOutOfRangeException(nameof(player));
        var color = host.GetPlayerColor(player);
        var table = new PlayerTable();
        var alternate = new PlayerTable();
        var pillar = new PlayerTable();
        playerTranslations.Create(gameType, color.Hue, color.Saturation, color.Value,
            color.ColorSet?.Definition, color.Skin, table, alternate, pillar);
        host.Update((VmTranslationTables1402Slice.Players << 16) | player, table);
        host.Update((VmTranslationTables1402Slice.PlayersExtra << 16) | player, alternate);
        host.Update((VmTranslationTables1402Slice.RainPillar << 16) | player, pillar);
    }

    public PlayerTable GetPlayerTranslation(uint color, Selection? colors, Skin skin)
    {
        if (colors is not null) color = colors.RepresentativeColor;
        var hsv = VmPalette1395Slice.RgbToHsv(((color >> 16) & 255) / 255f, ((color >> 8) & 255) / 255f, (color & 255) / 255f);
        var table = new PlayerTable();
        playerTranslations.Create(gameType, hsv.H, hsv.S, hsv.V, colors?.Definition, skin, table);
        return table;
    }

    public int FindCustomTranslation(string name)
    {
        if (name.Length == 0 || name.Equals("None", StringComparison.OrdinalIgnoreCase)) return 0;
        if (name.Equals("Ice", StringComparison.OrdinalIgnoreCase)) return (VmTranslationTables1402Slice.Standard << 16) | 7;
        for (var i = 1; i <= 8; i++)
        {
            if (name.Equals($"RainPillar{i}", StringComparison.OrdinalIgnoreCase)) return (VmTranslationTables1402Slice.RainPillar << 16) | (i - 1);
            if (name.Equals($"Player{i}", StringComparison.OrdinalIgnoreCase)) return (VmTranslationTables1402Slice.Players << 16) | (i - 1);
        }
        return custom.TryGetValue(name, out var translation) ? translation : -1;
    }

    public void ParseTrnslate(IEnumerable<Lump> lumps)
    {
        custom.Clear();
        host.ClearSlot(Custom);
        foreach (var lump in lumps)
        {
            var scanner = new VmFScanner();
            scanner.OpenString(lump.Name, lump.Text);
            scanner.SetCMode(true);
            while (scanner.GetToken())
            {
                if (scanner.TokenType != VmScriptTokens.Identifier) scanner.ScriptError("Translation name must be an identifier.");
                var name = scanner.String;
                PlayerTable table;
                if (scanner.CheckToken(':'))
                {
                    scanner.MustGetAnyToken();
                    int id;
                    if (scanner.TokenType == VmScriptTokens.IntConst)
                    {
                        if ((uint)scanner.Number > 6) scanner.ScriptError("Translation must be in the range [0,6]");
                        id = (VmTranslationTables1402Slice.Standard << 16) | scanner.Number;
                    }
                    else
                    {
                        if (scanner.TokenType != VmScriptTokens.Identifier) scanner.ScriptError("Base translation must be an identifier or integer.");
                        id = FindCustomTranslation(scanner.String);
                        if (id == -1) scanner.ScriptError($"Base translation '{scanner.String}' not found in '{name}'");
                    }
                    table = Copy(host.Get(id));
                }
                else table = Identity();
                scanner.MustGetToken('=');
                do
                {
                    scanner.MustGetToken(VmScriptTokens.StringConst);
                    var text = scanner.String;
                    var resource = host.ResolvePalette(text);
                    if (resource is { Index: >= 0 })
                    {
                        var start = 0;
                        if (scanner.CheckToken(','))
                        {
                            var negative = scanner.CheckToken('-');
                            if (!negative) scanner.CheckToken('+');
                            scanner.MustGetToken(VmScriptTokens.IntConst);
                            start = negative ? unchecked(-scanner.Number) : scanner.Number;
                        }
                        var bytes = new byte[768];
                        var count = VmSpecialColormap1397Slice.ReadPalette(resource.Index, resource.Data, bytes, resource.Name);
                        host.AddColors(table, start, count, bytes);
                    }
                    else
                    {
                        try { host.AddRange(table, text); }
                        catch (RecoverableRangeException error)
                        {
                            host.Diagnostic($"Error in translation '{text}':\n{error.Message}\n");
                        }
                    }
                } while (scanner.CheckToken(','));
                custom[name] = host.Store(Custom, table);
            }
        }
    }

    public int AddTranslation(ReadOnlySpan<uint> colors)
    {
        if (colors.Length != 256) throw new ArgumentException("256 colors required.", nameof(colors));
        var table = new PlayerTable();
        colors.CopyTo(table.Colors.Palette);
        for (var i = 0; i < 256; i++)
        {
            var color = colors[i];
            var index = host.MatchColor((int)((color >> 16) & 255), (int)((color >> 8) & 255), (int)(color & 255));
            if ((uint)index >= 256) throw new InvalidOperationException("Invalid matched palette index.");
            table.Colors.Remap[i] = (byte)index;
        }
        return host.Store(User, table);
    }

    private PlayerTable Identity()
    {
        var table = new PlayerTable();
        for (var i = 0; i < 256; i++)
        {
            table.Colors.Remap[i] = (byte)i;
            table.Colors.Palette[i] = i == 0 ? palette[i] : palette[i] | 0xff000000u;
        }
        return table;
    }

    private static PlayerTable Copy(PlayerTable source)
    {
        var table = new PlayerTable { Inactive = source.Inactive };
        source.Colors.Remap.CopyTo(table.Colors.Remap, 0);
        source.Colors.Palette.CopyTo(table.Colors.Palette, 0);
        return table;
    }
}
