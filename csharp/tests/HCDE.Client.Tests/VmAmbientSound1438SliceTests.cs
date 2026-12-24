using HCDE.Gamedata;
using static HCDE.Client.VmAmbientSound1438Slice;

namespace HCDE.Client.Tests;

public class VmAmbientSound1438SliceTests
{
    private sealed class Capture : Backend
    {
        public List<string> Calls { get; } = [];
        public int ResolveCount { get; private set; }
        public override int ResolveSound(string name)
        {
            ResolveCount++;
            return name == "missing" ? 0 : 7;
        }
        public override uint GetMilliseconds(int sound) { Calls.Add($"length:{sound}"); return 1250; }
        public override float RandomUnit() { Calls.Add("random"); return 0.5f; }
        public override void TickActor(Actor actor) => Calls.Add("tick");
        public override void ActivateActor(Actor actor, Actor? activator) => Calls.Add($"activate:{activator?.Slot}");
        public override void DeactivateActor(Actor actor, Actor? activator) => Calls.Add($"deactivate:{activator?.Slot}");
        public override void DestroyActor(Actor actor) => Calls.Add("destroy");
        public override void MarkUsed(int sound) => Calls.Add($"mark:{sound}");
        public override void Play(Actor actor, int channel, bool loop, int sound, float volume, float attenuation) =>
            Calls.Add(FormattableString.Invariant($"play:{channel}:{loop}:{sound}:{volume}:{attenuation}"));
        public override void PlayWithDistances(Actor actor, int channel, bool loop, int sound, float volume,
            float minimum, float maximum) =>
            Calls.Add(FormattableString.Invariant($"distances:{channel}:{loop}:{sound}:{volume}:{minimum}:{maximum}"));
        public override void Stop(Actor actor, int channel) => Calls.Add($"stop:{channel}");
    }

    [Fact]
    public void ContinuousActorMarksLoopsAndStopsTheBodyChannel()
    {
        var backend = new Capture();
        var runtime = new VmAmbientSound1438Slice(backend);
        runtime.LoadDefinitions([Definition(3, "continuous")]);
        var actor = new Actor(3);
        runtime.MarkAmbientSounds(actor);
        runtime.MarkSound(12);
        runtime.Activate(actor, new Actor(5));
        Assert.Equal(1, actor.Countdown);
        runtime.Tick(actor);
        Assert.Equal(int.MaxValue, actor.Countdown);
        runtime.Tick(actor);
        runtime.Deactivate(actor, new Actor(5));
        runtime.Deactivate(actor, null);
        Assert.False(actor.Active);
        Assert.Equal(new[] { "mark:7", "mark:12", "activate:5", "tick", "play:4:True:7:0.75:-1",
            "tick", "deactivate:5", "stop:4", "deactivate:" }, backend.Calls);
    }

    [Fact]
    public void RandomActorReschedulesAndAppliesScaledRolloffWhenOneDistanceIsZero()
    {
        var backend = new Capture();
        var runtime = new VmAmbientSound1438Slice(backend);
        runtime.LoadDefinitions([Definition(3, "random") with { PeriodMinSeconds = 1, PeriodMaxSeconds = 3 }]);
        var actor = new Actor(3) { MaximumDistance = 50, DistanceScale = 2, VolumePercent = 200 };
        runtime.Activate(actor, null);
        Assert.Equal(70, actor.Countdown);
        actor.Countdown = 2;
        runtime.Tick(actor);
        Assert.Equal(1, actor.Countdown);
        runtime.Tick(actor);
        Assert.Equal(70, actor.Countdown);
        runtime.Deactivate(actor, null);
        Assert.Equal(new[] { "activate:", "random", "tick", "tick", "distances:4:False:7:1:0:100",
            "random", "deactivate:" }, backend.Calls);
    }

    [Fact]
    public void LengthFallbackIsCachedPerSlotAndMissingSoundsAreHandled()
    {
        var backend = new Capture();
        var runtime = new VmAmbientSound1438Slice(backend);
        runtime.LoadDefinitions([Definition(3, "legacy"), Definition(4, "legacy") with { LogicalSound = "missing" },
            Definition(5, "periodic") with { LogicalSound = "missing" }]);
        var first = new Actor(3) { MinimumDistance = 100, MaximumDistance = 10 };
        var other = new Actor(3);
        runtime.Activate(first, null);
        runtime.Activate(other, null);
        runtime.Tick(first);
        Assert.Equal(43, first.Countdown);
        Assert.Single(backend.Calls, call => call == "length:7");
        Assert.Contains("play:4:False:7:0.75:-1", backend.Calls);

        var absent = new Actor(9);
        runtime.MarkAmbientSounds(absent);
        runtime.Activate(absent, null);
        Assert.False(absent.Active);
        var invalid = new Actor(4);
        runtime.Activate(invalid, null);
        Assert.False(invalid.Active);
        var periodic = new Actor(5);
        runtime.Activate(periodic, null);
        runtime.Tick(periodic);
        Assert.Equal(3, backend.Calls.Count(call => call == "destroy"));
        Assert.Equal(3, backend.ResolveCount);
    }

    private static SndInfoAmbientSound Definition(int index, string mode) =>
        new(index, "wind", "surround", -1, mode, 0, 0, 0.75f);
}
