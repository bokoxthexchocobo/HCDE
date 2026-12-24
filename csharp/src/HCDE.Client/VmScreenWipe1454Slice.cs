namespace HCDE.Client;

/// <summary>Frame timing and drawing for screen transitions.</summary>
public static class VmScreenWipe1454Slice
{
    public abstract class Texture : IDisposable
    {
        public abstract int Width { get; }
        public abstract int Height { get; }
        public abstract void Dispose();
    }

    public readonly record struct Layer(Texture Texture, bool FlipY, double Y = 0, float Alpha = 1,
        int? ClipLeft = null, int? ClipRight = null, bool Burn = false);

    public interface Host
    {
        bool CapFps { get; }
        bool FlipY { get; }
        ulong Milliseconds { get; }
        void WaitVbl(int ticks);
        void EndFrame();
        void BeginFrame();
        void Draw(Layer layer);
        void UpdateScreen();
        void FrameDone();
        void FreezeTime(bool frozen);
        void PauseEffects(bool paused, int slot);
        void ClearPreviousTime();
    }

    public abstract class Effect
    {
        public abstract bool Interpolatable { get; }
        public abstract bool Run(int ticks, Texture start, Texture end, Host host);

        public virtual bool RunInterpolated(double ticks, Texture start, Texture end, Host host) =>
            throw new InvalidOperationException("This wipe does not support interpolation.");

    }

    public sealed class Crossfade : Effect
    {
        private float clock;
        public override bool Interpolatable => true;

        public override bool Run(int ticks, Texture start, Texture end, Host host) =>
            RunInterpolated(ticks, start, end, host);

        public override bool RunInterpolated(double ticks, Texture start, Texture end, Host host)
        {
            clock += (float)ticks;
            host.Draw(new(start, host.FlipY));
            host.Draw(new(end, host.FlipY, Alpha: Math.Clamp(clock / 32f, 0f, 1f)));
            return clock >= 32;
        }
    }

    public sealed class Melt : Effect
    {
        private const int Width = 320;
        private const int Height = 200;
        private readonly double[] positions = new double[Width];

        public Melt(Func<byte> nextRandom)
        {
            positions[0] = -(nextRandom() & 15);
            for (var index = 1; index < Width; index++)
                positions[index] = Math.Clamp(positions[index - 1] + nextRandom() % 3 - 1, -15, 0);
        }

        public override bool Interpolatable => true;

        public override bool Run(int ticks, Texture start, Texture end, Host host)
        {
            if (ticks < 0) throw new ArgumentOutOfRangeException(nameof(ticks));
            host.Draw(new(end, host.FlipY));
            var done = Advance(ticks);
            if (ticks != 0) DrawStrips(start, host);
            return done;
        }

        public override bool RunInterpolated(double ticks, Texture start, Texture end, Host host)
        {
            if (!double.IsFinite(ticks) || ticks < 0) throw new ArgumentOutOfRangeException(nameof(ticks));
            host.Draw(new(end, host.FlipY));
            var done = Advance(ticks);
            DrawStrips(start, host);
            return done;
        }

        private bool Advance(double ticks)
        {
            var done = false;
            for (; ticks > 0; ticks--)
            {
                done = true;
                var step = Math.Min(ticks, 1);
                for (var index = 0; index < Width; index++)
                {
                    ref var y = ref positions[index];
                    if (y >= Height) continue;
                    if (y < 0)
                        y += step;
                    else if (y < 16)
                        y += (y + 1) * step;
                    else
                        y = Math.Min(y + 8 * step, Height);
                    done = false;
                }
                if (done) break;
            }
            return done;
        }

        private void DrawStrips(Texture start, Host host)
        {
            for (var index = 0; index < Width; index++)
            {
                var offset = Math.Max(0, positions[index] * start.Height / Height);
                if (offset < start.Height)
                    host.Draw(new(start, host.FlipY, offset, ClipLeft: index * start.Width / Width,
                        ClipRight: (index + 1) * start.Width / Width));
            }
        }
    }

    public static void Perform(Host host, Func<Texture> makeStart, Func<Texture> makeEnd,
        Func<Effect?> createEffect, Action? drawOverlay = null)
    {
        host.EndFrame();
        var effectsPaused = false;
        var timeFrozen = false;
        try
        {
            using var textures = new VmScreenBurn1455Slice.OwnedTextures(makeStart, makeEnd);
            var start = textures.Start;
            var end = textures.End;
            var effect = createEffect();
            // Some effects own renderer resources beyond the two frame textures.
            using var effectResources = effect as IDisposable;
            if (effect is null) return;
            host.PauseEffects(true, 1);
            effectsPaused = true;
            host.FreezeTime(true);
            timeFrozen = true;
            if (effect is VmScreenBurn1455Slice.Setup setup) setup.SetTextures(start, end);
            var previous = host.Milliseconds;
            bool done;
            do
            {
                var interpolate = effect.Interpolatable && !host.CapFps;
                var now = previous;
                if (interpolate)
                    now = host.Milliseconds;
                else
                {
                    do
                    {
                        host.WaitVbl(2);
                        now = host.Milliseconds;
                    } while ((now - previous) * 40 / 1000 < 1);
                }

                host.BeginFrame();
                try
                {
                    done = interpolate
                        ? effect.RunInterpolated((now - previous) * 40.0 / 1000, start, end, host)
                        : effect.Run(1, start, end, host);
                    drawOverlay?.Invoke();
                }
                finally
                {
                    host.EndFrame();
                }
                previous = now;
                host.UpdateScreen();
                host.FrameDone();
            } while (!done);
        }
        finally
        {
            try
            {
                if (timeFrozen) host.FreezeTime(false);
            }
            finally
            {
                try
                {
                    if (effectsPaused) host.PauseEffects(false, 1);
                }
                finally
                {
                    if (timeFrozen) host.ClearPreviousTime();
                }
            }
        }
    }
}
