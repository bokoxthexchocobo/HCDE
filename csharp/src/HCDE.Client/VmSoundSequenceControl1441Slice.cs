using static HCDE.Client.VmSoundSequence1439Slice;
using static HCDE.Client.VmSoundSequenceCompiler1440Slice;

namespace HCDE.Client;

/// <summary>Sound sequence lookup and source-level controls from s_sndseq.cpp.</summary>
public sealed partial class VmSoundSequenceControl1441Slice(Catalog catalog, Backend backend)
{
    private const int BodyChannel = 4;
    private readonly Dictionary<string, Entry> names =
        catalog.Entries.ToDictionary(entry => entry.Name, StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, Entry> nameIds = catalog.Entries.ToDictionary(entry => entry.Definition.NameId);
    private readonly Dictionary<int, Entry> sequences = catalog.Entries.ToDictionary(entry => entry.Definition.Id);

    public VmSoundSequence1439Slice Runtime { get; } = catalog.CreateRuntime(backend);

    public Node? StartActor(int actor, int number, Translation? translation, int mode, bool noStop = false) =>
        Start(new(SourceKind.Actor, actor, BodyChannel), number, translation, mode, noStop);

    public Node? StartActor(int actor, string name, int mode) =>
        StartNamed(new(SourceKind.Actor, actor, BodyChannel), name, mode);

    public Node? StartActorByNameId(int actor, int nameId, int mode) =>
        StartNamed(new(SourceKind.Actor, actor, BodyChannel), nameId, mode);

    public Node? StartSector(int sector, int channel, int number, Translation? translation, int mode, bool noStop = false) =>
        Start(new(SourceKind.Sector, sector, channel), number, translation, mode, noStop);

    public Node? StartSector(int sector, int channel, string name, int mode) =>
        StartNamed(new(SourceKind.Sector, sector, channel), name, mode);

    public Node? StartSectorByNameId(int sector, int channel, int nameId, int mode) =>
        StartNamed(new(SourceKind.Sector, sector, channel), nameId, mode);

    public Node? StartPolyobject(int polyobject, int number, Translation? translation, int mode, bool noStop = false) =>
        Start(new(SourceKind.Polyobject, polyobject, BodyChannel), number, translation, mode, noStop);

    public Node? StartPolyobject(int polyobject, string name, int mode) =>
        StartNamed(new(SourceKind.Polyobject, polyobject, BodyChannel), name, mode);

    public Node? Start(Source source, int number, Translation? translation, int mode, bool noStop = false)
    {
        if (!noStop) Stop(source);
        var entry = Resolve(number, translation);
        return entry is null ? null : Runtime.Start(source, entry.Definition.Id, mode);
    }

    public Node? StartNamed(Source source, string name, int mode)
    {
        if (name.Length == 0 || name.Equals("None", StringComparison.OrdinalIgnoreCase)) return null;
        return StartNamed(source, names.GetValueOrDefault(name), mode);
    }

    public Node? StartNamed(Source source, int nameId, int mode) =>
        StartNamed(source, nameIds.GetValueOrDefault(nameId), mode);

    private Node? StartNamed(Source source, Entry? entry, int mode) =>
        entry is null ? null : Start(source, entry.Definition.Id, null, mode);

    public Node? CheckSector(int sector, int channel) =>
        Runtime.ActiveNodes.FirstOrDefault(node => IsSector(node, sector) && (node.Source.Channel & 7) == channel);

    public bool SectorIsLooping(int sector) =>
        Runtime.ActiveNodes.FirstOrDefault(node => IsSector(node, sector))?.IsLooping == true;

    public void Stop(Source source)
    {
        if (source.Kind == SourceKind.Sector)
        {
            var match = CheckSector(source.Id, source.Channel);
            if (match is not null) Runtime.Stop(match);
            return;
        }

        // Parent and child sequences may refer to the same source.
        var matches = Runtime.ActiveNodes.Where(node => MatchesSource(node, source)).ToArray();
        foreach (var node in matches) Runtime.Stop(node);
    }

    public void StopActor(int actor) => Stop(new(SourceKind.Actor, actor, BodyChannel));

    public void StopSector(int sector, int channel) => Stop(new(SourceKind.Sector, sector, channel));

    public void StopPolyobject(int polyobject) => Stop(new(SourceKind.Polyobject, polyobject, BodyChannel));

    public void MarkPrecacheSounds(int number, Translation? translation, Action<int> markUsed)
    {
        var entry = Resolve(number, translation);
        if (entry is null) return;
        markUsed(entry.Definition.StopSound);
        var words = entry.Definition.Words;
        for (var index = 0; index < words.Count;)
        {
            var word = words[index];
            var command = (Command)(word & 255);
            if (command == Command.End) break;
            if (command is Command.Play or Command.PlayRepeat or Command.PlayLoop)
                markUsed((int)word >> 8);
            // Operands can contain values that look like playback or end commands.
            index += command switch
            {
                Command.PlayLoop or Command.DelayRandom or Command.VolumeRandom => 2,
                Command.Select => 1 + 2 * Math.Max(0, (int)word >> 8),
                _ => 1
            };
        }
    }

    public string? GetSlot(int number, Translation? translation) => Resolve(number, translation)?.Slot;

    private Entry? Resolve(int number, Translation? translation)
    {
        var id = translation is { } type ? catalog.GetTranslation(type, number) : number;
        return id is { } index ? sequences.GetValueOrDefault(index) : null;
    }

    private static bool IsSector(Node node, int sector) =>
        node.Source.Kind == SourceKind.Sector && node.Source.Id == sector;

    private static bool MatchesSource(Node node, Source source) =>
        node.Source.Kind == source.Kind && node.Source.Id == source.Id;
}
