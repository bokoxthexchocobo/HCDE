using System.Numerics;
using static HCDE.Client.VmDoomSoundActions1447Slice;
using static HCDE.Client.VmDoomSoundDispatch1444Slice;
using MapPoint = HCDE.Client.VmOpenAlChannels1426Slice.Point;
using Flags = HCDE.Playsim.SimulationSoundFlags;

namespace HCDE.Client.Tests;

public class VmDoomSoundActions1447SliceTests
{
    private sealed class ShortLump : MemoryStream
    {
        public ShortLump() : base([1, 2, 3]) { }
        public override long Length => base.Length + 3;
    }

    private sealed class Recording : Host
    {
        private readonly Definition[] entries =
        [
            new("empty", 0), new("motor", 2, Lump: 20), new("alias", 0, Link: 1),
            new("group", 7, Link: 5, RandomHeader: true), new("player", 1, Link: 8, PlayerReserved: true),
            new("nested", 3, Link: 6, RandomHeader: true)
        ];
        public List<string> Calls { get; } = [];
        public List<string> Output { get; } = [];
        public List<int> Limits { get; } = [];
        public bool Network { get; set; }
        public bool Recursive { get; set; }
        public MapPoint? Spawned { get; private set; }
        public override int SoundCount => entries.Length;
        public override bool NetGame => Network;
        public override MapPoint? ConsolePawnPosition => new(1, 2, 3);
        public override Definition GetSound(int sound) => entries[sound];
        public override int FindSound(string name) => name == "motor" ? 1 : 0;
        public override IReadOnlyList<int> RandomChoices(int list) =>
            list == 5 ? [2, 5] : Recursive ? [3] : [1];
        public override int NextSoundRandom(int maximum) { Limits.Add(maximum); return maximum - 1; }
        public override string LumpShortName(int lump) => $"DS{lump}";
        public override Stream OpenSoundLump(int lump) { Calls.Add($"open:{lump}"); return new ShortLump(); }
        public override void CacheBaseSound(int sound) => Calls.Add($"cache:{sound}");
        public override int ResolveBaseSound(Source source, int sound, ref float attenuation)
        {
            Calls.Add($"resolve:{source.Kind}:{source.Id}:{sound}");
            attenuation *= 2;
            return 1;
        }
        public override int FindSkinnedSound(int? actorId, int sound) { Calls.Add($"skin:{actorId}:{sound}"); return 2; }
        public override Actor? SpawnSpeakerIcon(MapPoint position, bool allowReplacement)
        {
            Calls.Add($"spawn:{allowReplacement}");
            Spawned = position;
            return new Actor(9, 1, default);
        }
        public override void Print(string text) => Output.Add(text);
        public override void ResetSound() => Calls.Add("reset");
    }

    [Fact]
    public void ScriptEntrypointsForwardPackedFlagsAndDetachedCoordinates()
    {
        var backend = new VmDoomSoundDispatch1444SliceTests.Capture();
        var actions = new VmDoomSoundActions1447Slice(new Recording(), new(backend));
        Assert.Equal(0, actions.SoundAction(1, (int)Flags.Ui | 6, 0.5, 0.25, 1.5, 2));
        Assert.Equal(0, actions.StartSoundAction(1, 2, (int)Flags.NoPause, 1, 0, 1.2, 0));
        Assert.Equal(0, actions.StartAtAction(new(10, 20, 30), 1, 5, (int)Flags.Loop, 1, 0.5, 0.75, 3));
        Assert.Equal(new(new(SourceKind.None), 6, Flags.Ui, 1, 0.5f, 0.25f, 1.5f, 2), backend.Starts[0]);
        Assert.Equal(new(new(SourceKind.None), 2, Flags.NoPause, 1, 1, 0, 1.2f), backend.Starts[1]);
        Assert.Equal(new(new(SourceKind.Detached), 5, Flags.Loop, 1, 1, 0.5f, 0.75f, 3,
            new Vector3(10, 30, 20)), backend.Starts[2]);
    }

    [Fact]
    public void ResourcesUseSkinResolutionShortReadsAndSynchronizedReplacementChoices()
    {
        var host = new Recording();
        var actions = new VmDoomSoundActions1447Slice(host, new(new VmDoomSoundDispatch1444SliceTests.Capture()));
        actions.CacheSound(4);
        actions.CacheSound(1);
        var attenuation = 0.25f;
        Assert.Equal(2, actions.ResolveSound(new(SourceKind.Actor, 6), 4, ref attenuation));
        Assert.Equal(2, actions.ResolveSound(new(SourceKind.Sector, 7), 4, ref attenuation));
        Assert.Equal(0.25f, attenuation);
        Assert.Equal(1, actions.ResolveSound(new(SourceKind.Actor, 6), 1, ref attenuation));
        Assert.Equal(0.5f, attenuation);
        Assert.Equal(new byte[] { 1, 2, 3 }, actions.ReadSound(20));
        Assert.Equal(new[] { "cache:1", "skin:6:4", "skin::4", "resolve:Actor:6:1", "open:20" }, host.Calls);
        Assert.Equal(1, actions.PickReplacement(3));
        Assert.Equal(new[] { 2, 1 }, host.Limits);
        host.Recursive = true;
        Assert.Throws<InvalidDataException>(() => actions.PickReplacement(3));
    }

    [Fact]
    public void ConsoleCommandsListPlayLoopAndResetThroughTheHost()
    {
        var host = new Recording { Network = true };
        var backend = new VmDoomSoundDispatch1444SliceTests.Capture();
        var actions = new VmDoomSoundActions1447Slice(host, new(backend));
        actions.SoundListCommand();
        Assert.Contains("  0. empty **not present**\n", host.Output);
        Assert.Contains("  1. motor (DS20)\n", host.Output);
        Assert.Contains("  2. alias -> motor\n", host.Output);
        Assert.Contains("  3. group -> #5 { alias  nested }\n", host.Output);
        Assert.Contains("  4. player <<player sound 8>>\n", host.Output);
        Assert.Contains("    PitchMask = 7\n", host.Output);
        actions.PlaySoundCommand("unknown");
        Assert.Contains("'unknown' is not a sound\n", host.Output);
        actions.PlaySoundCommand("motor");
        Assert.Equal(Flags.Ui, Assert.Single(backend.Starts).Flags);
        actions.LoopSoundCommand("motor");
        Assert.Null(host.Spawned);
        host.Network = false;
        actions.LoopSoundCommand("motor");
        Assert.Equal(new MapPoint(1, 2, 35), host.Spawned);
        Assert.Equal(new Source(SourceKind.Actor, 9), backend.Starts[^1].Source);
        Assert.Equal(Flags.Loop, backend.Starts[^1].Flags);
        Assert.Equal(1.001f, backend.Starts[^1].Attenuation);
        actions.ResetSoundCommand();
        Assert.Equal(new[] { "spawn:True", "reset" }, host.Calls);
    }
}
