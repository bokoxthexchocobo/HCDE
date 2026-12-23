using System.Buffers.Binary;

namespace HCDE.Client;

/// <summary>Sound backend lifecycle, format labels and VOC loading from i_sound.cpp.</summary>
public sealed class VmSoundBackend1422Slice
{
    public enum Kind { Null, OpenAL, Eternity }
    public enum Color { Red, Orange }
    public sealed record SoundHandle(int Id);
    public sealed record RawSound(ReadOnlyMemory<byte>? Data, int Length, int Frequency, int Channels, int Bits, int LoopStart, int LoopEnd);
    public abstract class Renderer : IDisposable
    {
        public abstract bool IsValid();
        public abstract void Dispose();
    }
    public sealed class Host
    {
        public required Func<string> BackendName { get; init; }
        public required Func<string> ProgramDirectory { get; init; }
        public required Action<string> SetModuleDirectory { get; init; }
        public required Func<string, bool> CheckArgument { get; init; }
        public required Func<Kind, Renderer?> CreateRenderer { get; init; }
        public required Func<bool> OpenALPresent { get; init; }
        public required Func<bool> HasSoundEngine { get; init; }
        public required Action UnloadAllSounds { get; init; }
        public required Action ApplySfxVolume { get; init; }
        public required Action<string> Debug { get; init; }
        public required Action<Color, string> Print { get; init; }
        public required Func<RawSound, SoundHandle> LoadRaw { get; init; }
        public required Action<string> DebugError { get; init; }
    }
    private readonly Host host;
    private readonly bool noOpenAL;
    public Renderer? CurrentRenderer { get; private set; }
    public bool NoSound { get; private set; }
    public bool NoSfx { get; private set; }
    public VmSoundBackend1422Slice(Host host, bool noOpenAL = false)
    {
        ArgumentNullException.ThrowIfNull(host);
        this.host = host; this.noOpenAL = noOpenAL;
    }
    private Renderer CreateNull() => host.CreateRenderer(Kind.Null) ?? throw new InvalidOperationException("Null renderer factory returned no renderer.");
    public void InitSound()
    {
        host.Debug("I_InitSound called, backend=" + host.BackendName());
        host.SetModuleDirectory(host.ProgramDirectory());
        NoSound = host.CheckArgument("-nosound"); NoSfx = host.CheckArgument("-nosfx");
        CurrentRenderer = null;
        if (NoSound) { CurrentRenderer = CreateNull(); return; }
        if (string.Equals(host.BackendName(), "null", StringComparison.OrdinalIgnoreCase)) CurrentRenderer = CreateNull();
        else if (string.Equals(host.BackendName(), "eternity", StringComparison.OrdinalIgnoreCase)) CurrentRenderer = host.CreateRenderer(Kind.Eternity);
        else if (!noOpenAL)
        {
            if (host.OpenALPresent()) CurrentRenderer = host.CreateRenderer(Kind.OpenAL);
            else
            {
                host.Debug("OpenAL runtime not found");
                host.Print(Color.Orange, "OpenAL runtime not found. Put soft_oal.dll or OpenAL32.dll next to hcde.exe.\n");
            }
        }
        if (CurrentRenderer is null || !CurrentRenderer.IsValid())
        {
            CloseSound(); CurrentRenderer = CreateNull();
            host.Debug("Sound init failed. Using nosound."); host.Print(Color.Red, "Sound init failed. Using nosound.\n");
        }
        host.ApplySfxVolume();
    }
    public void CloseSound()
    {
        if (host.HasSoundEngine()) host.UnloadAllSounds();
        CurrentRenderer?.Dispose(); CurrentRenderer = null;
    }
    public static string GetSampleTypeName(int type) => type switch {
        0 => "Unsigned 8-bit", 1 => "Signed 16-bit", 2 => "32-bit float", _ => "(invalid sample type)" };
    public static string GetChannelConfigName(int channels) => channels switch {
        0 => "Mono", 1 => "Stereo", _ => "(invalid channel config)" };

    private readonly record struct Block(int Type, int Offset, int Size);
    public SoundHandle LoadSoundVoc(ReadOnlySpan<byte> source)
    {
        byte[]? decoded = null;
        var length = 0; var frequency = 0; var channels = 0; var bits = 0; var loopStart = -1; var loopEnd = -1;
        if (source.Length > 26 && source[..19].SequenceEqual("Creative Voice File"u8))
        {
            var codec = -1; var okay = true; var blocks = new List<Block>();
            for (var offset = 26; offset < source.Length;)
            {
                var type = source[offset];
                if (type == 0) break;
                if (source.Length - offset < 4) throw new InvalidDataException("Truncated VOC block header.");
                var size = source[offset + 1] | source[offset + 2] << 8 | source[offset + 3] << 16;
                offset += 4;
                if (size > source.Length - offset) throw new InvalidDataException("Truncated VOC block payload.");
                var payload = source.Slice(offset, size);
                var minimum = type switch { 1 => 2, 3 => 3, 8 => 4, 9 => 12, _ => 0 };
                if (size < minimum) throw new InvalidDataException("VOC block is shorter than its format header.");
                blocks.Add(new(type, offset, size));
                switch (type)
                {
                    case 1:
                        if (codec == -1 || codec == payload[1])
                        {
                            frequency = 1_000_000 / (256 - payload[0]); channels = 1; codec = payload[1];
                            if (codec == 0) bits = 8; else if (codec == 4) bits = 16; else okay = false;
                            length = checked(length + size - 2);
                        }
                        else okay = false;
                        break;
                    case 2:
                        if (codec == -1) okay = false;
                        length = checked(length + size); break;
                    case 3:
                        if (frequency == 1_000_000 / (256 - payload[2]))
                        {
                            var silence = 1 + BinaryPrimitives.ReadUInt16LittleEndian(payload);
                            if (codec == 0) length = checked(length + silence);
                            else if (codec == 4) length = checked(length + (silence << 1));
                            else okay = false;
                        }
                        else okay = false;
                        break;
                    case 4: case 5: break;
                    case 6: loopStart = length; break;
                    case 7: loopEnd = length; if (loopEnd < loopStart) okay = false; break;
                    case 8:
                        if (codec == -1)
                        {
                            codec = payload[2]; channels = 1 + payload[3];
                            frequency = 256_000_000 / (channels * (65536 - BinaryPrimitives.ReadUInt16LittleEndian(payload)));
                        }
                        else okay = false;
                        break;
                    case 9:
                        if (codec == -1)
                        {
                            frequency = BinaryPrimitives.ReadInt32LittleEndian(payload); bits = payload[4]; channels = payload[5];
                            codec = BinaryPrimitives.ReadUInt16LittleEndian(payload[6..]);
                            if (codec == 0) bits = 8; else if (codec == 4) bits = 16; else okay = false;
                            length = checked(length + size - 12);
                        }
                        else okay = false;
                        break;
                    default: okay = false; host.DebugError($"Unknown VOC block type {type}\n"); break;
                }
                offset += size;
            }
            if (okay && length > 0)
            {
                decoded = new byte[length]; var written = 0;
                foreach (var block in blocks)
                {
                    var payload = source.Slice(block.Offset, block.Size);
                    var skip = block.Type switch { 1 => 2, 9 => 12, _ => 0 };
                    if (block.Type is 1 or 2 or 9)
                    {
                        payload[skip..].CopyTo(decoded.AsSpan(written)); written += payload.Length - skip;
                    }
                    else if (block.Type == 3)
                    {
                        var silence = 1 + BinaryPrimitives.ReadUInt16LittleEndian(payload);
                        if (bits == 8) { decoded.AsSpan(written, silence).Fill(128); written += silence; }
                        // Native tests bits == -16 here; the accepted codec actually sets +16.
                        else if (bits == 16) { decoded.AsSpan(written, silence * 2).Clear(); written += silence * 2; }
                    }
                }
                if (written != length) throw new InvalidDataException("VOC decoded data length does not match its blocks.");
            }
        }
        ReadOnlyMemory<byte>? data = null;
        if (decoded is not null) data = decoded;
        return host.LoadRaw(new(data, length, frequency, channels, bits, loopStart, loopEnd));
    }
}
