using System.Runtime.Intrinsics.X86;
using S = HCDE.Client.VmPaletteBlend1396Slice;

namespace HCDE.Client.Tests;

public class VmPaletteBlend1396SliceTests
{
    [Fact]
    public void BlendAndAverageMatchCompiledNativeAcrossAlignmentAndCounts()
    {
        uint state = 1396;
        ulong hash = 14695981039346656037UL;
        void Mix(uint value) => hash = unchecked((hash ^ value) * 1099511628211UL);
        foreach (int alpha in new[] { 0, 1, 17, 128, 255, 256 })
        for (int offset = 0; offset < 4; offset++)
        for (int count = 0; count < 18; count++)
        foreach (bool inplace in new[] { false, true })
        {
            var source = new uint[32];
            var destination = new uint[32];
            for (int i = 0; i < 32; i++)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                source[i] = state;
                destination[i] = 0xa1234567;
            }
            uint[] output = inplace ? source : destination;
            S.Blend(source.AsSpan(offset, count), output.AsSpan(offset, count), 37, 129, 243, alpha);
            foreach (uint color in output) Mix(color);
            foreach (int maxout in new[] { 0, 128, 255 }) Mix(S.AverageColor(source.AsSpan(offset, count), maxout));
        }
        // g++ reference uses the native SIMD path on x86, or its portable scalar branch.
        Assert.Equal(Sse2.IsSupported ? 0x25ea0e3c6e4b5a3dUL : 0xb109ae1bd44b5a3dUL, hash);
    }

    [Fact]
    public void ZeroAlphaCopiesAndFullAlphaFillsWithoutTouchingTail()
    {
        uint[] source = { 0x12345678, 0xabcdef01 };
        uint[] destination = { 0, 0, 0xdeadbeef };
        S.Blend(source, destination, 1, 2, 3, 0);
        Assert.Equal(new uint[] { 0x12345678, 0xabcdef01, 0xdeadbeef }, destination);
        S.Blend(source, destination, 1, 2, 3, 256);
        Assert.Equal(new uint[] { 0x00010203, 0x00010203, 0xdeadbeef }, destination);
    }

    [Fact]
    public void IntermediateBlendPreservesNativeSimdAndScalarAlphaRules()
    {
        uint[] source = Enumerable.Repeat(0x11ffffffu, 5).ToArray();
        uint[] destination = Enumerable.Repeat(0xaa000000u, 5).ToArray();
        S.Blend(source, destination, 0, 0, 0, 128);
        for (int i = 0; i < 5; i++)
            Assert.Equal((Sse2.IsSupported && i < 4 ? 0u : 0xaa000000u) | 0x007f7f7fu, destination[i]);
    }

    [Fact]
    public void InvalidArgumentsAndPartialOverlapFailBeforeMutation()
    {
        uint[] buffer = { 1, 2, 3, 4 };
        Assert.Throws<ArgumentOutOfRangeException>(() => S.Blend(buffer, buffer, 0, 0, 0, 257));
        Assert.Throws<ArgumentOutOfRangeException>(() => S.Blend(buffer, buffer, 0, -1, 0, 128));
        Assert.Throws<ArgumentException>(() => S.Blend(buffer, new uint[3], 0, 0, 0, 128));
        Assert.Throws<ArgumentException>(() => S.Blend(buffer.AsSpan(0, 3), buffer.AsSpan(1, 3), 0, 0, 0, 128));
        Assert.Equal(new uint[] { 1, 2, 3, 4 }, buffer);
    }

    [Fact]
    public void AverageColorTruncatesAndRescalesWithNativeAlphaConventions()
    {
        uint[] pixels = { 0x00c86432, 0xff643219 };
        Assert.Equal(0x00ffffffu, S.AverageColor([]));
        Assert.Equal(0xff964b25u, S.AverageColor(pixels));
        Assert.Equal(0xffc86431u, S.AverageColor(pixels, 200));
        Assert.Equal(0xff000000u, S.AverageColor(new uint[] { 0 }, 200));
        Assert.Throws<ArgumentOutOfRangeException>(() => S.AverageColor(pixels, 256));
    }

    [Fact]
    public void LargeWhiteTextureDoesNotOverflowNative32BitAccumulators()
    {
        var pixels = new uint[(int)(uint.MaxValue / 255) + 1];
        Array.Fill(pixels, 0xffffffff);
        Assert.Equal(0xffffffffu, S.AverageColor(pixels));
    }
}
