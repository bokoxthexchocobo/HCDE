using System.Globalization;
using HCDE.Scripting;
using static HCDE.Client.VmSoundSequence1439Slice;

namespace HCDE.Client;

/// <summary>Compiles SNDSEQ definitions and number translations from s_sndseq.cpp.</summary>
public static class VmSoundSequenceCompiler1440Slice
{
    private const int SequenceLimit = 4096;
    private const int NoStopCutoff = -1;

    public enum Translation { Platform, Door, Environment }
    public sealed record Lump(string Name, string Text);
    public sealed record Entry(string Name, string? Slot, Definition Definition);

    public sealed class Catalog
    {
        private readonly Dictionary<(Translation, int), int> translations;
        public IReadOnlyList<Entry> Entries { get; }

        internal Catalog(List<Entry> entries, Dictionary<(Translation, int), int> translations)
        {
            Entries = entries.AsReadOnly();
            this.translations = translations;
        }

        public int? GetTranslation(Translation type, int number) =>
            number >= 0 && number < SequenceLimit && translations.TryGetValue((type, number), out var id) ? id : null;

        public VmSoundSequence1439Slice CreateRuntime(Backend backend)
        {
            var runtime = new VmSoundSequence1439Slice(backend);
            foreach (var entry in Entries) runtime.AddDefinition(entry.Definition);
            return runtime;
        }
    }

    private static readonly (string Name, Translation Type, int Number)[] HexenTranslations =
    [
        ("Platform", Translation.Platform, 0), ("Platform", Translation.Platform, 1),
        ("Platform", Translation.Platform, 3), ("PlatformMetal", Translation.Platform, 2),
        ("Silence", Translation.Platform, 4), ("Silence", Translation.Door, 4),
        ("Lava", Translation.Platform, 5), ("Lava", Translation.Door, 5),
        ("Water", Translation.Platform, 6), ("Water", Translation.Door, 6),
        ("Ice", Translation.Platform, 7), ("Ice", Translation.Door, 7),
        ("Earth", Translation.Platform, 8), ("Earth", Translation.Door, 8),
        ("PlatformMetal2", Translation.Platform, 9), ("DoorNormal", Translation.Door, 0),
        ("DoorHeavy", Translation.Door, 1), ("DoorMetal", Translation.Door, 2),
        ("DoorCreak", Translation.Door, 3), ("DoorMetal2", Translation.Door, 9),
        ("Wind", Translation.Environment, 10)
    ];

    public static Catalog Compile(IEnumerable<Lump> lumps, Lump? levelLump, bool hexen, Func<string, int> resolveSound)
    {
        var compiler = new Compiler(resolveSound);
        foreach (var lump in lumps) compiler.Parse(lump);
        if (levelLump is not null) compiler.Parse(levelLump);
        return compiler.Finish(hexen);
    }

    private sealed class Compiler(Func<string, int> resolveSound)
    {
        private readonly List<Entry> entries = [];
        private readonly Dictionary<string, int> sequenceIds = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> names = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(Translation, int), int> translations = [];

        public Catalog Finish(bool hexen)
        {
            if (hexen)
            {
                foreach (var (name, type, number) in HexenTranslations)
                    if (sequenceIds.TryGetValue(name, out var id)) translations[(type, number)] = id;
            }
            return new(entries, translations);
        }

        public void Parse(Lump lump)
        {
            var scanner = new VmFScanner();
            scanner.OpenString(lump.Name, lump.Text);
            while (scanner.GetString())
            {
                var header = scanner.String;
                if (header.Length == 0 || header[0] is not (':' or '[')) continue;
                var name = header[1..];
                if (!sequenceIds.TryGetValue(name, out var id))
                {
                    id = entries.Count;
                    sequenceIds.Add(name, id);
                }
                var words = new List<uint>();
                string? slot = null;
                var stopSound = 0;
                if (header[0] == '[')
                    ParseSelection(scanner, id, words);
                else
                    ParseCommands(scanner, id, words, ref slot, ref stopSound);
                words.Add(Word(Command.End));
                var entry = new Entry(name, slot, new(id, Intern(name), stopSound, words.AsReadOnly()));
                if (id == entries.Count) entries.Add(entry);
                else entries[id] = entry;
            }
        }

        private void ParseSelection(VmFScanner scanner, int id, List<uint> words)
        {
            scanner.SetCMode(true);
            words.Add(0);
            while (scanner.GetString())
            {
                if (scanner.String.StartsWith(']'))
                {
                    words[0] = Word(Command.Select, (words.Count - 1) / 2);
                    scanner.SetCMode(false);
                    return;
                }
                RejectNestedHeader(scanner);
                scanner.UnGet();
                if (scanner.CheckNumber())
                {
                    words.Add(unchecked((uint)scanner.Number));
                    words.Add((uint)Intern(ReadString(scanner)));
                }
                else
                {
                    scanner.MustGetString();
                    AssignTranslations(scanner, id, ReadTranslationType(scanner));
                }
            }
            scanner.ScriptError("End of file encountered before the final sequence ended.");
        }

        private void ParseCommands(VmFScanner scanner, int id, List<uint> words, ref string? slot, ref int stopSound)
        {
            while (scanner.GetString())
            {
                RejectNestedHeader(scanner);
                switch (scanner.String.ToLowerInvariant())
                {
                    case "play":
                        words.Add(Word(Command.Play, ReadSound(scanner)));
                        break;
                    case "playuntildone":
                        words.Add(Word(Command.Play, ReadSound(scanner)));
                        words.Add(Word(Command.WaitUntilDone));
                        break;
                    case "playtime":
                        words.Add(Word(Command.Play, ReadSound(scanner)));
                        words.Add(Word(Command.Delay, ReadNumber(scanner)));
                        break;
                    case "playrepeat":
                        words.Add(Word(Command.PlayRepeat, ReadSound(scanner)));
                        break;
                    case "playloop":
                        words.Add(Word(Command.PlayLoop, ReadSound(scanner)));
                        words.Add(unchecked((uint)ReadNumber(scanner)));
                        break;
                    case "delay":
                        words.Add(Word(Command.Delay, ReadNumber(scanner)));
                        break;
                    case "delayonce":
                        words.Add(Word(Command.Delay, ReadNumber(scanner)));
                        words.Add(Word(Command.LastTwoNop));
                        break;
                    case "delayrand":
                        var minimum = ReadNumber(scanner);
                        words.Add(Word(Command.DelayRandom, minimum));
                        words.Add((uint)Math.Max(1, ReadNumber(scanner) - minimum + 1));
                        break;
                    case "volume":
                        words.Add(Word(Command.Volume, VolumeWord(ReadFloat(scanner))));
                        break;
                    case "volumerel":
                        words.Add(Word(Command.VolumeRelative, VolumeWord(ReadFloat(scanner))));
                        break;
                    case "volumerand":
                        var initial = ReadFloat(scanner);
                        words.Add(Word(Command.VolumeRandom, VolumeWord(initial)));
                        var width = (int)((ReadFloat(scanner) - (float)initial) * (256 / 100f));
                        words.Add(unchecked((uint)(width == 0 ? 1 : width)));
                        break;
                    case "stopsound":
                        stopSound = ReadSound(scanner);
                        words.Add(Word(Command.StopSound));
                        break;
                    case "nostopcutoff":
                        stopSound = NoStopCutoff;
                        words.Add(Word(Command.StopSound));
                        break;
                    case "attenuation":
                        words.Add(Word(Command.Attenuation, ReadAttenuation(scanner)));
                        break;
                    case "randomsequence":
                        words.Add(Word(Command.RandomSequence));
                        break;
                    case "restart":
                        words.Add(Word(Command.Branch, words.Count));
                        break;
                    case "end":
                        return;
                    case "platform":
                    case "door":
                    case "environment":
                        AssignTranslations(scanner, id, ReadTranslationType(scanner));
                        break;
                    case "slot":
                        slot = ReadString(scanner);
                        break;
                    default:
                        scanner.ScriptError($"Unknown sound sequence command '{scanner.String}'.");
                        break;
                }
            }
            scanner.ScriptError("End of file encountered before the final sequence ended.");
        }

        private void AssignTranslations(VmFScanner scanner, int id, Translation type)
        {
            var line = scanner.Line;
            while (scanner.GetString())
            {
                if (scanner.Line != line)
                {
                    scanner.UnGet();
                    return;
                }
                if (int.TryParse(scanner.String, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
                    translations[(type, number & (SequenceLimit - 1))] = id;
            }
        }

        private int ReadSound(VmFScanner scanner) => resolveSound(ReadString(scanner));

        private int Intern(string name)
        {
            if (!names.TryGetValue(name, out var id))
            {
                id = names.Count;
                names.Add(name, id);
            }
            return id;
        }
    }

    private static void RejectNestedHeader(VmFScanner scanner)
    {
        if (scanner.String.StartsWith(':') || scanner.String.StartsWith('['))
            scanner.ScriptError("S_ParseSndSeq: Nested Script Error");
    }

    private static Translation ReadTranslationType(VmFScanner scanner) =>
        (Translation)scanner.MustMatchString(["platform", "door", "environment"]);

    private static int ReadAttenuation(VmFScanner scanner)
    {
        if (scanner.CheckFloat()) return (int)(scanner.Float * 65536.0);
        scanner.MustGetString();
        return scanner.MustMatchString(["none", "normal", "idle", "static", "surround"]) * 65536;
    }

    private static int ReadNumber(VmFScanner scanner)
    {
        scanner.MustGetNumber();
        return scanner.Number;
    }

    private static double ReadFloat(VmFScanner scanner)
    {
        scanner.MustGetFloat();
        return scanner.Float;
    }

    private static string ReadString(VmFScanner scanner)
    {
        scanner.MustGetString();
        return scanner.String;
    }

    private static int VolumeWord(double percent) => (int)(percent * (65536f / 100f));
    private static uint Word(Command command, int operand = 0) => unchecked((uint)((operand << 8) | (int)command));
}
