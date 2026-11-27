using S = HCDE.Client.VmPalette1395Slice;

namespace HCDE.Client.Tests;

public class VmPalette1395SliceTests
{
    [Fact]
    public void GeneratedCasesMatchNativeReference()
    {
        ulong hash = 14695981039346656037UL;
        void Mix(uint value) => hash = unchecked((hash ^ value) * 1099511628211UL);
        float[] exponents = { 0, .5f, 1, 2, 3 };
        for (int sample = 0; sample < 256; sample++)
        {
            uint[] palette = Grays();
            var remap = new byte[256];
            var last = new byte[256];
            for (int i = 0; i < 256; i++) last[i] = (byte)((i + sample) % 5);
            palette[0] = 0xff123456;
            if (sample % 3 == 0) palette[17] = palette[0];
            else if (sample % 3 == 1) palette[209] = palette[229];
            foreach (bool reverse in new[] { false, true })
                Mix((uint)S.PrecisionBestColor(palette, sample, 255 - sample, sample * 37 % 256,
                    reverse, exponents[sample % 5], sample % 8, 256 - sample % 7));
            S.MakeGoodRemap(palette, remap, sample % 2 != 0 ? last : ReadOnlySpan<byte>.Empty);
            for (int i = 0; i < 256; i++) { Mix(palette[i]); Mix(remap[i]); }
            var hsv = S.RgbToHsv((float)(sample % 17) / 16,
                (float)(sample * 3 % 17) / 16, (float)(sample * 7 % 17) / 16);
            Mix(BitConverter.SingleToUInt32Bits(hsv.H));
            Mix(BitConverter.SingleToUInt32Bits(hsv.S));
            Mix(BitConverter.SingleToUInt32Bits(hsv.V));
        }
        // Compiled unchanged PTM_BestColor, RGBtoHSV, and MakeGoodRemap using g++.
        Assert.Equal(0x3d64cc5fbb98e4a9UL, hash);
    }

    [Fact]
    public void PrecisionMatchingUsesExclusiveEndAndNativeTieDirection()
    {
        uint[] palette = { 0xff010203, 0x00010203, 0xffffffff };
        Assert.Equal(0, S.PrecisionBestColor(palette, 1, 2, 3, false, 2, 0, 3));
        Assert.Equal(1, S.PrecisionBestColor(palette, 1, 2, 3, true, 2, 0, 3));
        Assert.Equal(1, S.PrecisionBestColor(palette, 255, 255, 255, false, 2, 1, 2));
        Assert.Equal(0, S.PrecisionBestColor(palette, 1, 2, 3, false, 2, 2, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => S.PrecisionBestColor(palette, 256, 0, 0, false, 2, 0, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => S.PrecisionBestColor(palette, 0, 0, 0, false, 2, 0, 4));
    }

    [Fact]
    public void ConcurrentPrecisionCallsDoNotShareExponentState()
    {
        uint[] palette = Grays();
        Parallel.For(0, 64, i =>
        {
            float exponent = i % 2 == 0 ? 1 : 3;
            Assert.Equal(i, S.PrecisionBestColor(palette, i, i, i, false, exponent, 0, 256));
        });
    }

    [Theory]
    [InlineData(1, 0, 0, 0, 1, 1)]
    [InlineData(0, 1, 0, 120, 1, 1)]
    [InlineData(0, 0, 1, 240, 1, 1)]
    [InlineData(1, 0, 1, 300, 1, 1)]
    [InlineData(.5f, .5f, .5f, 0, 0, .5f)]
    [InlineData(0, 0, 0, 0, 0, 0)]
    public void RgbToHsvHandlesSectorsAndGray(float r, float g, float b, float h, float s, float v)
    {
        Assert.Equal((h, s, v), S.RgbToHsv(r, g, b));
    }

    [Fact]
    public void TransparentColorUsesExactDuplicateOnlyWhenColormapMatches()
    {
        uint[] palette = Grays();
        palette[17] = palette[0];
        var original = palette.ToArray();
        var remap = new byte[256];
        S.MakeGoodRemap(palette, remap);
        Assert.Equal(17, remap[0]);
        Assert.Equal(original, palette);
        var last = new byte[256];
        last[17] = 1;
        palette = original.ToArray();
        S.MakeGoodRemap(palette, remap, last);
        Assert.Equal(0, remap[0]);
        Assert.Equal(original, palette);
    }

    [Fact]
    public void OtherDuplicateFreesLowerIndexForColorZero()
    {
        uint[] palette = Grays();
        palette[209] = palette[229];
        uint color0 = palette[0];
        var remap = new byte[256];
        S.MakeGoodRemap(palette, remap);
        Assert.Equal(209, remap[0]);
        Assert.Equal(229, remap[209]);
        Assert.Equal(color0, palette[209]);
        Assert.Equal(0xffe5e5e5u, palette[229]);
        Assert.Equal(255, remap[255]);
    }

    [Fact]
    public void DuplicateCandidatesRespectLastColormapAndNoDuplicateLeavesIdentity()
    {
        uint[] palette = Grays();
        var remap = new byte[256];
        S.MakeGoodRemap(palette, remap);
        Assert.Equal(Enumerable.Range(0, 256).Select(i => (byte)i), remap);
        palette[209] = palette[229];
        var last = new byte[256];
        last[209] = 1;
        S.MakeGoodRemap(palette, remap, last);
        Assert.Equal(0, remap[0]);
        last[229] = 1;
        S.MakeGoodRemap(palette, remap, last);
        Assert.Equal(209, remap[0]);
    }

    [Fact]
    public void RemapValidatesAllBuffersBeforeMutation()
    {
        uint[] palette = Grays();
        var remap = Enumerable.Repeat((byte)99, 256).ToArray();
        Assert.Throws<ArgumentException>(() => S.MakeGoodRemap(palette, remap, new byte[255]));
        Assert.All(remap, value => Assert.Equal(99, value));
    }

    [Fact]
    public void DenseRgbGridRoundTripsThroughExistingNativeHsvHelper()
    {
        for (int r = 0; r <= 16; r++)
        for (int g = 0; g <= 16; g++)
        for (int b = 0; b <= 16; b++)
        {
            var hsv = S.RgbToHsv(r / 16f, g / 16f, b / 16f);
            var rgb = VmAmMapPlayerArrow1140Slice.HsvToRgb(hsv.H, hsv.S, hsv.V);
            Assert.InRange(MathF.Abs(rgb.R - r / 16f), 0, 0.000001f);
            Assert.InRange(MathF.Abs(rgb.G - g / 16f), 0, 0.000001f);
            Assert.InRange(MathF.Abs(rgb.B - b / 16f), 0, 0.000001f);
        }
    }

    [Fact]
    public void DuplicateRunsUseDocumentedIndexOrderAndLeaveBufferTailsAlone()
    {
        uint[] palette = Grays().Concat(new[] { 0x12345678u }).ToArray();
        palette[200] = palette[210] = palette[220];
        var remap = Enumerable.Repeat((byte)99, 257).ToArray();
        S.MakeGoodRemap(palette, remap);
        Assert.Equal(210, remap[0]);
        Assert.Equal(220, remap[210]);
        Assert.Equal(0x12345678u, palette[256]);
        Assert.Equal(99, remap[256]);
    }

    static uint[] Grays() => Enumerable.Range(0, 256).Select(i => 0xff000000u | (uint)(i * 65793)).ToArray();
}
