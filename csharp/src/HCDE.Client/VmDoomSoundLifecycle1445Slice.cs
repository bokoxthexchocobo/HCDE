using Environment = HCDE.Client.VmReverb1423Slice.Environment;
using Listener = HCDE.Client.VmOpenAlListener1430Slice.Listener;
using Point = HCDE.Client.VmOpenAlChannels1426Slice.Point;

namespace HCDE.Client;

/// <summary>Doom sound initialization, map transitions, and listener updates.</summary>
public sealed class VmDoomSoundLifecycle1445Slice(
    VmDoomSoundLifecycle1445Slice.Host host,
    VmSoundBackend1422Slice soundBackend,
    VmMusicLifecycle1419Slice music)
{
    public sealed record LevelInfo(string SoundInfo, string SoundSequence, IReadOnlyList<int> PrecacheSounds);
    public sealed record Level(LevelInfo? Info, IReadOnlyList<Environment?> Zones,
        IReadOnlyList<Action> PrecacheActors, VmSoundSequence1439Slice? Sequences)
    {
        public int LocalWorldTime { get; set; }
    }
    public sealed record Camera(int ActorId, double YawRadians, Point SoundPosition, int WaterLevel, int Zone);

    public abstract class Engine : IDisposable
    {
        public abstract void Initialize(ReadOnlyMemory<byte> curve);
        public abstract void Shutdown();
        public abstract void StopAllChannels();
        public abstract void UnloadAllSounds();
        public abstract void MarkAllUnused();
        public abstract void MarkUsed(int sound);
        public abstract void CacheMarkedSounds();
        public abstract void SetListener(Listener listener, int? actorId);
        public abstract void UpdateSounds(int levelTime);
        public abstract void Dispose();
    }

    public abstract class Host
    {
        public abstract Level PrimaryLevel { get; }
        public abstract IEnumerable<Level> AllLevels();
        public abstract IReadOnlyList<int> GamePrecacheSounds { get; }
        public abstract VmMusicLifecycle1419Slice.Callbacks MusicCallbacks { get; }
        public abstract Engine CreateEngine();
        public abstract bool CheckArgument(string name);
        public abstract void InitializeMusic(int state);
        public abstract void ApplyMasterVolume();
        public abstract int FindLump(string name);
        public abstract int FindFullName(string name);
        public abstract ReadOnlyMemory<byte> ReadLump(int lump);
        public abstract void ParseSoundInfo(bool redefine);
        public abstract void AddLocalSoundInfo(int lump);
        public abstract void ParseSoundSequences(int levelLump);
        public abstract bool Paused { get; }
        public abstract void Trace(string message);
    }

    private string lastSoundInfo = "";
    private string lastSoundSequence = "";
    public Engine? CurrentEngine { get; private set; }

    public void Initialize()
    {
        host.Trace("S_Init called");
        music.SetMusicCallbacks(host.MusicCallbacks);
        CurrentEngine ??= host.CreateEngine();
        soundBackend.InitSound();
        host.InitializeMusic(host.CheckArgument("-nomusic") || soundBackend.NoSound ? 1 : 0);
        host.ApplyMasterVolume();

        var curve = host.FindLump("SNDCURVE");
        CurrentEngine.Initialize(curve >= 0 ? host.ReadLump(curve) : ReadOnlyMemory<byte>.Empty);
    }

    public void Shutdown()
    {
        try
        {
            music.StopMusic(true);
            foreach (var level in host.AllLevels()) level.Sequences?.StopAll();
        }
        finally
        {
            try
            {
                if (CurrentEngine is { } engine)
                {
                    try { engine.Shutdown(); }
                    finally
                    {
                        try { engine.Dispose(); }
                        finally { CurrentEngine = null; }
                    }
                }
            }
            finally
            {
                music.LastSong = "";
                if (soundBackend.CurrentRenderer is not null) soundBackend.CloseSound();
            }
        }
    }

    public void StartLevel()
    {
        if (soundBackend.CurrentRenderer is null || CurrentEngine is not { } engine) return;
        engine.StopAllChannels();
        var info = host.PrimaryLevel.Info;
        var localInfo = info?.SoundInfo ?? "";
        var localSequence = info?.SoundSequence ?? "";
        var reloadInfo = info is null || !string.Equals(lastSoundInfo, localInfo, StringComparison.OrdinalIgnoreCase);
        if (reloadInfo)
        {
            engine.UnloadAllSounds();
            host.ParseSoundInfo(true);
            if (localInfo.Length != 0)
            {
                var lump = host.FindFullName(localInfo);
                if (lump >= 0) host.AddLocalSoundInfo(lump);
            }
        }

        if (reloadInfo || !string.Equals(lastSoundSequence, localSequence, StringComparison.OrdinalIgnoreCase))
            host.ParseSoundSequences(localSequence.Length == 0 ? -1 : host.FindFullName(localSequence));

        lastSoundInfo = localInfo;
        lastSoundSequence = localSequence;
    }

    public void PrecacheLevel(Level level)
    {
        if (soundBackend.CurrentRenderer is null || !ReferenceEquals(level, host.PrimaryLevel)) return;
        var engine = RequireEngine();
        engine.MarkAllUnused();
        foreach (var mark in level.PrecacheActors) mark();
        foreach (var sound in host.GamePrecacheSounds) engine.MarkUsed(sound);
        if (level.Info is { } info)
        {
            foreach (var sound in info.PrecacheSounds) engine.MarkUsed(sound);
        }
        engine.CacheMarkedSounds();
    }

    public void InitializeDefinitions()
    {
        lastSoundInfo = lastSoundSequence = "";
        host.ParseSoundInfo(false);
        host.ParseSoundSequences(-1);
    }

    private void SetListener(Engine engine, Camera? camera)
    {
        if (camera is null)
        {
            engine.SetListener(new(false, 0, default, default, false, null), null);
            return;
        }
        var zones = host.PrimaryLevel.Zones;
        if ((uint)camera.Zone >= (uint)zones.Count)
            throw new InvalidOperationException($"Listener zone {camera.Zone} is outside the primary level.");
        engine.SetListener(new(true, (float)camera.YawRadians, camera.SoundPosition, default,
            camera.WaterLevel == 3, zones[camera.Zone]), camera.ActorId);
    }

    public void Update(Camera? camera, int tics)
    {
        var engine = RequireEngine();
        SetListener(engine, camera);
        for (var tic = 0; tic < tics; tic++)
        {
            foreach (var level in host.AllLevels()) level.Sequences?.Update(host.Paused);
        }
        engine.UpdateSounds(host.PrimaryLevel.LocalWorldTime);
    }

    private Engine RequireEngine() => CurrentEngine ?? throw new InvalidOperationException("The sound engine is not initialized.");
}
