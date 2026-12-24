using static HCDE.Client.VmSoundSequence1439Slice;

namespace HCDE.Client.Tests;

public class VmSoundSequence1439SliceTests
{
    private sealed class Capture : Backend
    {
        public List<string> Calls { get; } = [];
        public bool Playing { get; set; }
        public bool TrackPlayback { get; set; }
        public override bool IsPlaying(Source source, int currentSound) => Playing && currentSound != 0;
        public override void Play(Source source, int sound, bool loop, float volume, float attenuation)
        {
            Calls.Add(FormattableString.Invariant($"play:{source.Id}:{sound}:{loop}:{volume}:{attenuation}"));
            if (TrackPlayback) Playing = true;
        }
        public override void Stop(Source source) => Calls.Add($"stop:{source.Id}");
        public override uint RandomByte() => 255;
        public override int RandomBelow(uint maximum) => maximum > 1 ? 1 : 0;
        public override void ReportCorruption(int sequence) => Calls.Add($"corrupt:{sequence}");
    }

    private static readonly Source Actor = new(SourceKind.Actor, 10, 4);

    [Fact]
    public void WaitDelayAndRepeatAdvanceInNativeTickOrder()
    {
        var backend = new Capture();
        var runtime = new VmSoundSequence1439Slice(backend);
        runtime.AddDefinition(new(1, 101, 99, [
            Word(Command.Volume, 32768), Word(Command.VolumeRelative, -16384), Word(Command.Attenuation, 131072),
            Word(Command.Play, 12), Word(Command.WaitUntilDone), Word(Command.DelayRandom, 1), 3,
            Word(Command.PlayRepeat, 13)]));
        var node = Assert.IsType<Node>(runtime.Start(Actor, 1, 0));
        runtime.Update(true);
        Assert.Empty(backend.Calls);
        runtime.Update(false);
        Assert.Equal("play:10:12:False:0.25:2", Assert.Single(backend.Calls));
        Assert.Equal(2, node.Delay);
        backend.Playing = true;
        runtime.Update(false);
        Assert.Equal(1, node.Delay);
        runtime.Update(false);
        Assert.True(node.IsLooping);
        Assert.Equal(7, node.Offset);
        Assert.Equal("play:10:13:True:0.25:2", backend.Calls[^1]);
        runtime.Update(false);
        Assert.Equal(2, backend.Calls.Count);
        runtime.Stop(node);
        Assert.False(node.IsActive);
        Assert.Equal(new[] { "stop:10", "play:10:99:False:0.25:2" }, backend.Calls.TakeLast(2));
    }

    [Fact]
    public void ChildRunsOnNextUpdateAndResumesParentWithInheritedParameters()
    {
        var backend = new Capture();
        var runtime = new VmSoundSequence1439Slice(backend);
        runtime.AddDefinition(new(1, 101, 0, [Word(Command.Volume, 32768), Word(Command.Attenuation, 65536),
            Word(Command.RandomSequence), Word(Command.StopSound)]));
        runtime.AddDefinition(new(2, 102, -1, [Word(Command.Play, 44), Word(Command.End)]));
        var parent = Assert.IsType<Node>(runtime.Start(Actor, 1, 0));
        parent.Choices.AddRange([9, 2]);
        runtime.Update(false);
        Assert.Empty(backend.Calls);
        Assert.Equal(2, parent.Offset);
        runtime.Update(false);
        Assert.Equal("play:10:44:False:0.5:1", Assert.Single(backend.Calls));
        Assert.Equal(3, parent.Offset);
        Assert.True(parent.IsActive);
        runtime.StopAll();
        Assert.False(parent.IsActive);
        Assert.Equal("stop:10", backend.Calls[^1]);
    }

    [Fact]
    public void WaitBlocksModeSelectionAndPlayLoopDoesNotAdvance()
    {
        var backend = new Capture { TrackPlayback = true };
        var runtime = new VmSoundSequence1439Slice(backend);
        runtime.AddDefinition(new(1, 101, 0, [Word(Command.Play, 8), Word(Command.WaitUntilDone),
            Word(Command.Select, 2), 3, 999, 3, 102, Word(Command.End)]));
        runtime.AddDefinition(new(2, 102, 70, [Word(Command.PlayLoop, 9), 2]));
        var node = Assert.IsType<Node>(runtime.Start(Actor, 1, 3));
        runtime.Tick(node);
        Assert.Equal(1, node.Sequence);
        Assert.Equal(1, node.Offset);
        backend.Playing = false;
        runtime.Tick(node);
        Assert.Equal(2, node.Sequence);
        Assert.Equal(0, node.Offset);
        Assert.Equal(2, node.Delay);
        Assert.Equal(new[] { "play:10:8:False:1:1.001", "play:10:9:False:1:1.001" }, backend.Calls);
        runtime.Tick(node);
        Assert.Equal(2, backend.Calls.Count);
        runtime.Tick(node);
        Assert.Equal(3, backend.Calls.Count);
        runtime.StopAll();
        Assert.Equal("stop:10", backend.Calls[^1]);
        Assert.DoesNotContain(backend.Calls, call => call.StartsWith("play:10:70:", StringComparison.Ordinal));
    }

    [Fact]
    public void DelayOnceRewritesSharedScriptAndCorruptCommandsStopTheNode()
    {
        var backend = new Capture();
        var runtime = new VmSoundSequence1439Slice(backend);
        runtime.AddDefinition(new(1, 101, 0, [Word(Command.Delay, 2), Word(Command.LastTwoNop), Word(Command.End)]));
        var first = Assert.IsType<Node>(runtime.Start(Actor, 1, 0));
        runtime.Tick(first);
        Assert.Equal(2, first.Delay);
        runtime.Tick(first);
        runtime.Tick(first);
        var second = Assert.IsType<Node>(runtime.Start(Actor, 1, 0));
        runtime.Tick(second);
        Assert.False(second.IsActive);

        runtime.AddDefinition(new(2, 102, 0, [Word(Command.VolumeRandom), 0]));
        var invalid = Assert.IsType<Node>(runtime.Start(Actor, 2, 0));
        runtime.Tick(invalid);
        Assert.False(invalid.IsActive);
        Assert.Equal(new[] { "corrupt:2", "stop:10" }, backend.Calls.TakeLast(2));
    }

    private static uint Word(Command command, int operand = 0) => unchecked((uint)((operand << 8) | (int)command));
}
