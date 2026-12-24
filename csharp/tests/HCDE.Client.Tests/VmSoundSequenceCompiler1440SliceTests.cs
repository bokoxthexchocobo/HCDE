using HCDE.Scripting;
using static HCDE.Client.VmSoundSequence1439Slice;
using static HCDE.Client.VmSoundSequenceCompiler1440Slice;

namespace HCDE.Client.Tests;

public class VmSoundSequenceCompiler1440SliceTests
{
    private sealed class Capture : Backend
    {
        public List<string> Calls { get; } = [];
        public override bool IsPlaying(Source source, int currentSound) => false;
        public override void Play(Source source, int sound, bool loop, float volume, float attenuation) =>
            Calls.Add(FormattableString.Invariant($"play:{sound}:{loop}:{volume}:{attenuation}"));
        public override void Stop(Source source) => Calls.Add("stop");
        public override uint RandomByte() => 0;
        public override int RandomBelow(uint maximum) => 0;
        public override void ReportCorruption(int sequence) => Calls.Add("corrupt");
    }

    [Fact]
    public void CompilesOpcodeOperandsAndStopMetadata()
    {
        var catalog = Compile([new("SNDSEQ", """
            :Machine
            slot machinery
            platform 2 4099 ignored
            playuntildone motor
            playtime motor 6
            playloop motor 8
            playrepeat motor
            delayonce 9
            delayrand 7 5
            volume 50
            volumerel -25
            volumerand 25 75
            attenuation surround
            randomsequence
            restart
            stopsound brake
            end
            """)], null, false, name => name == "motor" ? 31 : 32);
        var entry = Assert.Single(catalog.Entries);
        Assert.Equal("machinery", entry.Slot);
        Assert.Equal(32, entry.Definition.StopSound);
        Assert.Equal(0, catalog.GetTranslation(Translation.Platform, 2));
        Assert.Equal(0, catalog.GetTranslation(Translation.Platform, 3));
        Assert.Equal(new uint[] {
            Word(Command.Play, 31), Word(Command.WaitUntilDone), Word(Command.Play, 31), Word(Command.Delay, 6),
            Word(Command.PlayLoop, 31), 8, Word(Command.PlayRepeat, 31), Word(Command.Delay, 9), Word(Command.LastTwoNop),
            Word(Command.DelayRandom, 7), 1, Word(Command.Volume, 32767), Word(Command.VolumeRelative, -16383),
            Word(Command.VolumeRandom, 16383), 127, Word(Command.Attenuation, 4 * 65536), Word(Command.RandomSequence),
            Word(Command.Branch, 17), Word(Command.StopSound), Word(Command.End) }, entry.Definition.Words);
    }

    [Fact]
    public void LevelOverrideRetainsSequenceIdAndSelectionRunsCompiledTarget()
    {
        var catalog = Compile([new("SNDSEQ", """
            [Selector
            platform 4
            2 Mixer
            ]
            :Mixer
            play old
            end
            """)], new("LEVELSEQ", """
            :mIXER
            volume 50
            attenuation 1.5
            play new
            nostopcutoff
            end
            """), false, name => name == "new" ? 12 : 99);
        Assert.Equal(2, catalog.Entries.Count);
        Assert.Equal(0, catalog.GetTranslation(Translation.Platform, 4));
        Assert.Equal(1, catalog.Entries[1].Definition.Id);
        Assert.Equal(-1, catalog.Entries[1].Definition.StopSound);
        var backend = new Capture();
        var runtime = catalog.CreateRuntime(backend);
        var node = Assert.IsType<Node>(runtime.Start(new(SourceKind.Actor, 9, 4), 0, 2));
        runtime.Update(false);
        Assert.Equal(1, node.Sequence);
        runtime.Stop(node);
        Assert.Equal("play:12:False:0.49998474:1.5", Assert.Single(backend.Calls));
    }

    [Fact]
    public void HexenTranslationsOverrideExplicitIdsAndEachCompileStartsFresh()
    {
        var lumps = new[] { new Lump("SNDSEQ", """
            :Custom
            platform 3
            end
            :Platform
            end
            :Silence
            end
            :Wind
            end
            """) };
        var catalog = Compile(lumps, null, true, _ => 0);
        Assert.Equal(1, catalog.GetTranslation(Translation.Platform, 3));
        Assert.Equal(2, catalog.GetTranslation(Translation.Door, 4));
        Assert.Equal(3, catalog.GetTranslation(Translation.Environment, 10));
        var fresh = Compile(lumps, null, false, _ => 0);
        Assert.Equal(0, fresh.GetTranslation(Translation.Platform, 3));
        Assert.Null(fresh.GetTranslation(Translation.Door, 4));
        Assert.Empty(Compile([], null, true, _ => 0).Entries);
    }

    [Theory]
    [InlineData("50")]
    [InlineData("50.1")]
    public void VolumeRangesThatQuantizeToZeroStillPlay(string maximum)
    {
        var catalog = Compile([new("SNDSEQ", $":Fixed\nvolumerand 50 {maximum}\nplay motor\nend")],
            null, false, _ => 12);
        var backend = new Capture();
        var runtime = catalog.CreateRuntime(backend);
        runtime.Start(new(SourceKind.Actor, 9, 4), 0, 0);
        runtime.Update(false);
        Assert.Equal(new[] { "play:12:False:0.49998474:1.001", "stop" }, backend.Calls);
    }

    [Theory]
    [InlineData(":First\nplay test", "End of file")]
    [InlineData(":First\n:Second\nend", "Nested Script")]
    [InlineData(":First\nunknown\nend", "Unknown sound sequence command")]
    public void RejectsMalformedDefinitionsWithScannerDiagnostics(string text, string expected)
    {
        var error = Assert.Throws<VmScriptException>(() => Compile([new("BROKEN", text)], null, false, _ => 0));
        Assert.Contains(expected, error.Message);
    }

    private static uint Word(Command command, int operand = 0) => unchecked((uint)((operand << 8) | (int)command));
}
