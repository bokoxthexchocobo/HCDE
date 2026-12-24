using System.Numerics;
using HCDE.Playsim;
using MapPoint = HCDE.Client.VmOpenAlChannels1426Slice.Point;
using Rolloff = HCDE.Client.VmOpenAlStart1432Slice.Rolloff;
using RolloffType = HCDE.Client.VmOpenAlStart1432Slice.RolloffType;
using Flags = HCDE.Playsim.SimulationSoundFlags;

namespace HCDE.Client;

/// <summary>Gameplay sound dispatch and emitter controls from s_doomsound.cpp.</summary>
public sealed class VmDoomSoundDispatch1444Slice(VmDoomSoundDispatch1444Slice.Backend backend)
{
    private const int WeaponChannel = 1;
    private const int AutoChannel = 0;
    private const int ChannelMask = 7;
    public const Flags Rumble = (Flags)0x40000;

    public enum SourceKind { None, Actor, Sector, Polyobject, Detached }
    public readonly record struct Source(SourceKind Kind, int Id = 0);
    public sealed record Actor(int Id, int Level, Vector3 SoundPosition, bool Dying = false, bool SilentSector = false,
        bool LocalView = false, int? PlayerPawn = null, int? MissileOwnerPawn = null);
    public sealed record Request(Source Source, int Channel, Flags Flags, int Sound, float Volume, float Attenuation,
        float Pitch = 0, float StartTime = 0, Vector3? Position = null, Rolloff? Rolloff = null);

    public sealed class Channel
    {
        public SourceKind Kind { get; init; }
        public int? SourceId { get; set; }
        public bool HasRendererChannel { get; init; }
        public bool Evicted { get; init; }
    }

    public abstract class Backend
    {
        public abstract int PrimaryLevel { get; }
        public abstract bool SilentPickup { get; }
        public abstract bool MagicSilence { get; }
        public abstract bool CutOffRelinkedSound { get; }
        public abstract bool ActionRumble { get; }
        public abstract int? LocalPawn { get; }
        public abstract int? Camera { get; }
        public abstract bool IsListener(Actor actor);
        public abstract void Start(Request request);
        public abstract void Stop(Source source, int channel);
        public abstract void StopActorRange(Source source, int minimum, int maximum);
        public abstract void StopChannel(Channel? channel);
        public abstract void Relink(Source source, int? toActor, Vector3? detachedPosition);
        public abstract void ChangeVolume(Source source, int channel, double volume);
        public abstract void ChangePitch(Source source, int channel, double pitch);
        public abstract bool IsPlaying(Source source, int sound);
        public abstract bool IsPlayingOnChannel(Source source, int channel, int sound);
    }

    public void Sound(int channel, Flags flags, int sound, float volume, float attenuation) =>
        SoundPitch(channel, flags, sound, volume, attenuation, 0, 0);

    public void SoundPitch(int channel, Flags flags, int sound, float volume, float attenuation, float pitch, float startTime) =>
        backend.Start(new(new(SourceKind.None), channel, flags, sound, volume, attenuation, pitch, startTime));

    private bool VerifyActorSound(Actor actor, ref int channel, Flags flags)
    {
        if (actor.Dying || actor.SilentSector || actor.Level != backend.PrimaryLevel) return false;
        if (flags.HasFlag(Flags.MaybeLocal) && backend.SilentPickup && !backend.IsListener(actor)) return false;
        if (backend.MagicSilence) channel = WeaponChannel;
        return true;
    }

    public void SoundActor(Actor? actor, int channel, Flags flags, int sound, float volume, float attenuation) =>
        SoundPitchActor(actor, channel, flags, sound, volume, attenuation, 0);

    public void SoundPitchActor(Actor? actor, int channel, Flags flags, int sound, float volume, float attenuation,
        float pitch, float startTime = 0)
    {
        if (actor is null) return;
        if (flags.HasFlag(Flags.NoRumble)) flags &= ~Rumble;
        else if (!flags.HasFlag(Rumble) && backend.ActionRumble &&
            (IsLocalPawn(actor.PlayerPawn) || IsLocalPawn(actor.MissileOwnerPawn)))
            flags |= Rumble;

        if (VerifyActorSound(actor, ref channel, flags))
            backend.Start(new(ActorSource(actor), channel, flags, sound, volume, attenuation, pitch, startTime));
    }

    public void SoundMinMaxDistance(Actor? actor, int channel, Flags flags, int sound, float volume,
        float minimum, float maximum)
    {
        if (actor is not null && VerifyActorSound(actor, ref channel, flags))
            backend.Start(new(ActorSource(actor), channel, flags, sound, volume, 1,
                Rolloff: new(RolloffType.Linear, minimum, maximum, 0)));
    }

    public void SoundSector(int sector, int level, int channel, Flags flags, int sound, float volume, float attenuation)
    {
        if (level == backend.PrimaryLevel)
            backend.Start(new(new(SourceKind.Sector, sector), channel, flags, sound, volume, attenuation));
    }

    public void SoundPolyobject(int polyobject, int level, int channel, Flags flags, int sound, float volume, float attenuation)
    {
        if (level == backend.PrimaryLevel)
            backend.Start(new(new(SourceKind.Polyobject, polyobject), channel, flags, sound, volume, attenuation));
    }

    public void SoundAt(int level, MapPoint position, int channel, Flags flags, int sound, float volume, float attenuation)
    {
        if (level == backend.PrimaryLevel)
            SoundPitchAt(position, channel, flags, sound, volume, attenuation, 0, 0);
    }

    internal void SoundPitchAt(MapPoint position, int channel, Flags flags, int sound, float volume, float attenuation,
        float pitch, float startTime) =>
        backend.Start(new(new(SourceKind.Detached), channel, flags, sound, volume, attenuation, pitch, startTime,
            Position: VmDoomSoundSpatial1443Slice.ToSound(position)));

    public void PlaySound(Actor? actor, int channel, Flags flags, int sound, float volume, float attenuation) =>
        PlaySoundPitch(actor, channel, flags, sound, volume, attenuation, 0, 0);

    public void PlaySoundPitch(Actor? actor, int channel, Flags flags, int sound, float volume, float attenuation,
        float pitch, float startTime)
    {
        if (actor is null || actor.SilentSector || actor.Level != backend.PrimaryLevel) return;
        var noStop = flags.HasFlag(Flags.NoStop);
        if (!flags.HasFlag(Flags.Local))
        {
            if (noStop && IsActorPlaying(actor, channel, sound)) return;
            SoundPitchActor(actor, channel, flags, sound, volume, attenuation, pitch, startTime);
        }
        else if (actor.LocalView && (!noStop || !backend.IsPlayingOnChannel(new(SourceKind.None), channel, sound)))
        {
            SoundPitch(channel, flags, sound, volume, 0, pitch, startTime);
        }
    }

    public void StartAction(Actor? actor, int sound, int channel, int flags, double volume, double attenuation,
        double pitch, double startTime) =>
        PlaySoundPitch(actor, channel, (Flags)flags, sound, (float)volume, (float)attenuation, (float)pitch, (float)startTime);

    public void PlayAction(Actor? actor, int sound, int channel, double volume, bool looping, double attenuation,
        bool local, double pitch)
    {
        if (looping) channel |= (int)(Flags.Loop | Flags.NoStop);
        if (local) channel |= (int)Flags.Local;
        StartAction(actor, sound, channel & ChannelMask, channel & ~ChannelMask, volume, attenuation, pitch, 0);
    }

    public void StopActor(Actor actor, int channel) => Stop(ActorSource(actor), channel);
    public void StopSector(int sector, int channel) => Stop(new(SourceKind.Sector, sector), channel);
    public void StopPolyobject(int polyobject, int channel) => Stop(new(SourceKind.Polyobject, polyobject), channel);
    private void Stop(Source source, int channel) => backend.Stop(source, backend.MagicSilence ? -1 : channel);

    public void StopActorRange(Actor actor, int minimum, int maximum) =>
        backend.StopActorRange(ActorSource(actor), minimum, maximum);

    public void StopChannel(Channel? channel)
    {
        if (channel is { HasRendererChannel: true, Evicted: false, Kind: SourceKind.Actor })
            channel.SourceId = null;
        backend.StopChannel(channel);
    }

    public void Relink(Actor from, Actor? to) =>
        backend.Relink(ActorSource(from), to?.Id, backend.CutOffRelinkedSound ? null : from.SoundPosition);

    public void ChangeActorVolume(Actor actor, int channel, double volume) =>
        backend.ChangeVolume(ActorSource(actor), backend.MagicSilence ? -1 : channel, volume);

    public void ChangeActorPitch(Actor actor, int channel, double pitch) =>
        backend.ChangePitch(ActorSource(actor), channel, pitch);

    public bool IsActorPlaying(Actor actor, int channel, int sound) =>
        backend.IsPlayingOnChannel(ActorSource(actor), backend.MagicSilence ? AutoChannel : channel, sound);

    public bool GetActorPlayingInfo(Actor actor, int sound) => backend.IsPlaying(ActorSource(actor), sound);
    public bool GetSectorPlayingInfo(int sector, int sound) => backend.IsPlaying(new(SourceKind.Sector, sector), sound);
    public bool GetPolyobjectPlayingInfo(int polyobject, int sound) => backend.IsPlaying(new(SourceKind.Polyobject, polyobject), sound);

    private bool IsLocalPawn(int? pawn) => pawn is int id && (id == backend.LocalPawn || id == backend.Camera);
    private static Source ActorSource(Actor actor) => new(SourceKind.Actor, actor.Id);
}
