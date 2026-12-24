using static HCDE.Client.VmSoundSequence1439Slice;
using static HCDE.Client.VmSoundSequenceCompiler1440Slice;

namespace HCDE.Client.Tests;

public class VmSoundSequenceControl1441SliceTests
{
    private sealed class Capture : Backend
    {
        public List<Source> Stops { get; } = [];
        public override void Stop(Source source) => Stops.Add(source);
        public override bool IsPlaying(Source source, int currentSound) => false;
        public override void Play(Source source, int sound, bool loop, float volume, float attenuation) { }
        public override uint RandomByte() => 0;
        public override int RandomBelow(uint maximum) => 0;
        public override void ReportCorruption(int sequence) => throw new InvalidOperationException();
    }

    [Fact]
    public void NumericReplacementStopsBeforeLookupWhileAnUnknownNameLeavesPlayback()
    {
        var capture = new Capture();
        var catalog = CreateCatalog();
        var control = new VmSoundSequenceControl1441Slice(catalog, capture);
        var first = Assert.IsType<Node>(control.StartActor(7, 9, Translation.Platform, 0));
        var parallel = Assert.IsType<Node>(control.StartActor(7, 0, null, 2, noStop: true));
        Assert.True(first.IsActive);
        Assert.Null(control.StartActor(7, "unknown", 0));
        Assert.Null(control.StartActor(7, "None", 0));
        Assert.True(parallel.IsActive);
        Assert.Empty(capture.Stops);

        Assert.Null(control.StartActor(7, 4096, Translation.Platform, 0));
        Assert.False(first.IsActive);
        Assert.False(parallel.IsActive);
        Assert.Equal(new[] { new Source(SourceKind.Actor, 7, 4), new Source(SourceKind.Actor, 7, 4) }, capture.Stops);
        var byName = Assert.IsType<Node>(control.StartActorByNameId(7, catalog.Entries[0].Definition.NameId, 3));
        Assert.Equal(3, byName.Mode);
        Assert.Equal(first.Sequence, byName.Sequence);
        control.StopActor(7);
        Assert.False(byName.IsActive);
    }

    [Fact]
    public void SectorQueriesMaskStoredChannelFlagsAndStopOnlyTheNewestMatch()
    {
        var capture = new Capture();
        var catalog = CreateCatalog();
        var control = new VmSoundSequenceControl1441Slice(catalog, capture);
        var loop = Assert.IsType<Node>(control.StartSector(9, 10, 9, Translation.Platform, 0));
        control.Runtime.Update(false);
        Assert.Same(loop, control.CheckSector(9, 2));
        Assert.True(control.SectorIsLooping(9));
        var second = Assert.IsType<Node>(control.StartSector(9, 3, "OneShot", 0));
        var newest = Assert.IsType<Node>(control.StartSector(9, 2, 0, null, 0, noStop: true));
        Assert.Same(newest, control.CheckSector(9, 2));
        Assert.False(control.SectorIsLooping(9));

        control.StopSector(9, 2);
        Assert.False(newest.IsActive);
        Assert.Same(loop, control.CheckSector(9, 2));
        Assert.True(second.IsActive);
        control.StopSector(9, 3);
        Assert.True(control.SectorIsLooping(9));
        var replacement = Assert.IsType<Node>(control.StartSectorByNameId(9, 2, catalog.Entries[1].Definition.NameId, 0));
        Assert.False(loop.IsActive);
        Assert.Same(replacement, control.CheckSector(9, 2));
    }

    [Fact]
    public void PolyobjectAndActorSharingAnIdKeepSeparateLifetimes()
    {
        var control = new VmSoundSequenceControl1441Slice(CreateCatalog(), new Capture());
        var actor = Assert.IsType<Node>(control.StartActor(5, "engine", 0));
        var poly = Assert.IsType<Node>(control.StartPolyobject(5, 9, Translation.Platform, 0));
        var replacement = Assert.IsType<Node>(control.StartPolyobject(5, "oneshot", 0));
        Assert.False(poly.IsActive);
        control.StopPolyobject(5);
        Assert.False(replacement.IsActive);
        Assert.True(actor.IsActive);
    }

    [Fact]
    public void SlotAndPrecacheQueriesResolveNumericTranslations()
    {
        var control = new VmSoundSequenceControl1441Slice(CreateCatalog(), new Capture());
        Assert.Equal("motor", control.GetSlot(9, Translation.Platform));
        Assert.Null(control.GetSlot(9, Translation.Door));
        Assert.Null(control.GetSlot(9, null));
        var marked = new List<int>();
        control.MarkPrecacheSounds(9, Translation.Door, marked.Add);
        Assert.Empty(marked);
        control.MarkPrecacheSounds(9, Translation.Platform, marked.Add);
        Assert.Equal(new[] { 14, 11, 12, 13 }, marked);
    }

    [Fact]
    public void PrecacheDoesNotInterpretOperandsAsEndOrPlayCommands()
    {
        var catalog = Compile([new("SNDSEQ", """
            :Engine
            delayrand 0 16
            playloop first 257
            play second
            end
            """)], null, false, name => name == "first" ? 11 : 12);
        var control = new VmSoundSequenceControl1441Slice(catalog, new Capture());
        var marked = new List<int>();
        control.MarkPrecacheSounds(0, null, marked.Add);
        Assert.Equal(new[] { 0, 11, 12 }, marked);
    }

    private static Catalog CreateCatalog() => Compile([new("SNDSEQ", """
        :Engine
        slot motor
        platform 9
        playrepeat first
        play second
        playloop third 8
        stopsound brake
        end
        :OneShot
        delay 9
        end
        """)], null, false, name => name switch
        {
            "first" => 11, "second" => 12, "third" => 13, "brake" => 14, _ => 0
        });
}
