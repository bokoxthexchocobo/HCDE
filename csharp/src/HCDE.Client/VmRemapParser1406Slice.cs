using HCDE.Scripting;
using RemapTable = HCDE.Client.VmTranslationTables1402Slice.RemapTable;
using Rgb = HCDE.Client.VmRemapRanges1405Slice.Rgb;
using Channels = HCDE.Client.VmRemapRanges1405Slice.Channels;

namespace HCDE.Client;

/// <summary>Range-string parsing and remap identity/equality from palettecontainer.cpp.</summary>
public sealed class VmRemapParser1406Slice
{
    private readonly uint[] palette;
    private readonly VmRemapRanges1405Slice operations;

    public VmRemapParser1406Slice(ReadOnlySpan<uint> palette, VmRemapRanges1405Slice operations)
    {
        if (palette.Length != 256) throw new ArgumentException("256 palette entries required.", nameof(palette));
        ArgumentNullException.ThrowIfNull(operations);
        this.palette = palette.ToArray();
        this.operations = operations;
    }

    public static bool TablesEqual(RemapTable left, RemapTable right, int leftCount = 256, int rightCount = 256)
    {
        if (ReferenceEquals(left, right)) return true;
        ValidateCount(leftCount);
        ValidateCount(rightCount);
        return leftCount == rightCount && left.Palette.AsSpan(0, leftCount).SequenceEqual(right.Palette.AsSpan(0, rightCount));
    }

    public void MakeIdentity(RemapTable table, int count = 256)
    {
        ValidateCount(count);
        for (var i = 0; i < count; i++) table.Remap[i] = (byte)i;
        for (var i = 0; i < count; i++) table.Palette[i] = palette[i];
        for (var i = 1; i < count; i++) table.Palette[i] |= 0xff000000u;
    }

    public static bool IsIdentity(RemapTable table)
    {
        for (var i = 0; i < 256; i++)
            if (table.Remap[i] != i) return false;
        return true;
    }

    public bool AddToTranslation(RemapTable table, string range)
    {
        var scanner = new VmFScanner();
        scanner.OpenString("translation", range);
        scanner.SetCMode(true);
        var start = ReadInteger(scanner);
        scanner.MustGetToken(':');
        var end = ReadInteger(scanner);
        scanner.MustGetToken('=');
        if ((uint)start >= 256 || (uint)end >= 256) scanner.ScriptError("Palette index out of range");
        scanner.MustGetAnyToken();
        switch (scanner.TokenType)
        {
            case '[':
            {
                var first = ReadRgbContents(scanner);
                scanner.MustGetToken(':');
                scanner.MustGetToken('[');
                return operations.AddColorRange(table, start, end, first, ReadRgbContents(scanner));
            }
            case '%':
            {
                scanner.MustGetToken('[');
                var first = ReadChannelContents(scanner);
                scanner.MustGetToken(':');
                scanner.MustGetToken('[');
                return operations.AddDesaturation(table, start, end, first, ReadChannelContents(scanner));
            }
            case '#':
                scanner.MustGetToken('[');
                return operations.AddColourisation(table, start, end, ReadRgbContents(scanner));
            case '@':
                var amount = ReadInteger(scanner);
                scanner.MustGetToken('[');
                return operations.AddTint(table, start, end, ReadRgbContents(scanner), amount);
            default:
                if (scanner.TokenType != VmScriptTokens.IntConst) scanner.ScriptError("Integer palette index expected.");
                var firstIndex = scanner.Number;
                scanner.MustGetToken(':');
                return operations.AddIndexRange(table, start, end, firstIndex, ReadInteger(scanner));
        }
    }

    public void ApplyRegistryRange(VmPlayerTranslation1403Slice.PlayerTable table, string range)
    {
        try { AddToTranslation(table.Colors, range); }
        catch (VmScriptException error)
        {
            throw new VmTranslationRegistry1404Slice.RecoverableRangeException(error.Message);
        }
    }

    private static int ReadInteger(VmFScanner scanner)
    {
        scanner.MustGetToken(VmScriptTokens.IntConst);
        return scanner.Number;
    }

    private static double ReadChannel(VmFScanner scanner)
    {
        scanner.MustGetAnyToken();
        if (scanner.TokenType is not (VmScriptTokens.IntConst or VmScriptTokens.FloatConst))
            scanner.ScriptError("Integer or floating-point channel expected.");
        return scanner.Float;
    }

    private static Rgb ReadRgbContents(VmFScanner scanner)
    {
        var r = ReadInteger(scanner);
        scanner.MustGetToken(',');
        var g = ReadInteger(scanner);
        scanner.MustGetToken(',');
        var b = ReadInteger(scanner);
        scanner.MustGetToken(']');
        return new(r, g, b);
    }

    private static Channels ReadChannelContents(VmFScanner scanner)
    {
        var r = ReadChannel(scanner);
        scanner.MustGetToken(',');
        var g = ReadChannel(scanner);
        scanner.MustGetToken(',');
        var b = ReadChannel(scanner);
        scanner.MustGetToken(']');
        return new(r, g, b);
    }

    private static void ValidateCount(int count)
    {
        if ((uint)count > 256) throw new ArgumentOutOfRangeException(nameof(count), "Entry count must be in [0,256].");
    }
}
