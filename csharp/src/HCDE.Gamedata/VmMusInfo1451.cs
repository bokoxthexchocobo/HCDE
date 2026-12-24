using System.Globalization;

namespace HCDE.Gamedata;

/// <summary>Ordered per-map music slots from MUSINFO lumps.</summary>
public static class VmMusInfo1451
{
    public static bool TryParse(IEnumerable<string> lumps, Func<string, bool> hasMap, Action<string> report,
        out IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>> entries, out string? error)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<int, string>>(StringComparer.OrdinalIgnoreCase);
        entries = result;
        var maps = new Dictionary<string, Dictionary<int, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var lump in lumps)
        {
            if (!SndInfoMapMusicParser.TryTokenize(lump, null, out var tokens))
            {
                error = "Invalid MUSINFO token or unterminated comment/string.";
                return false;
            }
            for (var cursor = 0; cursor < tokens.Count;)
            {
                var map = tokens[cursor++].Trim('"');
                var known = hasMap(map);
                if (!known) report($"Unknown map '{map}'");
                while (cursor < tokens.Count && TryReadIndex(tokens[cursor].Trim('"'), out var index))
                {
                    if (++cursor == tokens.Count)
                    {
                        error = $"Missing MUSINFO music for map '{map}' at index {index}.";
                        return false;
                    }
                    var music = tokens[cursor++].Trim('"');
                    if (!known || index <= 0) continue;
                    if (!maps.TryGetValue(map, out var slots))
                        maps.Add(map, slots = []);
                    slots[index] = music;
                }
            }
        }
        foreach (var (map, slots) in maps)
            result.Add(map, slots);
        error = null;
        return true;
    }

    private static bool TryReadIndex(string token, out int index)
    {
        index = 0;
        if (token == "MAXINT")
        {
            index = int.MaxValue;
            return true;
        }
        var digits = token.AsSpan();
        var negative = digits.StartsWith("-");
        if (negative || digits.StartsWith("+")) digits = digits[1..];
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (!ulong.TryParse(digits[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex))
                return false;
            index = unchecked((int)(negative ? 0UL - hex : hex));
            return true;
        }
        if (digits.Length > 1 && digits[0] == '0')
        {
            foreach (var digit in digits)
            {
                if (digit is < '0' or > '7') return false;
                index = unchecked(index * 8 + digit - '0');
            }
            if (negative) index = unchecked(-index);
            return true;
        }
        if (!long.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
            return false;
        index = unchecked((int)value);
        return true;
    }
}
