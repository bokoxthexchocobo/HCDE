namespace HCDE.Client;

/// <summary>Execution and lifetime of compiled SNDSEQ commands from s_sndseq.cpp.</summary>
public sealed class VmSoundSequence1439Slice(VmSoundSequence1439Slice.Backend backend)
{
    public enum Command
    {
        None, Play, WaitUntilDone, PlayTime, PlayRepeat, PlayLoop, Delay, DelayRandom, Volume,
        VolumeRelative, VolumeRandom, StopSound, Attenuation, RandomSequence, Branch, LastTwoNop, Select, End
    }

    public enum SourceKind { Actor, Sector, Polyobject }
    public readonly record struct Source(SourceKind Kind, int Id, int Channel);
    public sealed record Definition(int Id, int NameId, int StopSound, IReadOnlyList<uint> Words);

    public abstract class Backend
    {
        public abstract bool IsPlaying(Source source, int currentSound);
        public abstract void Play(Source source, int sound, bool loop, float volume, float attenuation);
        public abstract void Stop(Source source);
        public abstract uint RandomByte();
        public abstract int RandomBelow(uint maximum);
        public abstract void ReportCorruption(int sequence);
    }

    internal sealed record Script(int Id, int StopSound, uint[] Words);

    public sealed class Node
    {
        internal Script Script { get; private set; }
        internal LinkedListNode<Node>? Link { get; set; }
        internal Node? Parent { get; set; }
        internal Node? Child { get; set; }
        internal int StopSound { get; set; }
        public Source Source { get; }
        public int Mode { get; }
        public List<int> Choices { get; } = [];
        public int Sequence => Script.Id;
        public int Offset { get; internal set; }
        public int Delay { get; internal set; }
        public int CurrentSound { get; internal set; }
        public float Volume { get; internal set; }
        public float Attenuation { get; internal set; }
        public bool IsLooping { get; internal set; }
        public bool IsActive => Link is not null;

        internal Node(Source source, int mode, Script script)
        {
            Source = source;
            Mode = mode;
            Script = script;
            Activate(script);
        }

        internal void Activate(Script script)
        {
            Script = script;
            Offset = Delay = CurrentSound = 0;
            StopSound = script.StopSound;
            Volume = 1f;
            Attenuation = 1.001f;
            IsLooping = false;
        }
    }

    private readonly Dictionary<int, Script> scripts = [];
    private readonly Dictionary<int, Script> names = [];
    private readonly LinkedList<Node> active = [];
    internal IEnumerable<Node> ActiveNodes => active;

    public void AddDefinition(Definition definition)
    {
        var script = new Script(definition.Id, definition.StopSound, definition.Words.ToArray());
        if (scripts.ContainsKey(definition.Id) || names.ContainsKey(definition.NameId))
            throw new ArgumentException("Sequence identifier or name is already registered.", nameof(definition));
        scripts.Add(definition.Id, script);
        names.Add(definition.NameId, script);
    }

    public Node? Start(Source source, int sequence, int mode)
    {
        if (!scripts.TryGetValue(sequence, out var script)) return null;
        var node = new Node(source, mode, script);
        node.Link = active.AddFirst(node);
        return node;
    }

    public void Update(bool paused)
    {
        if (paused) return;
        for (var link = active.First; link is not null;)
        {
            var next = link.Next;
            Tick(link.Value);
            link = next;
        }
    }

    public void StopAll()
    {
        while (active.First is { } link)
        {
            link.Value.StopSound = 0;
            Destroy(link.Value);
        }
    }

    public void Stop(Node node)
    {
        if (node.Link?.List != active) return;
        if (node.Child is { } child) Stop(child);
        Destroy(node);
    }

    public void Tick(Node node)
    {
        if (node.Link?.List != active || (node.Delay > 0 && --node.Delay > 0)) return;
        // Bound non-yielding scripts so malformed branches cannot hang a game tick.
        for (var steps = 0; steps < 65536; steps++)
        {
            var words = node.Script.Words;
            var offset = node.Offset;
            if ((uint)offset >= (uint)words.Length) break;
            var word = words[offset];
            var data = (int)word >> 8;
            var command = (Command)(word & 255);
            switch (command)
            {
                case Command.None:
                    node.Offset++;
                    continue;
                case Command.Play:
                    node.IsLooping = false;
                    if (!backend.IsPlaying(node.Source, node.CurrentSound)) Play(node, data, false);
                    node.Offset++;
                    continue;
                case Command.WaitUntilDone:
                    if (backend.IsPlaying(node.Source, node.CurrentSound)) return;
                    node.CurrentSound = 0;
                    node.Offset++;
                    continue;
                case Command.PlayRepeat:
                    node.IsLooping = true;
                    if (!backend.IsPlaying(node.Source, node.CurrentSound)) Play(node, data, true);
                    return;
                case Command.PlayLoop when offset + 1 < words.Length:
                    node.IsLooping = false;
                    Play(node, data, false);
                    node.Delay = unchecked((int)words[offset + 1]);
                    return;
                case Command.RandomSequence:
                    if (WaitForChild(node)) return;
                    node.Offset++;
                    continue;
                case Command.Delay:
                    Delay(node, data, 1);
                    return;
                case Command.DelayRandom when offset + 1 < words.Length:
                    Delay(node, data + backend.RandomBelow(words[offset + 1]), 2);
                    return;
                case Command.Volume:
                    node.Volume = data / 65536f;
                    node.Offset++;
                    continue;
                case Command.VolumeRelative:
                    node.Volume += data / 65536f;
                    node.Offset++;
                    continue;
                case Command.VolumeRandom when offset + 1 < words.Length && words[offset + 1] != 0:
                    node.Volume = data / 65536f + (backend.RandomByte() % words[offset + 1]) / 255f;
                    node.Offset += 2;
                    continue;
                case Command.StopSound:
                    node.IsLooping = false;
                    return;
                case Command.Attenuation:
                    node.Attenuation = data / 65536f;
                    node.Offset++;
                    continue;
                case Command.Branch:
                    node.Offset -= data;
                    continue;
                case Command.Select when data >= 0 && data <= (words.Length - offset - 1) / 2:
                    Select(node, words.AsSpan(offset + 1, data * 2));
                    continue;
                case Command.LastTwoNop when offset > 0:
                    words[offset - 1] = words[offset] = 0;
                    node.Offset++;
                    continue;
                case Command.End:
                    Destroy(node);
                    return;
            }
            break;
        }
        backend.ReportCorruption(node.Sequence);
        Destroy(node);
    }

    private static void Delay(Node node, int ticks, int words)
    {
        node.Delay = ticks;
        node.Offset += words;
        node.CurrentSound = 0;
    }

    private bool WaitForChild(Node node)
    {
        if (node.Child is not null) return true;
        if (node.Choices.Count == 0) return false;
        var index = (int)(backend.RandomByte() % (uint)node.Choices.Count);
        var child = Start(node.Source, node.Choices[index], node.Mode);
        if (child is null) return false;
        node.Child = child;
        child.Parent = node;
        child.Volume = node.Volume;
        child.Attenuation = node.Attenuation;
        return true;
    }

    private void Select(Node node, ReadOnlySpan<uint> choices)
    {
        for (var i = 0; i < choices.Length; i += 2)
        {
            if (unchecked((int)choices[i]) == node.Mode && names.TryGetValue(unchecked((int)choices[i + 1]), out var script))
            {
                node.Activate(script);
                return;
            }
        }
        node.Offset += choices.Length + 1;
    }

    private void Play(Node node, int sound, bool loop)
    {
        node.CurrentSound = sound;
        EmitSound(node, sound, loop);
    }

    private void EmitSound(Node node, int sound, bool loop)
    {
        backend.Play(node.Source, sound, loop, Math.Clamp(node.Volume, 0f, 1f), node.Attenuation);
    }

    private void Destroy(Node node)
    {
        if (node.StopSound != -1) backend.Stop(node.Source);
        if (node.StopSound > 0) EmitSound(node, node.StopSound, false);
        if (node.Parent is { } parent && parent.Child == node)
        {
            parent.Offset++;
            parent.Child = null;
            node.Parent = null;
        }
        active.Remove(node.Link!);
        node.Link = null;
    }
}
