# Chunk 1397: Special colormaps and palette loading

Port commit: `280ffe5b52843bd891744464fc10b0994e149220`.

## Scope

| Native function in `src/common/utility/palette.cpp` | Range | Managed method |
| --- | --- | --- |
| UpdateSpecialColormap | 808-850 | VmSpecialColormap1397Slice.Update |
| AddSpecialColormap | 858-884 | VmSpecialColormap1397Slice.Add |
| InitSpecialColormaps | 886-909 | VmSpecialColormap1397Slice.Initialize |
| ReadPalette | 917-979 | VmSpecialColormap1397Slice.ReadPalette |

Four complete functions total 157 physical native lines from one translation
unit. Every range passed the uncredited-range check. Declarations, parameter
tables, inter-function comments, BestColor's body, and helper bodies in other
translation units are excluded. The original port introduced 162 managed
lines; the follow-up audit records the current size.

## Behavior and integration boundaries

Special-colormap state is instance-owned. Update produces actual 256-entry
palette and grayscale tables with native luminance and float arithmetic.
Add clamps endpoints to 0-2, skips reserved index zero during matching, and
uses strict FLT_EPSILON comparisons. Initialize builds the six default maps
and 31 desaturation tables, retaining the duplicate inverse map for overrides.
Without a base palette, Add/Update still build grayscale tables; Initialize
requires a palette because its desaturation step uses all 256 source colors.

The existing VmPaletteBestColor helper decoded red and blue in reverse.
It now reads 0xAARRGGBB correctly. The regression test checks distinct red
and blue matches; the complete table comparison also exercises this fix.
No extra native LOC are credited for the dependency repair.

ReadPalette receives already-loaded lump bytes from the host. It preserves
negative-lump return behavior, 768-byte zero filling, raw copying/counts,
pre-IDAT PNG PLTE extraction/capping, and JASC parsing through the existing
VmFScanner. The bounded PNG walk checks structural chunk completeness and
IDAT/IEND presence; like native verification it does not validate CRCs or
decode image data. Malformed signature-bearing PNGs fail explicitly instead
of falling back to raw palette bytes. Negative JASC counts and nonfinite
color endpoints also fail explicitly as managed safety checks.

Native filesystem lookup and the existing Playsim startup hook wiring remain
outside this utility chunk. These methods do not claim full palette startup
or renderer integration.

## Validation

- Solution build with warnings as errors: zero warnings/errors.
- Combined colormap, nearest-color, and chunk 1396 tests: 17 passed.
- A standalone g++ build of unchanged UpdateSpecialColormap,
  AddSpecialColormap, and InitSpecialColormaps produces checksum
  `4e4e96c9504323b8`. Managed output matches across endpoint bits, map count,
  every colormap/grayscale entry, and all 31 desaturation tables.
- Tests cover reserved inverse entries, initialization repetition, clamping,
  strict epsilon matching, absent palette, validation before mutation,
  raw/negative/short palette inputs, JASC errors, PNG ancillary chunks,
  palette caps, missing pre-IDAT palettes, and truncated chunks.
- Coverage: native 157, managed 162, required minimum 79.
- Re-audit of chunks 1396-1397: zero hard failures and zero soft warnings.

The full solution gate remains unsuccessful: Client reports the existing
Linux-share-path failure and its host crashes after 3,290 passes, leaving
the assembly incomplete. Playsim reports 20,739 passes and the same two
sector-entry failures with `ceiling: false`. MigrationMatrix passes 11/11
with the working temporary Windows Python launcher. No push was performed.

## Follow-up audit

One host-span aliasing defect was reproduced: ReadPalette cleared its output
before preserving the input, so an in-place raw palette was silently erased.
PNG and JASC parsing were also unsafe when their input shared output storage.
The reader now snapshots overlapping input before zero filling. Native's
filesystem-backed input was separately owned; this fixes the managed span
adapter without changing native palette semantics or credit.

All nine colormap tests pass, including in-place raw/PNG/JASC inputs and the
original compiled-native table checksum. Source now has 164 managed lines;
the original port commit and 157 native lines remain unchanged.
