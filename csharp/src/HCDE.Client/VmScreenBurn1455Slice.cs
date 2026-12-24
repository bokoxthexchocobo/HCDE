using Wipe = HCDE.Client.VmScreenWipe1454Slice;

namespace HCDE.Client;

/// <summary>Effect selection and burn-mask simulation from wipe.cpp.</summary>
public sealed class VmScreenBurn1455Slice(Func<byte> nextRandom, VmScreenBurn1455Slice.Backend backend)
{
    public interface Backend
    {
        Mask CreateMask(int width, int height);
        void ClearTextureLayers(Wipe.Texture texture);
        void AddTextureLayer(Wipe.Texture texture, Mask mask);
        void CleanTextureDescriptors(Wipe.Texture texture);
    }

    public abstract class Mask : IDisposable
    {
        public abstract void CleanHardwareTextures();
        public abstract void WritePixels(ReadOnlySpan<uint> pixels);
        public abstract void Dispose();
    }

    internal interface Setup
    {
        void SetTextures(Wipe.Texture start, Wipe.Texture end);
    }

    private int generatorPhase;

    public Wipe.Effect? CreateEffect(int type) => type switch
    {
        1 => new Wipe.Melt(nextRandom),
        2 => new BurnEffect(this),
        3 => new Wipe.Crossfade(),
        _ => null
    };

    private sealed class BurnEffect(VmScreenBurn1455Slice owner) : Wipe.Effect, Setup, IDisposable
    {
        private const int Width = 64;
        private const int Height = 64;
        private readonly byte[] heat = new byte[Width * (Height + 5)];
        private readonly uint[] pixels = new uint[Width * Height];
        private Mask? mask;
        private int density = 4;
        private int burnTime = 8;

        public override bool Interpolatable => false;

        public void SetTextures(Wipe.Texture start, Wipe.Texture end)
        {
            if (mask is not null) throw new InvalidOperationException("Burn textures have already been set.");
            mask = owner.Renderer.CreateMask(Width, Height);
            owner.Renderer.ClearTextureLayers(end);
            owner.Renderer.AddTextureLayer(end, mask);
        }

        public override bool Run(int ticks, Wipe.Texture start, Wipe.Texture end, Wipe.Host host)
        {
            if (ticks < 0 || ticks > int.MaxValue / 2) throw new ArgumentOutOfRangeException(nameof(ticks));
            var activeMask = mask ?? throw new InvalidOperationException("Burn textures have not been set.");
            burnTime += ticks;
            var done = false;
            for (var step = 0; step < ticks * 2 && !done; step++)
            {
                density = owner.Calculate(heat, Width, Height, density);
                done = density < 0;
            }

            activeMask.CleanHardwareTextures();
            owner.Renderer.CleanTextureDescriptors(end);
            for (var index = 0; index < pixels.Length; index++)
                pixels[index] = ((uint)Math.Min(heat[index] * 2, 255) << 24) | 0x00ffffffu;
            activeMask.WritePixels(pixels);
            host.Draw(new(start, host.FlipY));
            host.Draw(new(end, host.FlipY, Burn: true));
            return done || burnTime > 40;
        }

        public void Dispose()
        {
            mask?.Dispose();
            mask = null;
        }
    }

    private Backend Renderer => backend;

    internal int Calculate(Span<byte> heat, int width, int height, int density)
    {
        var source = width * height;
        var rowMask = width - 1;
        var phase = generatorPhase;
        generatorPhase = unchecked(generatorPhase + density / 3);
        for (var index = 0; index < density / 8; index++)
        {
            var offset = (index + phase) & rowMask;
            var noise = nextRandom();
            var intensity = (byte)Math.Min(heat[source + offset] + 4 + (noise & 15) + (noise >> 3)
                + (nextRandom() & 31), 255);
            heat[source + offset] = intensity;
            heat[source + width * 2 + ((offset + width * 3 / 2) & rowMask)] = intensity;
        }

        density = Math.Min(density + 10, width * 7);
        for (var row = 0; row <= height; row += 2)
        {
            var y = row * width;
            var upper = y + width * 2;
            var lower = y + width * 4;
            for (var x = 0; x < width; x++)
            {
                var bottom = heat[lower + x];
                var left = x == 0 ? width - 1 : x - 1;
                var right = x == width - 1 ? 0 : x + 1;
                var value = (heat[upper + left] + heat[upper + x] + heat[upper + right] + bottom) >> 2;
                if (value > 1) value--;
                heat[y + x] = (byte)value;
                heat[y + width + x] = (byte)((value + bottom) >> 1);
            }
        }
        foreach (var value in heat[..source])
            if (value < 126) return density;
        return -1;
    }

    internal sealed class OwnedTextures : IDisposable
    {
        public Wipe.Texture Start { get; }
        public Wipe.Texture End { get; }

        public OwnedTextures(Func<Wipe.Texture> makeStart, Func<Wipe.Texture> makeEnd)
        {
            Start = makeStart();
            try
            {
                End = makeEnd();
            }
            catch
            {
                Start.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            try
            {
                Start.Dispose();
            }
            finally
            {
                End.Dispose();
            }
        }
    }
}
