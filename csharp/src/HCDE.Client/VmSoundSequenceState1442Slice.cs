using static HCDE.Client.VmSoundSequence1439Slice;
using static HCDE.Client.VmSoundSequenceCompiler1440Slice;

namespace HCDE.Client;

public sealed partial class VmSoundSequenceControl1441Slice
{
    /// <summary>Managed save state for a sequence attached to an actor, sector, or polyobject.</summary>
    public sealed record SavedNode(
        string SequenceName, Source Source, int Mode, int Offset, int Delay, float Volume,
        float Attenuation, int CurrentSound, bool IsLooping, int? Parent, int? Child,
        IReadOnlyList<string?> Choices);

    public IReadOnlyList<SavedNode> CaptureState()
    {
        var nodes = Runtime.ActiveNodes.ToArray();
        var indices = nodes.Select((node, index) => (node, index)).ToDictionary(pair => pair.node, pair => pair.index);
        return nodes.Select(node => new SavedNode(
            GetSequenceName(node), node.Source, node.Mode, GetSequenceOffset(node), node.Delay, node.Volume,
            node.Attenuation, node.CurrentSound, node.IsLooping,
            node.Parent is { } parent && indices.TryGetValue(parent, out var parentIndex) ? parentIndex : null,
            node.Child is { } child && indices.TryGetValue(child, out var childIndex) ? childIndex : null,
            node.Choices.Select(id => sequences.GetValueOrDefault(id)?.Name).ToArray())).ToArray();
    }

    public static VmSoundSequenceControl1441Slice RestoreState(Catalog catalog, Backend backend,
        IReadOnlyList<SavedNode> state)
    {
        ValidateLinks(state);
        var result = new VmSoundSequenceControl1441Slice(catalog, backend);
        var nodes = new Node[state.Count];
        // Starting in reverse preserves the saved head-to-tail iteration order.
        for (var i = state.Count - 1; i >= 0; i--)
        {
            var saved = state[i];
            if (!result.names.TryGetValue(saved.SequenceName, out var entry))
                throw new InvalidDataException($"Unknown sound sequence '{saved.SequenceName}'.");
            var node = result.Runtime.Start(saved.Source, entry.Definition.Id, saved.Mode)!;
            ChangeData(node, saved.Offset, saved.Delay, saved.Volume, saved.CurrentSound);
            node.Attenuation = saved.Attenuation;
            node.IsLooping = saved.IsLooping;
            foreach (var choice in saved.Choices)
                node.Choices.Add(choice is not null && result.names.TryGetValue(choice, out var selected)
                    ? selected.Definition.Id
                    : -1);
            nodes[i] = node;
        }
        for (var i = 0; i < state.Count; i++)
        {
            nodes[i].Parent = state[i].Parent is int parent ? nodes[parent] : null;
            nodes[i].Child = state[i].Child is int child ? nodes[child] : null;
        }
        return result;
    }

    private static void ValidateLinks(IReadOnlyList<SavedNode> state)
    {
        for (var index = 0; index < state.Count; index++)
        {
            var saved = state[index];
            if (saved.Parent is int parent &&
                ((uint)parent >= (uint)state.Count || state[parent].Child != index))
                throw new InvalidDataException("Invalid sound sequence parent link.");
            if (saved.Child is int child &&
                ((uint)child >= (uint)state.Count || state[child].Parent != index))
                throw new InvalidDataException("Invalid sound sequence child link.");
        }

        var visited = new bool[state.Count];
        for (var index = 0; index < state.Count; index++)
        {
            if (state[index].Parent is not null) continue;
            for (int? current = index; current is int position; current = state[position].Child)
                visited[position] = true;
        }
        if (visited.Contains(false)) throw new InvalidDataException("Cyclic sound sequence links.");
    }

    public bool AddChoice(Node node, int number, Translation? translation)
    {
        var entry = Resolve(number, translation);
        if (entry is null || !Runtime.ActiveNodes.Contains(node)) return false;
        node.Choices.Add(entry.Definition.Id);
        return true;
    }

    public string GetSequenceName(Node node) => sequences[node.Sequence].Name;

    public static int GetSequenceOffset(Node node) => node.Offset;

    public void ChangeNodeData(int nodeNumber, int offsetDelta, int delay, float volume, int currentSound)
    {
        var node = Runtime.ActiveNodes.ElementAtOrDefault(Math.Max(0, nodeNumber));
        if (node is not null) ChangeData(node, offsetDelta, delay, volume, currentSound);
    }

    private static void ChangeData(Node node, int offsetDelta, int delay, float volume, int currentSound)
    {
        var offset = (long)node.Offset + offsetDelta;
        if (offset < 0 || offset >= node.Script.Words.Length)
            throw new InvalidDataException($"Invalid offset {offset} in sound sequence {node.Sequence}.");
        node.Offset = (int)offset;
        node.Delay = delay;
        node.Volume = volume;
        node.CurrentSound = currentSound;
        node.IsLooping = (Command)(node.Script.Words[node.Offset] & 255) == Command.PlayRepeat;
    }

    public bool AreModesSame(int number, Translation? translation, int firstMode, int secondMode) =>
        AreModesSame(Resolve(number, translation), firstMode, secondMode);

    public bool AreModesSame(string name, int firstMode, int secondMode) =>
        AreModesSame(names.GetValueOrDefault(name), firstMode, secondMode);

    private bool AreModesSame(Entry? entry, int firstMode, int secondMode)
    {
        if (entry is null || firstMode == secondMode) return true;
        return FindModeDeep(entry, firstMode)?.Definition.Id == FindModeDeep(entry, secondMode)?.Definition.Id;
    }

    private Entry? FindModeDeep(Entry entry, int mode)
    {
        var visited = new HashSet<int>();
        Entry? next = entry;
        while (next is not null)
        {
            if (!visited.Add(next.Definition.Id))
                throw new InvalidDataException($"Cyclic mode selection in sound sequence '{next.Name}'.");
            var selected = FindMode(next, mode);
            if (selected == next) return next;
            next = selected;
        }
        return null;
    }

    private Entry? FindMode(Entry entry, int mode)
    {
        var words = entry.Definition.Words;
        if (entry.Definition.Id <= 0 || words.Count == 0 || (Command)(words[0] & 255) != Command.Select)
            return entry;
        var count = (int)words[0] >> 8;
        for (var index = 1; index + 1 < words.Count && index <= count * 2; index += 2)
        {
            if (unchecked((int)words[index]) == mode)
                return nameIds.GetValueOrDefault(unchecked((int)words[index + 1]));
        }
        return entry;
    }
}
