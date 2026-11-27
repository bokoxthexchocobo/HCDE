using S = HCDE.Playsim.VmUnicodeFont1392Slice;

namespace HCDE.Playsim.Tests;

public class VmUnicodeFont1392SliceTests
{
    [Theory]
    [InlineData(0x8a, 'S')]
    [InlineData(0x9e, 'z')]
    [InlineData(0xe9, 'e')]
    [InlineData(0xe7, 'C')] // Native cedilla branch uses the uppercased value.
    [InlineData(0x150, 0xd6)]
    [InlineData(0x171, 0xfc)]
    [InlineData(0x100, 'A')]
    [InlineData(0x17f, 's')]
    [InlineData(0x20f, 0xe4)] // Preserve the native table, including this substitution.
    [InlineData(0x1f600, 0x1f600)]
    public void AccentMappingsPreserveNativeResults(int input, int expected)
    {
        Assert.Equal(expected, S.StripAccent(input));
    }

    [Theory]
    [InlineData('{', '(')]
    [InlineData('}', ')')]
    [InlineData(0x218, 0x15e)]
    [InlineData(0x386, 0x391)]
    [InlineData(0x393, 0x413)]
    [InlineData(0x3c2, 0x3c3)]
    [InlineData(0x451, 0xeb)]
    [InlineData(0x458, 'j')]
    [InlineData(0x1f600, 0x1f600)]
    public void AlternativesAreSingleStepAndKeepUnknownCharacters(int input, int expected)
    {
        Assert.Equal(expected, S.GetAlternative(input));
        if (input >= 0x218) Assert.Equal(expected, S.StripAccent(input));
    }

    [Fact]
    public void EntireExtendedLatinTableIsAddressable()
    {
        const string expected = "AaAaAaCcCcCcCcDdDdEeEeEeEeEeGgGgGgGgHhHhIiIiIiIiIiIiJjKkkLlLlLlLlLlNnNnNnnNnOoOoOoOoRrRrRrSsSsSsSsTtTtTtUuUuUuUuUuUuWwYyYZzZzZzs";
        for (int code = 0x100; code < 0x180; code++)
        {
            if (code is 0x150 or 0x151 or 0x170 or 0x171) continue;
            Assert.Equal((int)expected[code - 0x100], S.StripAccent(code));
        }
    }

}
