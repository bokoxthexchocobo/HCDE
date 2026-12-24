using System.Text.Json.Serialization;

namespace HCDE.Playsim;

/// <summary>Named gameplay random streams and their save and rollback state.</summary>
public sealed class VmGameRandomRegistry1453Slice
{
    public sealed class Stream
    {
        private ulong state;

        internal Stream(uint nameCrc)
        {
            NameCrc = nameCrc;
            Reset(0);
        }

        public uint NameCrc { get; }
        public uint NextUInt32() => NativeStateRandom.Next(ref state);
        public byte NextByte() => (byte)(NextUInt32() & 255);
        internal ulong State { get => state; set => state = value; }
        internal void Reset(uint seed) => state = NativeStateRandom.Seed(seed, NameCrc);
    }

    public sealed record SavedStream([property: JsonPropertyName("crc")] uint NameCrc,
        [property: JsonPropertyName("u")] IReadOnlyList<uint> Words);
    public sealed record SavedState([property: JsonPropertyName("rngseed")] uint Seed,
        [property: JsonPropertyName("rngs")] IReadOnlyList<SavedStream> Streams);

    private sealed class Domain
    {
        public readonly SortedDictionary<uint, Stream> Named = [];
        public readonly List<Stream> Unnamed = [];
    }

    private readonly Func<string, uint> nameCrc;
    private readonly Domain authority = new();
    private readonly Domain client = new();
    private readonly Stream defaultAuthority;
    private readonly Stream defaultClient;

    public VmGameRandomRegistry1453Slice(Func<string, uint> nameCrc)
    {
        this.nameCrc = nameCrc;
        defaultAuthority = RegisterNamed("EX_Random");
        defaultClient = RegisterUnnamed(clientSide: true);
    }

    public uint Seed { get; private set; }

    public Stream RegisterUnnamed(bool clientSide = false)
    {
        var stream = new Stream(0);
        Select(clientSide).Unnamed.Insert(0, stream);
        return stream;
    }

    public Stream RegisterNamed(string name, bool clientSide = false)
    {
        var crc = nameCrc(name);
        if (crc == 0) throw new ArgumentException("A named RNG requires a nonzero name CRC.", nameof(name));
        var stream = new Stream(crc);
        if (!Select(clientSide).Named.TryAdd(crc, stream))
            throw new ArgumentException("A random stream is already registered for this name CRC.", nameof(name));
        return stream;
    }

    public Stream Find(string name, bool clientSide = false)
    {
        var crc = nameCrc(name);
        if (crc == 0) return clientSide ? defaultClient : defaultAuthority;
        var named = Select(clientSide).Named;
        if (named.TryGetValue(crc, out var existing)) return existing;
        var stream = new Stream(crc);
        named.Add(crc, stream);
        return stream;
    }

    public bool Remove(Stream stream, bool clientSide = false)
    {
        if (ReferenceEquals(stream, defaultAuthority) || ReferenceEquals(stream, defaultClient)) return false;
        var domain = Select(clientSide);
        if (stream.NameCrc == 0) return domain.Unnamed.Remove(stream);
        return domain.Named.TryGetValue(stream.NameCrc, out var registered) && ReferenceEquals(stream, registered)
            && domain.Named.Remove(stream.NameCrc);
    }

    public void Reset(uint seed)
    {
        Seed = seed;
        foreach (var stream in Enumerate(authority).Concat(Enumerate(client)))
            stream.Reset(seed);
    }

    public SavedState WriteSave()
    {
        var streams = authority.Named.Values.Select(stream => new SavedStream(stream.NameCrc,
            Array.AsReadOnly(new[] { (uint)stream.State, (uint)(stream.State >> 32) }))).ToArray();
        return new(Seed, Array.AsReadOnly(streams));
    }

    public void ReadSave(SavedState save)
    {
        var restored = new List<(Stream Stream, ulong State)>();
        foreach (var entry in save.Streams)
        {
            var stream = entry.NameCrc == 0 ? authority.Unnamed.FirstOrDefault() : authority.Named.GetValueOrDefault(entry.NameCrc);
            if (stream is null) continue;
            if (entry.Words.Count != 2)
                throw new ArgumentException("A saved random stream must have two state words.", nameof(save));
            restored.Add((stream, entry.Words[0] | ((ulong)entry.Words[1] << 32)));
        }
        Reset(save.Seed);
        foreach (var (stream, state) in restored)
            stream.State = state;
    }

    public IReadOnlyList<ulong> WriteRollback() =>
        Array.AsReadOnly(Enumerate(authority).Select(stream => stream.State).ToArray());

    public void ReadRollback(IReadOnlyList<ulong> states)
    {
        var streams = Enumerate(authority).ToArray();
        if (states.Count != streams.Length)
            throw new ArgumentException("Rollback requires the same registered game streams.", nameof(states));
        for (var index = 0; index < streams.Length; index++)
            streams[index].State = states[index];
    }

    private Domain Select(bool clientSide) => clientSide ? client : authority;

    private static IEnumerable<Stream> Enumerate(Domain domain) => domain.Unnamed.Concat(domain.Named.Values);
}
