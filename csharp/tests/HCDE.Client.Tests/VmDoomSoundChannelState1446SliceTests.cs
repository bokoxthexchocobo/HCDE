using System.Numerics;
using System.Text.Json;
using static HCDE.Client.VmDoomSoundChannelState1446Slice;
using SourceKind = HCDE.Client.VmDoomSoundDispatch1444Slice.SourceKind;
using RolloffType = HCDE.Client.VmOpenAlStart1432Slice.RolloffType;
using Flags = HCDE.Playsim.SimulationSoundFlags;

namespace HCDE.Client.Tests;

public class VmDoomSoundChannelState1446SliceTests
{
    private sealed class Recording : Backend
    {
        public List<ActiveChannel> Channels { get; } = [];
        public List<string> Calls { get; } = [];
        public List<(Color Color, int X, int Y, string Text)> Draw { get; } = [];
        public bool FailPosition { get; set; }
        public int Height { get; set; } = 120;
        public override IReadOnlyList<ActiveChannel> ActiveChannels => Channels;
        public override Vector3 ListenerPosition => Vector3.Zero;
        public override int FontHeight => 8;
        public override int CleanYFactor => 1;
        public override int ViewportHeight => Height;
        public override uint GetPosition(ActiveChannel channel)
        {
            Calls.Add($"position:{channel.Handle}");
            if (FailPosition) throw new InvalidOperationException("Position unavailable");
            return (uint)(10 * channel.Handle);
        }
        public override float GetAudibility(ActiveChannel channel) => 0.25f;
        public override Vector3 CalculateOrigin(ActiveChannel channel) => new(3, 0, 4);
        public override string GetLumpShortName(int sound) => $"lump{sound}";
        public override void DrawText(Color color, int x, int y, string text) => Draw.Add((color, x, y, text));
        public override void Sync(bool paused) => Calls.Add($"sync:{paused}");
        public override void StopAllChannels() { Calls.Add("stop"); Channels.Clear(); }
        public override void RestoreChannel(ChannelState state)
        {
            Calls.Add($"restore:{state.Sound}");
            Channels.Insert(0, new(state.Sound, state));
        }
        public override void SetRestartTime(int tic) => Calls.Add($"restart:{tic}");
        public override void UpdateSounds() => Calls.Add("update");
    }

    [Fact]
    public void CaptureUsesSampleOffsetsAndRestorePreservesOrderAndLegacyPitch()
    {
        var backend = new Recording();
        backend.Channels.Add(new(5, Channel(SourceKind.Actor, 5) with { SourceId = 19, Pitch = 192 }));
        backend.Channels.Add(new(2, Channel(SourceKind.Detached, 2) with { Position = new(1, 2, 3), Pitch = 64 }));
        var codec = new VmDoomSoundChannelState1446Slice(backend);
        var snapshot = codec.Capture();
        Assert.Equal(new[] { "sync:True", "position:2", "position:5", "sync:False", "update" }, backend.Calls);
        Assert.Equal(new[] { 2, 5 }, snapshot.Select(state => state.Sound));
        Assert.Equal(new ulong[] { 20, 50 }, snapshot.Select(state => state.StartTime));
        Assert.All(backend.Channels, channel => Assert.Equal(999ul, channel.State.StartTime));

        var decoded = JsonSerializer.Deserialize<ChannelState[]>(JsonSerializer.Serialize(snapshot))!;
        Assert.Equal(snapshot.ToArray(), decoded);
        backend.Calls.Clear();
        codec.Restore(decoded, 4559, 27);
        Assert.Equal(new[] { "sync:True", "stop", "restore:2", "restore:5", "restart:29", "sync:False", "update" }, backend.Calls);
        Assert.Equal(new[] { 5, 2 }, backend.Channels.Select(channel => channel.State.Sound));
        Assert.Equal(new[] { 1.5f, 0.5f }, backend.Channels.Select(channel => channel.State.Pitch));
        Assert.All(backend.Channels, channel => Assert.Equal(Evicted | AbsoluteTime, channel.State.Flags));
        codec.DrawNoiseDebug();
        Assert.Equal(new[] { "lump2", "lump5" }, backend.Draw
            .Where(cell => cell.X == 0 && cell.Color == Color.Grey).Select(cell => cell.Text));
    }

    [Fact]
    public void RestoreValidatesBeforeStoppingAndCaptureFailureUnpauses()
    {
        var backend = new Recording { FailPosition = true };
        backend.Channels.Add(new(1, Channel(SourceKind.Sector, 1) with { SourceId = 9 }));
        var codec = new VmDoomSoundChannelState1446Slice(backend);
        Assert.Throws<InvalidDataException>(() => codec.Restore([Channel(SourceKind.Detached, 2)], 4560, 0));
        Assert.Single(backend.Channels);
        Assert.Empty(backend.Calls);
        Assert.Throws<InvalidOperationException>(() => codec.Capture());
        Assert.Equal(new[] { "sync:True", "position:1", "sync:False" }, backend.Calls);
        codec.Restore([Channel(SourceKind.Polyobject, 7) with { SourceId = 4, Pitch = 1.2f }], 4560, 0);
        Assert.Equal(1.2f, Assert.Single(backend.Channels).State.Pitch);
    }

    [Fact]
    public void DebugDrawShowsOldestFirstWithMapAxisOrderAndScreenLimit()
    {
        var backend = new Recording { Height = 73 };
        backend.Channels.Add(new(5, Channel(SourceKind.None, 5)));
        backend.Channels.Add(new(2, Channel(SourceKind.Actor, 2) with { Flags = (Flags)1 | Flags.Loop, DistanceScale = 2 }));
        var view = new VmDoomSoundChannelState1446Slice(backend);
        Assert.Equal("", view.SoundDebug());
        Assert.Contains((Color.Yellow, 0, 32, "*** SOUND DEBUG INFO ***"), backend.Draw);
        Assert.Contains((Color.Gold, 520, 40, "pos"), backend.Draw);
        Assert.Contains((Color.Brown, 0, 48, "lump2"), backend.Draw);
        Assert.Contains((Color.Brown, 70, 48, "3"), backend.Draw);
        Assert.Contains((Color.Brown, 120, 48, "4"), backend.Draw);
        Assert.Contains((Color.Brown, 170, 48, "0"), backend.Draw);
        Assert.Contains((Color.Brown, 260, 48, "5"), backend.Draw);
        Assert.Contains((Color.Brown, 460, 48, "0.2500"), backend.Draw);
        Assert.Contains((Color.Brown, 520, 48, "20"), backend.Draw);
        Assert.Contains("D3", backend.Draw.Single(cell => cell.X == 380 && cell.Y == 48).Text);
        Assert.Contains((Color.Grey, 0, 56, "lump5"), backend.Draw);
        Assert.Contains((Color.Grey, 260, 56, "---"), backend.Draw);
        backend.Draw.Clear();
        backend.Height = 65;
        view.DrawNoiseDebug();
        Assert.DoesNotContain(backend.Draw, item => item.Text == "lump5");
    }

    private static ChannelState Channel(SourceKind kind, int sound) =>
        new(kind, null, null, sound, sound + 10, 0.5f, 1f, 1f, 0, 4, 10, 2, 999, RolloffType.Logarithmic, 1, 256, 100);
}
