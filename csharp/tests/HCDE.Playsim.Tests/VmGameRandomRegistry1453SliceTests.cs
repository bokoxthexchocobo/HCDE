using System.Text.Json;

namespace HCDE.Playsim.Tests;

public class VmGameRandomRegistry1453SliceTests
{
    private const uint Seed = 0xa1b2c3d4;

    [Fact]
    public void RegistrySeparatesClientStreamsAndUsesNativeSeedAndCrcOrdering()
    {
        var registry = Create();
        var state = registry.Find("StateTics");
        var announcer = registry.Find("BBAnnounce", clientSide: true);
        var clientState = registry.Find("StateTics", clientSide: true);
        Assert.Same(state, registry.Find("StateTics"));
        Assert.NotSame(state, clientState);
        Assert.Same(registry.Find("EX_Random"), registry.Find(""));
        Assert.Same(registry.Find("", clientSide: true), registry.Find("", clientSide: true));
        Assert.Throws<ArgumentException>(() => registry.RegisterNamed("StateTics"));

        registry.Reset(Seed);
        Assert.Equal(0xc0b0d623u, state.NextUInt32());
        Assert.Equal((byte)0xa8, announcer.NextByte());
        Assert.Equal(0x0d4d0390u, registry.Find("", clientSide: true).NextUInt32());

        Assert.Equal(new[] { 0x81075d8bu, 0xedd97674u }, registry.WriteSave().Streams.Select(stream => stream.NameCrc));
        Assert.False(registry.Remove(clientState));
        Assert.True(registry.Remove(clientState, clientSide: true));
        Assert.NotSame(clientState, registry.Find("StateTics", clientSide: true));
    }

    [Fact]
    public void SaveRestoresNativeWordsAndReseedsNewAndClientStreams()
    {
        var registry = Create();
        var state = registry.Find("StateTics");
        var client = registry.Find("BBAnnounce", clientSide: true);
        var nameless = registry.RegisterUnnamed();
        registry.Reset(Seed);
        var serialized = JsonSerializer.Serialize(registry.WriteSave());
        using var doc = JsonDocument.Parse(serialized);
        Assert.Equal(Seed, doc.RootElement.GetProperty("rngseed").GetUInt32());
        var words = doc.RootElement.GetProperty("rngs")[1].GetProperty("u");
        Assert.Equal(0x2b97a39bu, words[0].GetUInt32());
        Assert.Equal(0xae23eb38u, words[1].GetUInt32());

        var expected = state.NextUInt32();
        var later = registry.Find("Later");
        later.NextUInt32();
        client.NextUInt32();
        nameless.NextUInt32();
        registry.ReadSave(JsonSerializer.Deserialize<VmGameRandomRegistry1453Slice.SavedState>(serialized)!);
        Assert.Equal(expected, state.NextUInt32());
        Assert.Equal(NativeStateRandom.Seed(Seed, later.NameCrc), later.State);
        Assert.Equal(0xcca894a8u, client.NextUInt32());
        Assert.Equal(0x0d4d0390u, nameless.NextUInt32());
    }

    [Fact]
    public void SavePreservesTheSeedAndUntouchedWordsWhenFieldsAreAbsent()
    {
        var registry = Create();
        var state = registry.Find("StateTics");
        registry.Reset(Seed);
        state.NextUInt32();
        registry.ReadSave(JsonSerializer.Deserialize<VmGameRandomRegistry1453Slice.SavedState>("{}")!);
        Assert.Equal(Seed, registry.Seed);
        Assert.Equal(0xae23eb382b97a39bUL, state.State);

        var partial = JsonSerializer.Deserialize<VmGameRandomRegistry1453Slice.SavedState>(
            """{"rngs":[{"crc":3990451828,"u":[305419896]},{"crc":3990451828}]}""")!;
        registry.ReadSave(partial);
        Assert.Equal(0xae23eb3812345678UL, state.State);
    }

    [Fact]
    public void RollbackIncludesNamelessStreamsAndLeavesClientStateAlone()
    {
        var registry = Create();
        var older = registry.RegisterUnnamed();
        var newer = registry.RegisterUnnamed();
        var state = registry.Find("StateTics");
        var announcer = registry.Find("BBAnnounce", clientSide: true);
        registry.Reset(Seed);
        older.NextUInt32();
        newer.NextUInt32();
        newer.NextUInt32();
        var saved = registry.WriteRollback();
        Assert.Equal(new[] { newer.State, older.State, registry.Find("EX_Random").State, state.State }, saved);
        var expected = state.NextUInt32();
        var expectedUnnamed = newer.NextUInt32();
        announcer.NextUInt32();
        var clientState = announcer.State;

        registry.ReadRollback(saved);
        Assert.Equal(expected, state.NextUInt32());
        Assert.Equal(expectedUnnamed, newer.NextUInt32());
        Assert.Equal(clientState, announcer.State);
        Assert.True(registry.Remove(older));
        Assert.Throws<ArgumentException>(() => registry.ReadRollback(saved));
    }

    private static VmGameRandomRegistry1453Slice Create() => new(name => name switch
    {
        "" => 0,
        "EX_Random" => 0x81075d8b,
        "BBAnnounce" => 0xf323f420,
        "StateTics" => 0xedd97674,
        "Later" => 0x2dc29d4d,
        _ => throw new ArgumentException("Unexpected stream name.", nameof(name))
    });
}
