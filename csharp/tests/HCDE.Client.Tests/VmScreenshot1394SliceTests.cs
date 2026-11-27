using S = HCDE.Client.VmScreenshot1394Slice;

namespace HCDE.Client.Tests;

public class VmScreenshot1394SliceTests
{
    [Fact]
    public void SupportedCasesMatchNativeReferenceBytes()
    {
        var palette = Palette();
        ulong hash = 14695981039346656037UL;
        foreach (var format in Enum.GetValues<S.PixelFormat>())
        foreach (int width in new[] { 1, 2, 63, 64, 65, 126 })
        {
            if (format != S.PixelFormat.Paletted && (width & 1) != 0) continue;
            int channels = format == S.PixelFormat.Paletted ? 1 : format == S.PixelFormat.Rgb ? 3 : 4;
            int pitch = width * channels + 5;
            var pixels = new byte[pitch * 2];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = (byte)(i % 7 == 0 ? 0xc0 : i % 3);
            using var output = new MemoryStream();
            S.WritePcx(output, pixels, palette, format, width, 2, pitch);
            foreach (byte value in output.ToArray()) hash = unchecked((hash ^ value) * 1099511628211UL);
        }
        // Standalone g++ build of unchanged native WritePCXfile.
        Assert.Equal(0xb7c0a12f33357ccdUL, hash);
    }

    [Fact]
    public void HeaderAndPaletteAreWrittenAndStreamRemainsOpen()
    {
        using var output = new MemoryStream();
        S.WritePcx(output, new byte[] { 1, 2, 3 }, Palette(), S.PixelFormat.Paletted, 3, 1, 3);
        byte[] encoded = output.ToArray();
        Assert.True(output.CanWrite);
        Assert.True(VmPcxTextureImage.TryCreate(encoded, out var header, out int width, out int height));
        Assert.Equal(3, width);
        Assert.Equal(1, height);
        Assert.Equal(4, header.BytesPerScanLine);
        Assert.Equal(1, header.NumColorPlanes);
        Assert.Equal(new byte[] { 1, 2, 3, 0 }, DecodeRows(encoded));
        Assert.Equal(12, encoded[^769]);
        Assert.Equal(Palette(), encoded[^768..]);
    }

    [Theory]
    [InlineData(S.PixelFormat.Rgb)]
    [InlineData(S.PixelFormat.Bgra)]
    public void OddWidthColorRowsPadEveryPlaneAndHonorPitch(S.PixelFormat format)
    {
        int channels = format == S.PixelFormat.Rgb ? 3 : 4;
        int pitch = channels + 2;
        var pixels = new byte[pitch + channels];
        byte[] first = format == S.PixelFormat.Rgb ? new byte[] { 10, 20, 30 } : new byte[] { 30, 20, 10, 123 };
        byte[] second = format == S.PixelFormat.Rgb ? new byte[] { 40, 50, 60 } : new byte[] { 60, 50, 40, 42 };
        first.CopyTo(pixels, 0);
        second.CopyTo(pixels, pitch);
        using var output = new MemoryStream();
        S.WritePcx(output, pixels, ReadOnlySpan<byte>.Empty, format, 1, 2, pitch);
        byte[] encoded = output.ToArray();
        Assert.True(VmPcxTextureImage.TryCreate(encoded, out var header, out _, out _));
        Assert.Equal(3, header.NumColorPlanes);
        Assert.Equal(new byte[] { 10, 0, 20, 0, 30, 0, 40, 0, 50, 0, 60, 0 }, DecodeRows(encoded));
    }

    [Fact]
    public void RleSplitsLongRunsAndEscapesHighLiterals()
    {
        using var output = new MemoryStream();
        var pixels = Enumerable.Repeat((byte)7, 64).Concat(new byte[] { 0xc0, 1 }).ToArray();
        S.WritePcx(output, pixels, Palette(), S.PixelFormat.Paletted, pixels.Length, 1, pixels.Length);
        var encoded = output.ToArray();
        Assert.Equal(new byte[] { 0xff, 7, 0xc1, 7, 0xc1, 0xc0, 1 }, encoded[128..^769]);
        Assert.Equal(pixels, DecodeRows(encoded));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void WrittenColorImagesRoundTripThroughManagedTextureDecoder(int width)
    {
        // Equal components force a single RLE run to cross the plane boundaries.
        byte[] pixels = Enumerable.Repeat((byte)7, width * 3)
            .Concat(Enumerable.Repeat((byte)42, width * 3)).ToArray();
        using var output = new MemoryStream();
        S.WritePcx(output, pixels, [], S.PixelFormat.Rgb, width, 2, width * 3);
        byte[] encoded = output.ToArray();
        Assert.True(VmPcxTextureImage.TryCreate(encoded, out var header, out _, out _));
        Assert.Equal(Enumerable.Repeat((byte)7, width).Concat(Enumerable.Repeat((byte)42, width)),
            VmPcxTextureImage.CreatePalettedPixels(encoded, header, luminanceConversion: true));
    }

    [Fact]
    public void InvalidDimensionsPitchPaletteAndBufferFailBeforeWriting()
    {
        using var output = new MemoryStream();
        Assert.Throws<ArgumentOutOfRangeException>(() => S.WritePcx(output, [], [], S.PixelFormat.Rgb, 0, 1, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => S.WritePcx(output, new byte[6], [], S.PixelFormat.Rgb, 2, 1, 5));
        Assert.Throws<ArgumentException>(() => S.WritePcx(output, new byte[5], [], S.PixelFormat.Rgb, 2, 1, 6));
        Assert.Throws<ArgumentException>(() => S.WritePcx(output, new byte[1], [], S.PixelFormat.Paletted, 1, 1, 1));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void FreeNameUsesTimestampThenCollisionSuffix()
    {
        var calls = new List<string>();
        bool found = S.FindFreeName("shots/", "doom", "pcx", () => new DateTime(2026, 11, 26, 21, 5, 7),
            path => { calls.Add(path); return calls.Count <= 2; }, out string name);
        Assert.True(found);
        Assert.Equal("shots/Screenshot_doom_20261126_210507_02.pcx", name);
        Assert.Equal("shots/Screenshot_doom_20261126_210507.pcx", calls[0]);
        Assert.Equal("shots/Screenshot_doom_20261126_210507_01.pcx", calls[1]);
    }

    [Fact]
    public void UnavailableTimeUsesNumericNamesAndExhaustionPreservesPrefix()
    {
        Assert.True(S.FindFreeName("", "doom", "png", () => null, _ => false, out string name));
        Assert.Equal("Screenshot_doom_0000.png", name);
        int attempts = 0;
        Assert.False(S.FindFreeName("shots/", "doom", "pcx", () => null,
            _ => { attempts++; return true; }, out name));
        Assert.Equal(10000, attempts);
        Assert.Equal("shots/", name);
    }

    [Fact]
    public void NameSearchReadsTimeOnEveryAttemptAndPropagatesHostErrors()
    {
        int calls = 0;
        Assert.True(S.FindFreeName("", "doom", "pcx", () => new DateTime(2026, 1, 1).AddSeconds(calls++),
            _ => calls == 1, out string name));
        Assert.Equal("Screenshot_doom_20260101_000001_01.pcx", name);
        Assert.Throws<IOException>(() => S.FindFreeName("", "doom", "pcx", () => null,
            _ => throw new IOException(), out _));
    }

    static byte[] Palette()
    {
        var result = new byte[768];
        for (int i = 0; i < 256; i++)
        {
            result[i * 3] = (byte)i;
            result[i * 3 + 1] = (byte)(255 - i);
            result[i * 3 + 2] = (byte)(i ^ 0x55);
        }
        return result;
    }

    // Independent PCX scanline decoder, including all per-plane padding bytes.
    static byte[] DecodeRows(byte[] encoded)
    {
        var header = VmPcxHeader.Read(encoded);
        int expected = (header.YMax + 1) * header.NumColorPlanes * header.BytesPerScanLine;
        var result = new List<byte>();
        int position = 128;
        while (result.Count < expected)
        {
            byte value = encoded[position++];
            int count = 1;
            if ((value & 0xc0) == 0xc0)
            {
                count = value & 63;
                value = encoded[position++];
            }
            for (int i = 0; i < count; i++) result.Add(value);
        }
        Assert.Equal(expected, result.Count);
        return result.ToArray();
    }
}
