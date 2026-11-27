namespace HCDE.Playsim;

/// <summary>Font character substitutions from utf8.cpp, chunk 1392.</summary>
public static class VmUnicodeFont1392Slice
{
    public static int StripAccent(int code)
    {
        if (code < 0x8a)
            return code;
        if (code < 0x100)
        {
            if (code == 0x8a)   // Latin capital letter S with caron
                return 'S';
            if (code == 0x8e)   // Latin capital letter Z with caron
                return 'Z';
            if (code == 0x9a)   // Latin small letter S with caron
                return 's';
            if (code == 0x9e)   // Latin small letter Z with caron
                return 'z';
            if (code == 0x9f)   // Latin capital letter Y with diaeresis
                return 'Y';
            if (code == 0xab || code == 0xbb) return '"';   // typographic quotation marks.
            if (code == 0xff)   // Latin small letter Y with diaeresis
                return 'y';
            // Every other accented character has the high two bits set.
            if ((code & 0xC0) == 0)
                return code;
            // Make lowercase characters uppercase so there are half as many tests.
            int acode = code & 0xDF;
            if (acode >= 0xC0 && acode <= 0xC5)     // A with accents
                return 'A' + (code & 0x20);
            if (acode == 0xC7)                      // Cedilla
                return 'C' + (acode & 0x20);
            if (acode >= 0xC8 && acode <= 0xCB)     // E with accents
                return 'E' + (code & 0x20);
            if (acode >= 0xCC && acode <= 0xCF)     // I with accents
                return 'I' + (code & 0x20);
            if (acode == 0xD0)                      // Eth
                return 'D' + (code & 0x20);
            if (acode == 0xD1)                      // N with tilde
                return 'N' + (code & 0x20);
            if ((acode >= 0xD2 && acode <= 0xD6) || // O with accents
                acode == 0xD8)                      // O with stroke
                return 'O' + (code & 0x20);
            if (acode >= 0xD9 && acode <= 0xDC)     // U with accents
                return 'U' + (code & 0x20);
            if (acode == 0xDD)                      // Y with accute
                return 'Y' + (code & 0x20);
            if (acode == 0xDE)                      // Thorn
                return 'P' + (code & 0x20);         // well, it sort of looks like a 'P'
        }
        else if (code >= 0x100 && code < 0x180)
        {
            // For the double-accented Hungarian letters it makes more sense to first map them to the very similar looking Umlauts.
            // (And screw the crappy specs that do not allow UTF-8 multibyte character literals here.)
            if (code == 0x150) code = 0xd6;
            else if (code == 0x151) code = 0xf6;
            else if (code == 0x170) code = 0xdc;
            else if (code == 0x171) code = 0xfc;
            else
            {
                const string accentless = "AaAaAaCcCcCcCcDdDdEeEeEeEeEeGgGgGgGgHhHhIiIiIiIiIiIiJjKkkLlLlLlLlLlNnNnNnnNnOoOoOoOoRrRrRrSsSsSsSsTtTtTtUuUuUuUuUuUuWwYyYZzZzZzs";
                return accentless[code - 0x100];
            }
        }
        else if (code >= 0x1fc && code < 0x218)
        {
            // 0x200-0x217 are irrelevant but easy to map to other characters more likely to exist.
            ReadOnlySpan<int> u200map = [0xc6, 0xe6, 0xd8, 0xf8, 0xc4, 0xe4, 0xc2, 0xe2, 0xcb, 0xeb, 0xca, 0xea, 0xcf, 0xef, 0xce, 0xee, 0xd6, 0xf6, 0xd4, 0xe4, 'R', 'r', 'R', 'r', 0xdc, 0xfc, 0xdb, 0xfb];
            return u200map[code - 0x1fc];
        }
        return GetAlternative(code);
    }
    
    public static int GetAlternative(int code)
    {
        switch (code)
        {
            default:
                return code;
    
            case '{': return '(';
            case '}': return ')';
            case 0x17f: return 's'; // The 'long s' can be safely remapped to the regular variant, not that this gets used in any real text...
            case 0x218: return 0x15e; // Romanian S with comma below may get remapped to S with cedilla.
            case 0x219: return 0x15f;
            case 0x21a: return 0x162; // Romanian T with comma below may get remapped to T with cedilla.
            case 0x21b: return 0x163;
            case 0x386: return 0x391; // Greek characters with accents must map to their base form due to the "no accents in allcaps " rule.
            case 0x388: return 0x395;
            case 0x389: return 0x397;
            case 0x38a: return 0x399;
            case 0x38c: return 0x39f;
            case 0x3a0: return 0x41f;
            case 0x38e: return 0x3a5;
            case 0x38f: return 0x3a9;
            case 0x391: return 'A';// Greek characters with equivalents in either Latin or Cyrillic. This is only suitable for uppercase fonts!
            case 0x392: return 'B';
            case 0x393: return 0x413;
            case 0x395: return 'E';
            case 0x396: return 'Z';
            case 0x397: return 'H';
            case 0x399: return 'I';
            case 0x39a: return 'K';
            case 0x39c: return 'M';
            case 0x39d: return 'N';
            case 0x39f: return 'O';
            case 0x3a1: return 'P';
            case 0x3a4: return 'T';
            case 0x3a5: return 'Y';
            case 0x3a6: return 0x424;
            case 0x3a7: return 'X';
            case 0x3aa: return 0xcf;
            case 0x3ab: return 0x178;
            case 0x3bf: return 'o'; // the Omicron is the only small Greek character that's easily mappable to a Latin equivalent. :(
            case 0x3c2: return 0x3c3; // Lowercase Sigma character in Greek, which changes depending on its positioning in a word; if the font is uppercase only or features a smallcaps style, the second variant of the letter will remain unused
            case 0x390: return 0x3ca; // For smallcaps fonts the small accented Greek characters remap to the unaccented versions.
            case 0x3ac: return 0x3b1;
            case 0x3ad: return 0x3b5;
            case 0x3ae: return 0x3b7;
            case 0x3af: return 0x3b9;
            case 0x3b0: return 0x3cb;
            case 0x3cc: return 0x3bf;
            case 0x3cd: return 0x3c5;
            case 0x3ce: return 0x3c9;
            case 0x400: return 0xc8; // Cyrillic characters with equivalents in the Latin alphabet.
            case 0x401: return 0xcb;
            case 0x405: return 'S';
            case 0x406: return 'I';
            case 0x407: return 0xcf;
            case 0x408: return 'J';
            case 0x410: return 'A';
            case 0x412: return 'B';
            case 0x415: return 'E';
            case 0x41a: return 'K';
            case 0x41c: return 'M';
            case 0x41d: return 'H';
            case 0x41e: return 'O';
            case 0x420: return 'P';
            case 0x421: return 'C';
            case 0x422: return 'T';
            case 0x425: return 'X';
            case 0x430: return 'a';
            case 0x435: return 'e';
            case 0x43e: return 'o';
            case 0x440: return 'p';
            case 0x441: return 'c';
            case 0x445: return 'x';
            case 0x450: return 0xe8;
            case 0x451: return 0xeb;
            case 0x455: return 's';
            case 0x456: return 'i';
            case 0x457: return 0xef;
            case 0x458: return 'j';
        }
    }
}

