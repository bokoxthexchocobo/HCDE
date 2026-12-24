using System.Globalization;
using System.Text;
using Environment = HCDE.Client.VmReverb1423Slice.Environment;

namespace HCDE.Client;

public sealed class VmReverbEditor1424Slice(VmReverb1423Slice catalog, Action<string, int> report)
{
    private VmReverb1423Slice.Properties? saved;
    public Environment? Current { get; private set; }
    public Environment? ForcedEnvironment { get; private set; }
    public bool PreviewEnabled { get; private set; }
    public int SuggestedPrimary { get; private set; }
    public int SuggestedSecondary { get; private set; }
    public string SuggestedName { get; private set; } = "";

    public void SetPreview(bool enabled)
    {
        PreviewEnabled = enabled;
        ForcedEnvironment = enabled ? Current : null;
    }

    public ushort FirstFreeId(ushort baseId, bool builtin)
    {
        var primary = baseId >> 8;
        if (builtin)
        {
            for (primary = 30; primary < 256; primary++)
                if (catalog.Find(primary << 8) is null) break;
            if (primary == 256) primary = 30;
        }

        var occupied = new bool[65536];
        for (Environment? node = catalog.Head; node is not null; node = node.Next)
            occupied[node.Id] = true;

        var last = catalog.Head.Id;
        for (var node = catalog.Head.Next; node is not null && (node.Id >> 8) <= primary; node = node.Next)
        {
            if ((node.Id >> 8) != primary) continue;
            if ((last >> 8) == primary && node.Id - last > 1) return (ushort)(last + 1);
            last = node.Id;
        }
        if ((last & 255) != 255)
        {
            var candidate = builtin && last == 0 ? primary << 8 : last + 1;
            if (!occupied[candidate]) return (ushort)candidate;
        }

        var fallback = (primary + 100) & 255;
        for (var attempt = 0; attempt < 257; attempt++)
        {
            var group = attempt == 0 ? primary : (fallback + attempt - 1) & 255;
            if (attempt != 0 && group == primary) continue;
            var start = group << 8;
            for (var id = start; id < start + 256; id++)
                if (!occupied[id]) return (ushort)id;
        }
        throw new InvalidOperationException("All reverb environment IDs are in use.");
    }

    public string SuggestNewName(Environment environment)
    {
        var text = Utf8Prefix(environment.Name, 31);
        var length = text.Length;
        while (length > 0 && char.IsAsciiDigit(text[length - 1])) length--;
        var digits = text.AsSpan(length);
        if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            number = digits.IsEmpty ? 1 : 100000;
        number = Math.Max(1, number);

        var prefix = text[..length];
        if (!prefix.EndsWith(' ') && Encoding.UTF8.GetByteCount(prefix) < 31)
            prefix += " ";
        for (; number < 100000; number++)
        {
            var suffix = number.ToString(CultureInfo.InvariantCulture);
            prefix = Utf8Prefix(prefix, 31 - suffix.Length);
            var candidate = prefix + suffix;
            if (catalog.Find(candidate) is null) return candidate;
        }
        throw new InvalidOperationException("No reverb environment name is available in the numeric range.");
    }

    private static string Utf8Prefix(string text, int limit)
    {
        var bytes = 0;
        var chars = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > limit) break;
            chars += rune.Utf16SequenceLength;
        }
        return text[..chars];
    }

    public void Select(string name)
    {
        for (Environment? node = catalog.Head; node is not null; node = node.Next)
        {
            if (!string.Equals(node.Name, name, StringComparison.Ordinal)) continue;
            var id = FirstFreeId((ushort)node.Id, node.Builtin);
            var suggested = SuggestNewName(node);
            Current = node;
            saved = node.Values.Copy();
            if (PreviewEnabled) ForcedEnvironment = node;
            SuggestedPrimary = id >> 8;
            SuggestedSecondary = id & 255;
            SuggestedName = suggested;
            return;
        }
    }

    public void Initialize() => Select("Off");

    public void SelectCommand(IReadOnlyList<string> arguments)
    {
        if (arguments.Count > 1) Select(arguments[1]);
        else Initialize();
    }

    public void Revert()
    {
        if (Current is { } current && saved is { } snapshot)
            current.Values.Restore(snapshot);
    }

    public bool Create(string name, int primary, int secondary)
    {
        if (primary is < 0 or > 255) throw new ArgumentOutOfRangeException(nameof(primary));
        if (secondary is < 0 or > 255) throw new ArgumentOutOfRangeException(nameof(secondary));
        if (catalog.Find(name) is not null)
        {
            report($"An environment with the name '{name}' already exists", 1);
            return false;
        }
        var id = (primary << 8) + secondary;
        if (catalog.Find(id) is not null)
        {
            report($"An environment with the ID ({primary}, {secondary}) already exists", 1);
            return false;
        }
        var current = Current ?? throw new InvalidOperationException("Select a reverb environment before creating one.");
        catalog.Add(new(name, id, false, current.Values));
        Select(name);
        return true;
    }
}
