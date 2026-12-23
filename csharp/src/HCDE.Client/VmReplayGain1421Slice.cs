using System.Runtime.InteropServices;
using FileHandle = HCDE.Client.VmSoundFontReaders1416Slice.FileHandle;
using StreamInfo = HCDE.Client.VmMusicStreams1418Slice.StreamInfo;
using SampleType = HCDE.Client.VmMusicStreams1418Slice.SampleType;
using Channels = HCDE.Client.VmMusicStreams1418Slice.Channels;

namespace HCDE.Client;

/// <summary>Replay-gain config, measurement and manual command lifecycle from music.cpp.</summary>
public sealed class VmReplayGain1421Slice
{
    public abstract class Config : IDisposable
    {
        public abstract bool SetSection(string name, bool create);
        public abstract (string Key, string Value)? Next();
        public abstract void SetValue(string key, string value);
        public abstract void Write();
        public abstract void Dispose();
    }
    public abstract class Reader : IDisposable
    {
        public abstract void Dispose();
    }
    public abstract class Decoder : IDisposable
    {
        public abstract bool Start(int subsong, bool looping);
        public abstract StreamInfo GetFormat();
        public abstract bool Fill(Span<byte> buffer);
        public abstract void Dispose();
    }
    public abstract class Analyzer : IDisposable
    {
        public abstract int Initialize(int sampleRate);
        public abstract int Analyze(ReadOnlySpan<float> left, ReadOnlySpan<float> right, int channels);
        public abstract float TitleGain();
        public abstract void Dispose();
    }
    public sealed class Host
    {
        public required VmMusicStreams1418Slice Streams { get; init; }
        public required Action FluidGainCallback { get; init; }
        public required Action ModGainCallback { get; init; }
        public required Func<bool> CalculateMissing { get; init; }
        public required Func<string, FileHandle?> OpenMusic { get; init; }
        public required Func<FileHandle, long> FileLength { get; init; }
        // Wrapping takes file ownership; decoder opening takes reader ownership even on failure.
        public required Func<FileHandle, Reader> WrapReader { get; init; }
        public required Func<Reader, int, int, string, string> CacheKey { get; init; }
        public required Func<Reader, int, string, Decoder?> OpenDecoder { get; init; }
        public required Func<Analyzer> CreateAnalyzer { get; init; }
        public required Func<bool, string> AppDataPath { get; init; }
        public required Func<string, Config> OpenConfig { get; init; }
        public required Action<string> Print { get; init; }
    }
    private readonly Host host;
    public VmReplayGainCache Cache { get; }
    public string CurrentHash { get; set; } = string.Empty;
    public VmReplayGain1421Slice(Host host, VmReplayGainCache? cache = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        this.host = host; Cache = cache ?? new();
    }
    public void SaveGains()
    {
        var path = host.AppDataPath(true) + "/replaygain.ini";
        using var config = host.OpenConfig(path);
        if (config.SetSection("Gains", true))
            Cache.Save(entries => { foreach (var entry in entries) config.SetValue(entry.Key, entry.Value); });
        config.Write();
    }
    public void ReadGains() => Cache.ReadOnce(LoadGains);
    private IEnumerable<KeyValuePair<string, float>> LoadGains()
    {
        var path = host.AppDataPath(true) + "/replaygain.ini";
        using var config = host.OpenConfig(path);
        if (!config.SetSection("Gains", false)) yield break;
        while (config.Next() is { } entry)
            yield return new(entry.Key, VmReplayGainIni.ParseNumber(entry.Value));
    }
    public void SetGainCommand(IReadOnlyList<string> arguments) =>
        VmReplayGainCommand.Execute(host.Streams.PlayingSong is not null, CurrentHash, host.Streams.MusicVolume,
            arguments, Cache.Store, SaveGains, value => host.Streams.MusicVolume = value, host.Print);

    public void CheckReplayGain(string name, int device, string arguments)
    {
        var streams = host.Streams;
        streams.MusicVolume = 1; host.FluidGainCallback(); host.ModGainCallback();
        if (!streams.UseReplayGain) return;
        var file = host.OpenMusic(name);
        if (file is null) return;
        Reader reader;
        int length;
        var wrapped = false;
        try
        {
            length = unchecked((int)host.FileLength(file)); reader = host.WrapReader(file); wrapped = true;
        }
        finally { if (!wrapped) file.Dispose(); }
        var consumed = false;
        try
        {
            ReadGains();
            var hash = host.CacheKey(reader, length, device, arguments);
            if (hash.Length == 0) return;
            CurrentHash = hash;
            if (Cache.TryGet(hash, out var cached)) { streams.MusicVolume = VmReplayGain.DecibelsToAmplitude(cached); return; }
            if (!host.CalculateMissing()) return;
            consumed = true;
            StreamInfo format;
            VmReplayGainSamples samples;
            using (var decoder = host.OpenDecoder(reader, device, arguments))
            {
                if (decoder is null || !decoder.Start(0, false)) return;
                format = decoder.GetFormat();
                if (format.BufferSize == 0) return;
                samples = Collect(decoder, format);
            }
            using var analyzer = host.CreateAnalyzer();
            if (analyzer.Initialize(format.SampleRate) != 1) return;
            if (analyzer.Analyze(samples.Left.ToArray(), samples.Right.ToArray(), samples.Right.Count == 0 ? 1 : 2) != 1) return;
            var gain = analyzer.TitleGain();
            host.Print($"Calculated replay gain for {name} ({hash}) at {VmMusicNumberFormat.FixedSix(gain)} dB\n");
            Cache.Store(hash, gain); streams.MusicVolume = VmReplayGain.DecibelsToAmplitude(gain); SaveGains();
        }
        // Cache-only exits retain no decoder to own the wrapper.
        finally { if (!consumed) reader.Dispose(); }
    }
    private static VmReplayGainSamples Collect(Decoder decoder, StreamInfo format)
    {
        var samples = new VmReplayGainSamples(format.SampleRate, format.Channels == Channels.Stereo ? 2 : 1);
        var buffer = new byte[format.BufferSize];
        while (decoder.Fill(buffer))
        {
            if (format.Channels is Channels.Mono or Channels.Stereo)
            {
                if (format.SampleType == SampleType.Int16) samples.AppendInt16(MemoryMarshal.Cast<byte, short>(buffer));
                else if (format.SampleType == SampleType.Float32) samples.AppendFloat(MemoryMarshal.Cast<byte, float>(buffer));
            }
            if (samples.ExceedsAnalysisLimit) break;
        }
        return samples;
    }
}
