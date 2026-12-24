using System.Globalization;
using System.Numerics;
using SourceKind = HCDE.Client.VmDoomSoundDispatch1444Slice.SourceKind;
using RolloffType = HCDE.Client.VmOpenAlStart1432Slice.RolloffType;
using Point = HCDE.Client.VmOpenAlChannels1426Slice.Point;
using Flags = HCDE.Playsim.SimulationSoundFlags;

namespace HCDE.Client;

/// <summary>Active channel save state and the Doom sound debug display.</summary>
public sealed class VmDoomSoundChannelState1446Slice(VmDoomSoundChannelState1446Slice.Backend backend)
{
    private const Flags Is3D = (Flags)1;
    public const Flags Evicted = (Flags)2;
    private const Flags Area = (Flags)128;
    public const Flags AbsoluteTime = (Flags)1024;
    private const Flags Virtual = (Flags)2048;

    public enum Color { Yellow, Gold, Brown, Grey }
    public sealed record ChannelState(
        SourceKind Source, int? SourceId, Point? Position, int Sound, int OriginalSound, float Volume,
        float DistanceScale, float Pitch, Flags Flags, int EntityChannel, int Priority, int NearLimit,
        ulong StartTime, RolloffType RolloffType, float RolloffMin, float RolloffMax, float LimitRange);
    public sealed record ActiveChannel(int Handle, ChannelState State);

    public abstract class Backend
    {
        public abstract IReadOnlyList<ActiveChannel> ActiveChannels { get; }
        public abstract Vector3 ListenerPosition { get; }
        public abstract int FontHeight { get; }
        public abstract int CleanYFactor { get; }
        public abstract int ViewportHeight { get; }
        public abstract uint GetPosition(ActiveChannel channel);
        public abstract float GetAudibility(ActiveChannel channel);
        public abstract Vector3 CalculateOrigin(ActiveChannel channel);
        public abstract string GetLumpShortName(int sound);
        public abstract void DrawText(Color color, int x, int y, string text);
        public abstract void Sync(bool paused);
        public abstract void StopAllChannels();
        public abstract void RestoreChannel(ChannelState state);
        public abstract void SetRestartTime(int tic);
        public abstract void UpdateSounds();
    }

    private static readonly (int X, string Text)[] Columns =
    [
        (0, "name"), (70, "x"), (120, "y"), (170, "z"), (220, "vol"), (260, "dist"),
        (300, "chan"), (340, "pri"), (380, "flags"), (460, "aud"), (520, "pos")
    ];
    private static readonly (Flags Mask, char Label)[] DebugFlags =
    [
        (Is3D, '3'), (Flags.ListenerZ, 'Z'), (Flags.Ui, 'U'), (Flags.MaybeLocal, 'M'), (Flags.NoPause, 'N'),
        (Area, 'A'), (Flags.Loop, 'L'), (Evicted, 'E'), (Virtual, 'V')
    ];

    public IReadOnlyList<ChannelState> Capture()
    {
        ChannelState[] saved = [];
        Synchronized(() =>
        {
            var channels = backend.ActiveChannels;
            saved = new ChannelState[channels.Count];
            for (var index = channels.Count - 1; index >= 0; index--)
            {
                var channel = channels[index];
                saved[channels.Count - 1 - index] = SerializeSource(channel.State) with
                {
                    StartTime = backend.GetPosition(channel)
                };
            }
        });
        return saved;
    }

    public void Restore(IEnumerable<ChannelState> saved, int saveVersion, int worldTime)
    {
        var channels = saved.Select(state => SerializeSource(state) with
        {
            Pitch = saveVersion < 4560 ? state.Pitch / 128f : state.Pitch,
            Flags = state.Flags | Evicted | AbsoluteTime
        }).ToArray();

        Synchronized(() =>
        {
            backend.StopAllChannels();
            // The backend adds each restored channel at the head, restoring the original order.
            foreach (var channel in channels) backend.RestoreChannel(channel);
            backend.SetRestartTime(worldTime + 2);
        });
    }

    private static ChannelState SerializeSource(ChannelState state) => state.Source switch
    {
        SourceKind.None => state with { SourceId = null, Position = null },
        SourceKind.Actor or SourceKind.Sector or SourceKind.Polyobject => state with { Position = null },
        SourceKind.Detached when state.Position.HasValue => state with { SourceId = null },
        SourceKind.Detached => throw new InvalidDataException("Detached sound channel requires a position."),
        _ => throw new InvalidDataException($"Unknown sound source type {state.Source}.")
    };

    private void Synchronized(Action action)
    {
        backend.Sync(true);
        try { action(); }
        finally { backend.Sync(false); }
        backend.UpdateSounds();
    }

    public string SoundDebug()
    {
        DrawNoiseDebug();
        return "";
    }

    public void DrawNoiseDebug()
    {
        var y = 32 * backend.CleanYFactor;
        var rowHeight = backend.FontHeight;
        backend.DrawText(Color.Yellow, 0, y, "*** SOUND DEBUG INFO ***");
        y += rowHeight;
        foreach (var column in Columns) backend.DrawText(Color.Gold, column.X, y, column.Text);
        y += rowHeight;

        var channels = backend.ActiveChannels;
        if (channels.Count == 0) return;
        var listener = backend.ListenerPosition;
        for (var index = channels.Count - 1; index >= 0 && y < backend.ViewportHeight - 16; index--)
        {
            DrawChannel(channels[index], listener, y);
            y += rowHeight;
        }
    }

    private void DrawChannel(ActiveChannel channel, Vector3 listener, int y)
    {
        var state = channel.State;
        var origin = backend.CalculateOrigin(channel);
        var color = state.Flags.HasFlag(Flags.Loop) ? Color.Brown : Color.Grey;
        var spatial = state.Flags.HasFlag(Is3D);
        backend.DrawText(color, 0, y, backend.GetLumpShortName(state.Sound));
        backend.DrawText(color, 70, y, spatial ? Whole(origin.X) : "---");
        backend.DrawText(color, 120, y, spatial ? Whole(origin.Z) : "---");
        backend.DrawText(color, 170, y, spatial ? Whole(origin.Y) : "---");
        backend.DrawText(color, 260, y, spatial && state.DistanceScale > 0 ? Whole(Vector3.Distance(origin, listener)) : "---");
        backend.DrawText(color, 220, y, state.Volume.ToString("g2", CultureInfo.InvariantCulture));
        backend.DrawText(color, 300, y, state.EntityChannel.ToString(CultureInfo.InvariantCulture));
        backend.DrawText(color, 340, y, state.Priority.ToString(CultureInfo.InvariantCulture));
        var flags = string.Concat(DebugFlags.Select(flag => (state.Flags.HasFlag(flag.Mask) ? "D" : "M") + flag.Label));
        backend.DrawText(color, 380, y, flags);
        backend.DrawText(color, 460, y, backend.GetAudibility(channel).ToString("F4", CultureInfo.InvariantCulture));
        backend.DrawText(color, 520, y, backend.GetPosition(channel).ToString(CultureInfo.InvariantCulture));
    }

    private static string Whole(float value) => value.ToString("F0", CultureInfo.InvariantCulture);
}
