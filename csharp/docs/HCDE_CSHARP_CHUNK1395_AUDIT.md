# Chunk 1395: Precision palette operations

Port commit: `b54bda9054a4645af90adf40b72152d87da6b41d`.

## Scope

| Native function in `src/common/utility/palette.cpp` | Range | Managed method |
| --- | --- | --- |
| PTM_BestColor | 70-104 | VmPalette1395Slice.PrecisionBestColor |
| RGBtoHSV | 252-285 | VmPalette1395Slice.RgbToHsv |
| MakeGoodRemap | 414-504 | VmPalette1395Slice.MakeGoodRemap |

Three complete functions total 160 physical native lines from one translation
unit. Every range passed the uncredited-range check before insertion. No
inter-function comments, type declarations, SIMD code, HSV-to-RGB code,
sorting-helper body, or InitPalette behavior are credited. Existing HSV-to-RGB
implementations were located and are not duplicated by this chunk.

## Behavior and boundaries

Precision matching preserves the native power-distance formula, exclusive
range end, forward exact-match early return, reverse equal-distance ties,
alpha-independent RGB matching, and zero result for an empty range. The
power table is call-local rather than a shared mutable native cache, avoiding
cross-thread exponent races. RGB/range preconditions fail explicitly.

RGB-to-HSV retains the grayscale special case, sector arithmetic, hue wrap,
and native floating-point operation order. Transparent remapping initializes
all 256 indices, tries a full-value duplicate of color zero, honors optional
last-colormap equality, then searches descending sorted RGB pairs. It reuses
the lower palette index for color zero and remaps its previous color to the
duplicate. Without a duplicate it retains identity for InitPalette to handle.

Equal-RGB sort ties use original index order for deterministic managed output.
Native qsort does not specify tie order; the reference comparison uses the
Linux g++/libc build. Native palette storage is represented as 0xAARRGGBB uints.
These are callable palette utilities; full InitPalette integration and
replacement of the existing image palette-matcher seam remain outside scope.

## Validation

- Full solution build with warnings as errors: zero warnings/errors.
- Combined palette, screenshot, and PCX-reader tests: 27 passed, zero failed.
- A standalone g++ build of the unchanged three functions matches 256
  generated scenarios. Hashing chosen indices, mutated palettes, remap
  arrays, and HSV float bits produces `3d64cc5fbb98e4a9` in both builds.
- Additional cases cover exact/reverse ties, exclusive ranges, concurrent
  exponent calls, primary/gray HSV values, duplicate reuse, colormap
  restrictions, identity fallback, and validation before mutation.
- Coverage: native 160, managed 93, required minimum 80.
- Re-audit of chunks 1394-1395: zero hard failures and zero soft warnings.

The full solution gate remains unsuccessful. Client's test host crashes
after reporting 695 passes, so that assembly's coverage is incomplete.
Playsim reports 20,739 passes and the same two sector-entry failures with
`ceiling: false`. MigrationMatrix passes 11/11 with the temporary working
Python launcher. No push is permitted until the full-suite gate passes.

## Follow-up audit

No functional defect was found in the three credited methods. Their branches,
tie rules, exclusive ranges, alpha handling, colormap gating, and mutation
boundaries were reviewed against native code. The shared cache removal and
deterministic sort ties remain documented managed choices.

Two extra regression tests cover all 4,913 colors in a 17-by-17-by-17 RGB
grid round-tripped through the existing HSV-to-RGB helper, plus multi-entry
duplicate ordering and untouched buffer tails. All 15 palette tests pass,
including the compiled-native reference checksum. Source and native credit
remain unchanged.
