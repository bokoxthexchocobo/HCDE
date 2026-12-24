using System.Numerics;
using static HCDE.Client.VmDoomSoundDispatch1444Slice;
using Flags = HCDE.Playsim.SimulationSoundFlags;
using RolloffType = HCDE.Client.VmOpenAlStart1432Slice.RolloffType;

namespace HCDE.Client.Tests;

public class VmDoomSoundDispatch1444SliceTests
{
    internal sealed class Capture : Backend
    {
        public List<Request> Starts { get; } = [];
        public List<(Source Source, int Channel, int Sound)> Queries { get; } = [];
        public List<(Source Source, int Channel)> Stops { get; } = [];
        public List<(Source Source, int? To, Vector3? Position)> Relinks { get; } = [];
        public List<(string Operation, Source Source, int Channel, double Value)> Changes { get; } = [];
        public List<int?> StoppedChannelSourceIds { get; } = [];
        public bool SilentPickups { get; set; }
        public bool Magic { get; set; }
        public bool CutOff { get; set; }
        public bool Occupied { get; set; }
        public override int PrimaryLevel => 1;
        public override bool SilentPickup => SilentPickups;
        public override bool MagicSilence => Magic;
        public override bool CutOffRelinkedSound => CutOff;
        public override bool ActionRumble => true;
        public override int? LocalPawn => 7;
        public override int? Camera => 8;
        public override bool IsListener(Actor actor) => actor.Id == Camera;
        public override void Start(Request request) => Starts.Add(request);
        public override void Stop(Source source, int channel) => Stops.Add((source, channel));
        public override void StopActorRange(Source source, int minimum, int maximum) => Changes.Add(("range", source, minimum, maximum));
        public override void StopChannel(Channel? channel) => StoppedChannelSourceIds.Add(channel?.SourceId);
        public override void Relink(Source source, int? toActor, Vector3? detachedPosition) =>
            Relinks.Add((source, toActor, detachedPosition));
        public override void ChangeVolume(Source source, int channel, double volume) => Changes.Add(("volume", source, channel, volume));
        public override void ChangePitch(Source source, int channel, double pitch) => Changes.Add(("pitch", source, channel, pitch));
        public override bool IsPlaying(Source source, int sound) => IsPlayingOnChannel(source, -1, sound);
        public override bool IsPlayingOnChannel(Source source, int channel, int sound)
        {
            Queries.Add((source, channel, sound));
            return Occupied;
        }
    }

    private static Actor Player => new(7, 1, new(3, 4, 5), LocalView: true, PlayerPawn: 7);

    [Fact]
    public void ActorDispatchAppliesPickupCompatibilityAndRumblePrecedence()
    {
        var backend = new Capture { SilentPickups = true, Magic = true };
        var dispatch = new VmDoomSoundDispatch1444Slice(backend);
        dispatch.SoundActor(Player, 4, Flags.MaybeLocal, 20, 1, 1);
        dispatch.SoundActor(Player with { Dying = true }, 4, 0, 20, 1, 1);
        dispatch.SoundActor(Player with { SilentSector = true }, 4, 0, 20, 1, 1);
        dispatch.SoundActor(Player with { Level = 2 }, 4, 0, 20, 1, 1);
        Assert.Empty(backend.Starts);

        dispatch.SoundPitchActor(Player with { Id = 8 }, 4, Flags.MaybeLocal | Flags.NoRumble | Rumble, 20, 1, 1, 1.2f, 0.4f);
        var first = Assert.Single(backend.Starts);
        Assert.Equal(1, first.Channel);
        Assert.Equal(Flags.MaybeLocal | Flags.NoRumble, first.Flags);
        Assert.Equal(0.4f, first.StartTime);
        dispatch.SoundActor(new(9, 1, default, MissileOwnerPawn: 8), 4, 0, 20, 1, 1);
        Assert.Equal(Rumble, backend.Starts[^1].Flags);
    }

    [Fact]
    public void LocalAndLegacyActionsResolveChannelAndCheckNoStopBeforePlaying()
    {
        var backend = new Capture { Occupied = true, Magic = true };
        var dispatch = new VmDoomSoundDispatch1444Slice(backend);
        dispatch.PlaySound(Player, 4, Flags.NoStop, 31, 1, 1);
        Assert.Equal((new Source(SourceKind.Actor, 7), 0, 31), Assert.Single(backend.Queries));
        dispatch.PlayAction(Player, 31, 4, 1, true, 2, true, 0.8);
        Assert.Empty(backend.Starts);
        Assert.Equal((new Source(SourceKind.None), 4, 31), backend.Queries[^1]);
        backend.Occupied = false;
        dispatch.PlayAction(Player with { LocalView = false }, 31, 4, 1, true, 2, true, 0.8);
        Assert.Empty(backend.Starts);
        dispatch.PlayAction(Player, 31, 4, 1, true, 2, true, 0.8);
        var request = Assert.Single(backend.Starts);
        Assert.Equal(new Source(SourceKind.None), request.Source);
        Assert.Equal(Flags.Local | Flags.Loop | Flags.NoStop, request.Flags);
        Assert.Equal(0, request.Attenuation);
        Assert.Equal(0.8f, request.Pitch);
        dispatch.Sound(3, Flags.Ui, 32, 1, 0);
        Assert.Equal(0, backend.Starts[^1].Pitch);
    }

    [Fact]
    public void LevelDispatchAndActorDistanceOverridePreserveEmitterData()
    {
        var backend = new Capture();
        var dispatch = new VmDoomSoundDispatch1444Slice(backend);
        dispatch.SoundSector(2, 8, 4, 0, 21, 1, 1);
        dispatch.SoundPolyobject(3, 8, 4, 0, 21, 1, 1);
        dispatch.SoundAt(8, new(1, 2, 3), 4, 0, 21, 1, 1);
        Assert.Empty(backend.Starts);
        dispatch.SoundSector(2, 1, 4, 0, 21, 1, 1);
        dispatch.SoundPolyobject(3, 1, 4, 0, 21, 1, 1);
        dispatch.SoundAt(1, new(1, 2, 3), 4, 0, 21, 1, 1);
        dispatch.SoundMinMaxDistance(Player, 4, 0, 21, 1, 20, 300);
        Assert.Equal(new[] { SourceKind.Sector, SourceKind.Polyobject, SourceKind.Detached, SourceKind.Actor },
            backend.Starts.Select(start => start.Source.Kind));
        Assert.Equal(new Vector3(1, 3, 2), backend.Starts[2].Position);
        var rolloff = backend.Starts[3].Rolloff!.Value;
        Assert.Equal(RolloffType.Linear, rolloff.Type);
        Assert.Equal(20, rolloff.MinDistance);
        Assert.Equal(300, rolloff.MaxDistance);
        Assert.Equal(1, backend.Starts[3].Attenuation);
    }

    [Fact]
    public void StopRelinkAndChangeUseTheirOwnCompatibilityRules()
    {
        var backend = new Capture { Magic = true };
        var dispatch = new VmDoomSoundDispatch1444Slice(backend);
        var actor = new Source(SourceKind.Actor, 7);
        var sector = new Source(SourceKind.Sector, 2);
        var polyobject = new Source(SourceKind.Polyobject, 3);
        dispatch.StopActor(Player, 4);
        dispatch.StopSector(2, 4);
        dispatch.StopPolyobject(3, 4);
        Assert.Equal(new[] { (actor, -1), (sector, -1), (polyobject, -1) }, backend.Stops);
        dispatch.StopActorRange(Player, 2, 6);
        dispatch.ChangeActorVolume(Player, 4, 0.5);
        dispatch.ChangeActorPitch(Player, 4, 1.5);
        Assert.Equal(new[] { ("range", actor, 2, 6d), ("volume", actor, -1, 0.5), ("pitch", actor, 4, 1.5) }, backend.Changes);
        dispatch.Relink(Player, null);
        backend.CutOff = true;
        dispatch.Relink(Player, Player with { Id = 9 });
        Assert.Equal((actor, null, new Vector3(3, 4, 5)), backend.Relinks[0]);
        Assert.Equal((actor, 9, null), backend.Relinks[1]);
        dispatch.StopChannel(new() { Kind = SourceKind.Actor, SourceId = 7, HasRendererChannel = true });
        dispatch.StopChannel(new() { Kind = SourceKind.Actor, SourceId = 7, HasRendererChannel = true, Evicted = true });
        Assert.Equal(new int?[] { null, 7 }, backend.StoppedChannelSourceIds);
        dispatch.GetActorPlayingInfo(Player, 10);
        dispatch.GetSectorPlayingInfo(2, 10);
        dispatch.GetPolyobjectPlayingInfo(3, 10);
        Assert.Equal(new[] { (actor, -1, 10), (sector, -1, 10), (polyobject, -1, 10) }, backend.Queries);
    }
}
