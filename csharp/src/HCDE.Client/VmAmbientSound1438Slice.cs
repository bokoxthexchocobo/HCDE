using HCDE.Gamedata;
using HCDE.Playsim;

namespace HCDE.Client;

/// <summary>Ambient actor playback and sound marking from s_advsound.cpp.</summary>
public sealed class VmAmbientSound1438Slice(VmAmbientSound1438Slice.Backend backend)
{
    private const int BodyChannel = 4;
    private const int NoSound = 0;

    public sealed class Actor(int slot)
    {
        public int Slot { get; set; } = slot;
        public int VolumePercent { get; set; }
        public int MinimumDistance { get; set; }
        public int MaximumDistance { get; set; }
        public int DistanceScale { get; set; }
        public int Countdown { get; set; }
        public bool Active { get; set; }
    }

    public abstract class Backend
    {
        public abstract int ResolveSound(string name);
        public abstract uint GetMilliseconds(int sound);
        public abstract float RandomUnit();
        public abstract void TickActor(Actor actor);
        public abstract void ActivateActor(Actor actor, Actor? activator);
        public abstract void DeactivateActor(Actor actor, Actor? activator);
        public abstract void DestroyActor(Actor actor);
        public abstract void MarkUsed(int sound);
        public abstract void Play(Actor actor, int channel, bool loop, int sound, float volume, float attenuation);
        public abstract void PlayWithDistances(Actor actor, int channel, bool loop, int sound, float volume,
            float minimum, float maximum);
        public abstract void Stop(Actor actor, int channel);
    }

    private enum Mode { ByLength, Random, Periodic, Continuous }

    private sealed class Ambient(Mode mode, int sound, float volume, float attenuation, int minimum, int maximum)
    {
        public Mode Mode { get; } = mode;
        public int Sound { get; } = sound;
        public float Volume { get; } = volume;
        public float Attenuation { get; } = attenuation;
        public int MinimumTicks { get; set; } = minimum;
        public int MaximumTicks { get; } = maximum;
    }

    private readonly Dictionary<int, Ambient> ambients = [];

    public void LoadDefinitions(IEnumerable<SndInfoAmbientSound> definitions)
    {
        ambients.Clear();
        foreach (var definition in definitions)
        {
            var mode = definition.Mode.ToLowerInvariant() switch
            {
                "continuous" => Mode.Continuous,
                "random" => Mode.Random,
                "periodic" => Mode.Periodic,
                _ => Mode.ByLength
            };
            ambients[definition.Index] = new(mode, backend.ResolveSound(definition.LogicalSound),
                definition.Volume, (float)(definition.Attenuation ?? 0),
                (int)(definition.PeriodMinSeconds * GameTicClock.TicRate),
                (int)(definition.PeriodMaxSeconds * GameTicClock.TicRate));
        }
    }

    public void MarkSound(int sound) => backend.MarkUsed(sound);

    public void MarkAmbientSounds(Actor actor)
    {
        if (ambients.TryGetValue(actor.Slot, out var ambient)) MarkSound(ambient.Sound);
    }

    private int GetTicker(Ambient ambient) => ambient.Mode switch
    {
        Mode.Continuous => 1,
        Mode.Random => (int)(backend.RandomUnit() * (ambient.MaximumTicks - ambient.MinimumTicks))
            + ambient.MinimumTicks,
        _ => ambient.MinimumTicks
    };

    public void Tick(Actor actor)
    {
        backend.TickActor(actor);
        if (actor.Countdown > 0 && --actor.Countdown > 0) return;
        if (!actor.Active || !ambients.TryGetValue(actor.Slot, out var ambient)) return;
        if (ambient.Sound == NoSound)
        {
            backend.DestroyActor(actor);
            return;
        }

        var loop = ambient.Mode == Mode.Continuous;
        var volumeScale = actor.VolumePercent == 0 ? 1f : actor.VolumePercent / 100f;
        var volume = Math.Clamp(ambient.Volume * volumeScale, 0f, 1f);
        if ((actor.MinimumDistance | actor.MaximumDistance) == 0 || actor.MinimumDistance > actor.MaximumDistance)
        {
            backend.Play(actor, BodyChannel, loop, ambient.Sound, volume, ambient.Attenuation);
        }
        else
        {
            var scale = actor.DistanceScale > 0 ? (float)actor.DistanceScale : 1f;
            backend.PlayWithDistances(actor, BodyChannel, loop, ambient.Sound, volume,
                actor.MinimumDistance * scale, actor.MaximumDistance * scale);
        }

        actor.Countdown = loop ? int.MaxValue : actor.Countdown + GetTicker(ambient);
    }

    public void Activate(Actor actor, Actor? activator)
    {
        backend.ActivateActor(actor, activator);
        if (!ambients.TryGetValue(actor.Slot, out var ambient))
        {
            backend.DestroyActor(actor);
            return;
        }
        if (actor.Active) return;
        if (ambient.Mode == Mode.ByLength && ambient.MinimumTicks == 0)
        {
            if (ambient.Sound <= NoSound)
            {
                backend.DestroyActor(actor);
                return;
            }
            ambient.MinimumTicks = (int)(backend.GetMilliseconds(ambient.Sound) * (long)GameTicClock.TicRate / 1000);
        }
        actor.Countdown = ambient.Mode == Mode.ByLength ? 0 : GetTicker(ambient);
        actor.Active = true;
    }

    public void Deactivate(Actor actor, Actor? activator)
    {
        backend.DeactivateActor(actor, activator);
        if (!actor.Active) return;
        actor.Active = false;
        if (ambients.TryGetValue(actor.Slot, out var ambient) && ambient.Mode == Mode.Continuous)
            backend.Stop(actor, BodyChannel);
    }
}
