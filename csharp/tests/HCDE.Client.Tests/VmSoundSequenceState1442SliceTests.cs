using System.Text.Json;
using static HCDE.Client.VmSoundSequence1439Slice;
using static HCDE.Client.VmSoundSequenceCompiler1440Slice;
using SavedNode = HCDE.Client.VmSoundSequenceControl1441Slice.SavedNode;

namespace HCDE.Client.Tests;

public class VmSoundSequenceState1442SliceTests
{
    private sealed class Capture : Backend
    {
        public List<string> Calls { get; } = [];
        public override void Stop(Source source) => Calls.Add($"stop:{source.Kind}:{source.Id}");
        public override bool IsPlaying(Source source, int currentSound) => false;
        public override void Play(Source source, int sound, bool loop, float volume, float attenuation) =>
            Calls.Add(FormattableString.Invariant($"play:{source.Kind}:{source.Id}:{source.Channel}:{sound}:{attenuation}"));
        public override uint RandomByte() => 0;
        public override int RandomBelow(uint maximum) => 0;
        public override void ReportCorruption(int sequence) => throw new InvalidOperationException();
    }

    [Fact]
    public void SnapshotRestoresChildLinksSourceOrderAndChoicesByName()
    {
        var initial = Compile([new("SNDSEQ", """
            :Parent
            attenuation 2
            randomsequence
            stopsound brake
            end
            :Child
            platform 10
            delay 2
            play motor
            end
            """)], null, false, ResolveSound);
        var control = new VmSoundSequenceControl1441Slice(initial, new Capture());
        var parent = Assert.IsType<Node>(control.StartSector(9, 3, "Parent", 4));
        Assert.True(control.AddChoice(parent, 10, Translation.Platform));
        Assert.False(control.AddChoice(parent, 11, Translation.Platform));
        control.Runtime.Update(false);
        control.Runtime.Update(false);
        var saved = control.CaptureState();
        Assert.Equal(new[] { "Child", "Parent" }, saved.Select(node => node.SequenceName));
        Assert.Equal(1, saved[0].Parent);
        Assert.Equal(0, saved[1].Child);
        Assert.Equal(2f, saved[0].Attenuation);
        Assert.Equal(2, saved[0].Delay);

        var reordered = Compile([new("SNDSEQ", """
            :Child
            delay 2
            play motor
            end
            :Parent
            attenuation 2
            randomsequence
            stopsound brake
            end
            """)], null, false, ResolveSound);
        var backend = new Capture();
        var roundTrip = JsonSerializer.Deserialize<SavedNode[]>(JsonSerializer.Serialize(saved))!;
        var restored = VmSoundSequenceControl1441Slice.RestoreState(reordered, backend, roundTrip);
        Assert.Empty(backend.Calls);
        Assert.Equal("Child", Assert.Single(restored.CaptureState()[1].Choices));
        restored.Runtime.Update(false);
        Assert.Empty(backend.Calls);
        restored.Runtime.Update(false);
        Assert.Equal(new[] { "play:Sector:9:3:11:2", "stop:Sector:9" }, backend.Calls);
        Assert.Equal(2, Assert.Single(restored.CaptureState()).Offset);
    }

    [Fact]
    public void RestoresAllSourceKindsAndAppliesRelativeDataChanges()
    {
        var catalog = Compile([new("SNDSEQ", ":Engine\ndelay 1\nplayrepeat motor\nend")],
            null, false, ResolveSound);
        var control = new VmSoundSequenceControl1441Slice(catalog, new Capture());
        control.StartActor(5, "Engine", 0);
        control.StartPolyobject(6, "Engine", 0);
        control.StartSector(7, 2, "Engine", 0);
        control.ChangeNodeData(99, 1, 0, 1, 0);
        control.ChangeNodeData(0, 1, 8, 0.5f, 11);
        var saved = control.CaptureState();
        Assert.True(saved[0].IsLooping);
        Assert.Equal(8, saved[0].Delay);
        Assert.Equal(0.5f, saved[0].Volume);
        Assert.Equal(11, saved[0].CurrentSound);
        var restored = VmSoundSequenceControl1441Slice.RestoreState(catalog, new Capture(), saved);
        Assert.Equal(saved.Select(node => node.Source), restored.CaptureState().Select(node => node.Source));
        Assert.Equal(1, VmSoundSequenceControl1441Slice.GetSequenceOffset(restored.CheckSector(7, 2)!));
        Assert.True(restored.SectorIsLooping(7));
        Assert.Throws<InvalidDataException>(() => restored.ChangeNodeData(0, 99, 0, 1, 0));
        Assert.Equal(8, restored.CaptureState()[0].Delay);
        Assert.Throws<InvalidDataException>(() =>
            VmSoundSequenceControl1441Slice.RestoreState(catalog, new Capture(),
                [saved[0] with { Parent = 0, Child = 0 }]));
        Assert.Throws<InvalidDataException>(() =>
            VmSoundSequenceControl1441Slice.RestoreState(catalog, new Capture(),
                [saved[0] with { SequenceName = "missing" }]));
    }

    [Fact]
    public void ModeComparisonsFollowNestedSelectionsAndDetectCycles()
    {
        var catalog = Compile([new("SNDSEQ", """
            :NoneSelected
            end
            [Root
            platform 12
            1 Route
            2 Motor
            3 Other
            ]
            [Route
            1 Motor
            ]
            :Motor
            end
            :Other
            end
            [CycleA
            1 CycleB
            ]
            [CycleB
            1 CycleA
            ]
            """)], null, false, ResolveSound);
        var control = new VmSoundSequenceControl1441Slice(catalog, new Capture());
        Assert.True(control.AreModesSame(12, Translation.Platform, 1, 2));
        Assert.False(control.AreModesSame("Root", 1, 3));
        Assert.True(control.AreModesSame("missing", 1, 2));
        Assert.Throws<InvalidDataException>(() => control.AreModesSame("CycleA", 1, 2));
    }

    private static int ResolveSound(string name) => name == "motor" ? 11 : 12;
}
