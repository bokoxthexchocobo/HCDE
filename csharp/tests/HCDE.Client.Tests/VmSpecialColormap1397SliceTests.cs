using System.Buffers.Binary;
using System.Numerics;
using HCDE.Scripting;
using S = HCDE.Client.VmSpecialColormap1397Slice;

namespace HCDE.Client.Tests;

public class VmSpecialColormap1397SliceTests
{
    [Fact]
    public void TablesMatchCompiledNativeReference()
    {
        uint state = 1397;
        var palette = new uint[256];
        for (int i = 0; i < 256; i++)
        {
            state ^= state << 13; state ^= state >> 17; state ^= state << 5;
            palette[i] = state;
        }
        var maps = new S(palette);
        maps.Initialize();
        maps.Add(new Vector3(-.5f, .25f, 3), new Vector3(1.5f, 2.5f, -1));
        maps.Add(new Vector3(-.5f, .25f, 3), new Vector3(1.5f, 2.5f, -1));
        maps.Update(0, new Vector3(.2f, .3f, .4f), new Vector3(1.1f, .9f, .6f));
        ulong hash = 14695981039346656037UL;
        void Mix(uint value) => hash = unchecked((hash ^ value) * 1099511628211UL);
        Mix((uint)maps.Maps.Count);
        foreach (var map in maps.Maps)
        {
            foreach (float value in new[] { map.Start.X, map.Start.Y, map.Start.Z, map.End.X, map.End.Y, map.End.Z })
                Mix(BitConverter.SingleToUInt32Bits(value));
            foreach (byte value in map.Colormap) Mix(value);
            foreach (uint value in map.GrayscaleToColor) Mix(value);
        }
        foreach (byte value in maps.DesaturateColormap) Mix(value);
        Assert.Equal(0x4e4e96c9504323b8UL, hash);
    }

    [Fact]
    public void InitializationPreservesReservedInverseAndDefaultTables()
    {
        var palette = Enumerable.Range(0, 256).Select(i => 0xff000000u | (uint)(i * 65793)).ToArray();
        var maps = new S(palette);
        maps.Initialize();
        Assert.Equal(6, maps.Maps.Count);
        Assert.NotSame(maps.Maps[0], maps.Maps[5]);
        Assert.Equal(maps.Maps[0].GrayscaleToColor, maps.Maps[5].GrayscaleToColor);
        Assert.Equal(5, maps.Add(Vector3.One, Vector3.Zero));
        Assert.Equal(10, maps.DesaturateColormap[0, 10]);
        Assert.Equal(1, maps.DesaturateColormap[0, 0]);
        Assert.Equal(254, maps.DesaturateColormap[0, 255]);
        maps.Initialize();
        Assert.Equal(6, maps.Maps.Count);
    }

    [Fact]
    public void AddClampsAndUsesStrictNativeFloatEpsilon()
    {
        var maps = new S();
        Assert.Equal(0, maps.Add(Vector3.Zero, Vector3.One));
        Assert.Equal(1, maps.Add(new Vector3(-1), new Vector3(3)));
        Assert.Equal(Vector3.Zero, maps.Maps[1].Start);
        Assert.Equal(new Vector3(2), maps.Maps[1].End);
        const float epsilon = 1.1920928955078125e-7f;
        Assert.Equal(1, maps.Add(new Vector3(epsilon / 2, 0, 0), new Vector3(2)));
        Assert.Equal(2, maps.Add(new Vector3(epsilon, 0, 0), new Vector3(2)));
    }

    [Fact]
    public void MissingPaletteStillBuildsGrayscaleAndInvalidInputDoesNotMutate()
    {
        var maps = new S();
        maps.Add(Vector3.Zero, Vector3.One);
        Assert.Equal(0x00ffffffu, maps.Maps[0].GrayscaleToColor[255]);
        Assert.Throws<ArgumentOutOfRangeException>(() => maps.Update(2, Vector3.Zero, Vector3.One));
        Assert.Throws<ArgumentOutOfRangeException>(() => maps.Add(new Vector3(float.NaN), Vector3.One));
        Assert.Throws<InvalidOperationException>(() => maps.Initialize());
        Assert.Single(maps.Maps);
    }

    [Fact]
    public void RawAndMissingPalettesPreserveNativeCountsAndBufferBoundaries()
    {
        var target = Enumerable.Repeat((byte)99, 769).ToArray();
        Assert.Equal(0, S.ReadPalette(-1, [], target));
        Assert.All(target, value => Assert.Equal(99, value));
        Assert.Equal(256, S.ReadPalette(0, new byte[] { 1, 2, 3 }, target));
        Assert.Equal(new byte[] { 1, 2, 3, 0 }, target[..4]);
        Assert.Equal(0, target[767]);
        Assert.Equal(99, target[768]);
        Assert.Equal(256, S.ReadPalette(0, [], target));
        Assert.Throws<ArgumentException>(() => S.ReadPalette(0, [], new byte[767]));
    }

    [Fact]
    public void PaletteLoadingSupportsOverlappingInputAndOutput()
    {
        byte[] raw = Enumerable.Range(0, 768).Select(i => (byte)i).ToArray();
        byte[] expected = raw.ToArray();
        Assert.Equal(256, S.ReadPalette(0, raw, raw));
        Assert.Equal(expected, raw);

        byte[] png = Png(expected);
        Assert.Equal(256, S.ReadPalette(0, png, png.AsSpan(0, 768)));
        Assert.Equal(expected, png[..768]);

        var jasc = new byte[768];
        byte[] text = System.Text.Encoding.ASCII.GetBytes("JASC-PAL 0100 1 1 2 3");
        text.CopyTo(jasc, 0);
        Assert.Equal(1, S.ReadPalette(0, jasc.AsSpan(0, text.Length), jasc));
        Assert.Equal(new byte[] { 1, 2, 3, 0 }, jasc[..4]);
    }

    [Fact]
    public void JascUsesExistingScannerAndRejectsBadNumbers()
    {
        var target = new byte[768];
        byte[] text = System.Text.Encoding.ASCII.GetBytes("JASC-PAL\n0100\n2\n255 0 17\n1 2 3\n");
        Assert.Equal(2, S.ReadPalette(0, text, target));
        Assert.Equal(new byte[] { 255, 0, 17, 1, 2, 3, 0 }, target[..7]);
        Assert.Throws<VmScriptException>(() => S.ReadPalette(0, "JASC-PAL 0100 1 256 0 0"u8, target));
        Assert.Throws<VmScriptException>(() => S.ReadPalette(0, "JASC-PAL 0100 -1"u8, target));
        Assert.Throws<VmScriptException>(() => S.ReadPalette(0, "JASC-PAL 0100 1 0"u8, target));
    }

    [Fact]
    public void PngPaletteWalkSkipsAncillaryChunksAndCapsPaletteSize()
    {
        var target = new byte[768];
        byte[] palette = Enumerable.Range(0, 771).Select(i => (byte)i).ToArray();
        byte[] png = Png(palette);
        Assert.Equal(256, S.ReadPalette(0, png, target));
        Assert.Equal(palette[..768], target);
        Assert.Equal(2, S.ReadPalette(0, Png(new byte[] { 1, 2, 3, 4, 5, 6 }), target));
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 0 }, target[..7]);
    }

    [Fact]
    public void PngWithoutPreIdatPaletteAndTruncatedChunksFailExplicitly()
    {
        var target = new byte[768];
        Assert.Throws<InvalidDataException>(() => S.ReadPalette(0, Png(null), target));
        Assert.Throws<InvalidDataException>(() => S.ReadPalette(0, Png(new byte[] { 1, 2, 3 })[..40], target));
        byte[] png = Png(null, latePalette: true);
        Assert.Throws<InvalidDataException>(() => S.ReadPalette(0, png, target));
    }

    static byte[] Png(byte[]? palette, bool latePalette = false)
    {
        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        void Chunk(string type, byte[] payload)
        {
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, payload.Length);
            output.Write(length);
            output.Write(System.Text.Encoding.ASCII.GetBytes(type));
            output.Write(payload);
            output.Write(new byte[4]); // Native verification does not check CRCs.
        }
        Chunk("IHDR", new byte[13]);
        Chunk("tEXt", new byte[] { 1, 2 });
        if (palette is not null) Chunk("PLTE", palette);
        Chunk("IDAT", []);
        if (latePalette) Chunk("PLTE", new byte[] { 1, 2, 3 });
        Chunk("IEND", []);
        return output.ToArray();
    }
}
