using static HCDE.Client.VmDoomSoundLifecycle1445Slice;
using Environment = HCDE.Client.VmReverb1423Slice.Environment;
using Listener = HCDE.Client.VmOpenAlListener1430Slice.Listener;
using Seq = HCDE.Client.VmSoundSequence1439Slice;

namespace HCDE.Client.Tests;

public class VmDoomSoundLifecycle1445SliceTests
{
    private sealed class RecordingEngine(List<string> trace) : Engine
    {
        public Listener? Listener { get; private set; }
        public int? ListenerActor { get; private set; }
        public override void Initialize(ReadOnlyMemory<byte> curve) => trace.Add($"curve:{Convert.ToHexString(curve.Span)}");
        public override void Shutdown() => trace.Add("shutdown engine");
        public override void StopAllChannels() => trace.Add("stop channels");
        public override void UnloadAllSounds() => trace.Add("unload");
        public override void MarkAllUnused() => trace.Add("unmark");
        public override void MarkUsed(int sound) => trace.Add($"mark:{sound}");
        public override void CacheMarkedSounds() => trace.Add("cache");
        public override void SetListener(Listener listener, int? actorId)
        {
            Listener = listener;
            ListenerActor = actorId;
            trace.Add("listener");
        }
        public override void UpdateSounds(int levelTime) => trace.Add($"update:{levelTime}");
        public override void Dispose() => trace.Add("dispose engine");
    }

    private sealed class RecordingHost : Host
    {
        public List<string> TraceLog { get; } = [];
        public RecordingEngine Engine { get; }
        public Level Level { get; set; } = new(new("", "", []), [], [], null);
        public Level? Secondary { get; set; }
        public bool NoMusic { get; set; }
        public bool IsPaused { get; set; }
        public override Level PrimaryLevel => Level;
        public override IReadOnlyList<int> GamePrecacheSounds => [5];
        public override VmMusicLifecycle1419Slice.Callbacks MusicCallbacks { get; } = new(null, _ => 8);
        public override bool Paused => IsPaused;
        public RecordingHost() => Engine = new(TraceLog);
        public override IEnumerable<Level> AllLevels() => Secondary is null ? [Level] : [Level, Secondary];
        public override Engine CreateEngine() { TraceLog.Add("create engine"); return Engine; }
        public override bool CheckArgument(string name) => name == "-nomusic" && NoMusic;
        public override void InitializeMusic(int state) => TraceLog.Add($"init music:{state}");
        public override void ApplyMasterVolume() => TraceLog.Add("master volume");
        public override int FindLump(string name) => name == "SNDCURVE" ? 4 : -1;
        public override int FindFullName(string name) => name.ToLowerInvariant() switch { "local" => 6, "seq" => 7, _ => -1 };
        public override ReadOnlyMemory<byte> ReadLump(int lump) => new byte[] { (byte)lump };
        public override void ParseSoundInfo(bool redefine) => TraceLog.Add($"sndinfo:{redefine}");
        public override void AddLocalSoundInfo(int lump) => TraceLog.Add($"local:{lump}");
        public override void ParseSoundSequences(int levelLump) => TraceLog.Add($"sndseq:{levelLump}");
        public override void Trace(string message) => TraceLog.Add(message);
    }

    private sealed class Renderer(List<string> trace) : VmSoundBackend1422Slice.Renderer
    {
        public override bool IsValid() => true;
        public override void Dispose() => trace.Add("close renderer");
    }

    private sealed class EmptyPlaylist : VmMusicLifecycle1419Slice.Playlist
    {
        public override int Count => 0;
        public override int Position => 0;
        public override string? GetSong(int position) => null;
        public override int Advance() => 0;
        public override int Backup() => 0;
        public override void Clear() { }
    }

    private sealed class SequenceAudio(List<string> trace) : Seq.Backend
    {
        public override bool IsPlaying(Seq.Source source, int currentSound) => false;
        public override void Play(Seq.Source source, int sound, bool loop, float volume, float attenuation) =>
            trace.Add($"sequence:{source.Id}");
        public override void Stop(Seq.Source source) => trace.Add($"stop sequence:{source.Id}");
        public override uint RandomByte() => 0;
        public override int RandomBelow(uint maximum) => 0;
        public override void ReportCorruption(int sequence) => throw new InvalidOperationException();
    }

    [Fact]
    public void InitializationInstallsCallbacksAndShutdownOrdersMusicSequencesEngineAndRenderer()
    {
        var host = new RecordingHost { NoMusic = true };
        var lifecycle = Create(host, out var music);
        lifecycle.Initialize();
        Assert.Same(host.MusicCallbacks, music.MusicCallbacks);
        Assert.Equal(new[] { "S_Init called", "create engine", "create renderer", "sfx volume",
            "init music:1", "master volume", "curve:04" }, host.TraceLog);
        host.Level = host.Level with { Sequences = MakeSequence(host.TraceLog, 1) };
        music.Name = "track";
        lifecycle.Shutdown();
        Assert.Equal(new[] { "stop music", "close song", "stop sequence:1", "shutdown engine", "dispose engine",
            "close renderer" }, host.TraceLog.TakeLast(6));
        Assert.Equal("", music.LastSong);
        Assert.Null(lifecycle.CurrentEngine);
    }

    [Fact]
    public void LevelStartReloadsOnlyChangedDefinitionsAndPrecacheRespectsPrimaryLevel()
    {
        var host = new RecordingHost();
        var lifecycle = Create(host, out _);
        lifecycle.Initialize();
        host.TraceLog.Clear();
        lifecycle.InitializeDefinitions();
        host.Level = new(new("LOCAL", "SEQ", [8]), [], [() => host.TraceLog.Add("mark actor")], null);
        lifecycle.StartLevel();
        host.Level = host.Level with { Info = new("local", "seq", [8]) };
        lifecycle.StartLevel();
        host.Level = host.Level with { Info = new("local", "missing", [8]) };
        lifecycle.StartLevel();
        lifecycle.PrecacheLevel(host.Level with { });
        lifecycle.PrecacheLevel(host.Level);
        Assert.Equal(new[] { "sndinfo:False", "sndseq:-1", "stop channels", "unload", "sndinfo:True",
            "local:6", "sndseq:7", "stop channels", "stop channels", "sndseq:-1",
            "unmark", "mark actor", "mark:5", "mark:8", "cache" }, host.TraceLog);
    }

    [Fact]
    public void ListenerAndSequenceUpdatesFollowLevelTickOrderAndPauseState()
    {
        var host = new RecordingHost();
        var lifecycle = Create(host, out _);
        lifecycle.Initialize();
        var environment = new Environment("room", 3, false, new());
        host.Level = new(null, [environment], [], MakeSequence(host.TraceLog, 1)) { LocalWorldTime = 41 };
        host.Secondary = new(null, [], [], MakeSequence(host.TraceLog, 2));
        host.TraceLog.Clear();
        lifecycle.Update(new(7, 1.25, new(2, 3, 4), 3, 0), 2);
        Assert.Equal(new[] { "listener", "sequence:1", "sequence:2", "sequence:1", "sequence:2", "update:41" }, host.TraceLog);
        Assert.Equal(new Listener(true, 1.25f, new(2, 3, 4), default, true, environment), host.Engine.Listener);
        Assert.Equal(7, host.Engine.ListenerActor);
        host.TraceLog.Clear();
        host.IsPaused = true;
        lifecycle.Update(null, 2);
        Assert.Equal(new[] { "listener", "update:41" }, host.TraceLog);
        Assert.Equal(new Listener(false, 0, default, default, false, null), host.Engine.Listener);
        Assert.Null(host.Engine.ListenerActor);
    }

    private static Seq MakeSequence(List<string> trace, int actor)
    {
        var runtime = new Seq(new SequenceAudio(trace));
        runtime.AddDefinition(new(0, 0, 0, [(12u << 8) | (uint)Seq.Command.PlayRepeat]));
        runtime.Start(new(Seq.SourceKind.Actor, actor, 4), 0, 0);
        return runtime;
    }

    private static VmDoomSoundLifecycle1445Slice Create(RecordingHost host, out VmMusicLifecycle1419Slice music)
    {
        var streams = new VmMusicStreams1418Slice(new()
        {
            CreateStream = _ => null, GetStreamInfo = _ => throw new InvalidOperationException(), Fill = (_, _) => false,
            StopSong = _ => { }, StartSong = (_, _, _) => false, PauseSong = _ => { }, ResumeSong = _ => { },
            FluidGainCallback = () => { }, ModGainCallback = () => { }, MusicVolumeCallback = () => { },
            RelativeVolume = () => 1, SetRelativeVolume = _ => { }, LastError = () => null,
            StopMusic = _ => { }, Debug = _ => { }
        }) { PlayingSong = new(1) };
        music = new(new()
        {
            Streams = streams, Playlist = new EmptyPlaylist(), MusicEnabled = () => true, NoMusic = () => 0,
            MusicVolume = () => 1, FileExists = _ => false, OpenExternal = _ => null, CheckMusicLump = _ => -1,
            LumpLength = _ => 0, ReopenLump = _ => null, Print = _ => { }, ChangeMusic = _ => false, UpdateSong = _ => { },
            IsPlaying = _ => true, IsMidi = _ => false, StopSong = _ => host.TraceLog.Add("stop music"),
            CloseSong = _ => host.TraceLog.Add("close song")
        });
        VmDoomSoundLifecycle1445Slice? lifecycle = null;
        var renderer = new VmSoundBackend1422Slice(new()
        {
            BackendName = () => "null", ProgramDirectory = () => "", SetModuleDirectory = _ => { },
            CheckArgument = host.CheckArgument, CreateRenderer = _ =>
            {
                Assert.NotNull(lifecycle?.CurrentEngine);
                host.TraceLog.Add("create renderer");
                return new Renderer(host.TraceLog);
            },
            OpenALPresent = () => false, HasSoundEngine = () => lifecycle?.CurrentEngine is not null,
            UnloadAllSounds = host.Engine.UnloadAllSounds, ApplySfxVolume = () => host.TraceLog.Add("sfx volume"),
            Debug = _ => { }, Print = (_, _) => { }, LoadRaw = _ => new(0), DebugError = _ => { }
        });
        lifecycle = new(host, renderer, music);
        return lifecycle;
    }
}
