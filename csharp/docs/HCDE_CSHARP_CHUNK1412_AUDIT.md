# Chunk 1412: HEX glyph rendering and font construction

Port commit: `d678f68c6291c4140c0ac44cdc0793d366935525`.

## Credited scope

Thirteen complete functions in `src/common/fonts/hexfont.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| FHexFontChar constructor | 118-126 | 9 |
| FHexFontChar::CreatePalettedPixels | 136-165 | 30 |
| FHexFontChar::CopyPixels | 167-175 | 9 |
| FHexFontChar2 constructor | 195-198 | 4 |
| FHexFontChar2::CreatePalettedPixels | 208-245 | 38 |
| FHexFontChar2::CopyPixels | 247-254 | 8 |
| FHexFont constructor | 270-299 | 30 |
| FHexFont::LoadTranslations | 307-318 | 12 |
| FHexFont2 constructor | 335-363 | 29 |
| FHexFont2::LoadTranslations | 371-382 | 12 |
| CreateHexLumpFont | 392-396 | 5 |
| CreateHexLumpFont2 | 404-408 | 5 |
| GetHexChar | 416-426 | 11 |

Total: 202 native lines; managed module: 189 lines. All exact ranges passed
uncredited checks before insertion. Declarations, intervening comments,
palette generation, HEX parsing, archive loading and header helpers are
excluded. Every credited constructor/factory initializes resources used by
the real glyph/font pipeline; none is declaration or padding credit.

## Behavior and boundaries

Console glyphs decode MSB-first packed row bytes into column-major pixels.
Foreground indices retain native row+2 luminance and a bottom-right shadow;
later foreground overwrites previous shadows, and the last row never writes
a shadow beyond its destination. Small glyphs draw eight dark offset layers
before a bright center, using two border rows/columns and native color
indices 1 and 14. Both copy methods normalize luminance conversion, call
their virtual rasterizer with the native default frame, and submit the
actual pixels, dimensions, Height/1 pitch, zero position/rotation and proper
console/small palette to a required bitmap-copy callee.

Font construction scans the complete first/last range, retains missing
character gaps, derives byte width from the size prefix divided by 16,
creates typed image textures and registers them in character order.
Console fonts retain height 16, width/advance size*9 and zero kerning;
small fonts retain height 18, image width 2+size*8, advance size*9 and
kerning -1. Both use space width 9. A shared parameterized builder executes
the two native constructor variants without duplicating their common scan.
Translation loading reads each palette's luminance bounds, uses odd/even
luminosity ranges and leaves CR_UNTRANSLATED as zero. The ID encoding reuses
the existing translation-index helper as an uncredited header dependency.

Factories require loaded glyph resources and create actual font objects.
GetHexChar returns null for an absent map entry and a live size-prefixed
storage view for a mapped glyph. Both textures and lookup retain the same
backing bytes, preserving pointer-style source ownership without unsafe
managed access. Bounds/dimension checks surface malformed resource errors.

Parsed storage, the 65536-entry map, first/last values and both palettes are
explicit input resources. ParseDefinition and LoadHexFont remain unported
and uncredited. Texture creation/registration and bitmap copying are
required callees; the native texture manager, bitmap implementation,
archive/scanner internals and running console-host wiring are not claimed.

## Validation scope

`native_hex_font1412.py` extracts all thirteen actual bodies and the actual
luminosity-ID header helper. Typed C++ wrappers supply parsed glyph data,
font/image/texture ownership, registration capture and bitmap-call capture.
WSL g++ runs with floating-point contraction disabled. Three fixtures compare
complete console/small indexed pixels, palette-resolved ARGB pixels at the
copy boundary, every dimension/offset/pitch, font metadata, registration
counts, every spacing entry, translation IDs and size-prefixed lookup data.
The bitmap adapter verifies submitted source layout/palette; it does not
establish parity of the unported native bitmap-copy implementation.

Cases include one- and two-byte-wide glyph rows, dense/empty/edge patterns,
missing characters, codepoint zero and the upper BMP boundary. Additional
regressions verify shadow overwrite and final-row safety, outline layer
order, registration order/identity, shared backing storage, native default
frame behavior, palette selection, untranslated zero, absent glyph nulls,
unloaded resources, bad dimensions and dependency failure propagation.

These checks do not exhaust malformed HEX input, arbitrary raster sizes,
archive parsing, full font-manager behavior or live text rendering.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: seven passed, zero failed, including every recorded native
  indexed/ARGB pixel and all font/translation/lookup metadata.
- Port-commit coverage: native 202 / managed 189, minimum required 101.
- Strict chunks 1411-1412 re-audit: zero hard failures, zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,421, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

The strict scanner initially misclassified the real delegating constructor
initializer `: this(...) { }` as an empty method named `this`. Separate
tooling commit `c61202a69` recognizes colon-prefixed this/base initializer
calls without changing the port commit or introducing an allowlist. Six
scanner regressions pass, including continued rejection of actual empty
methods, plain empty constructors, escaped-keyword methods, constants,
identity methods and plan-shaped padding. Control blocks remain excluded.

Evidence: conversion1412-build.log, conversion1412-targeted.log,
conversion1412-full-suite.log and conversion1412-audit-tool-tests.log.
Chunk 1411's follow-up audit and passing 14-project gate were pushed before
this port began.

## Follow-up audit before chunk 1413

Reviewed all thirteen credited native functions against the managed
raster/font/lookup implementation and regenerated all three native cases
without a content change. No new correctness findings were identified
within the documented resource-adapter scope. Rechecked MSB-first decoding,
column-major shadow/layer ordering, bitmap pitches/palettes/default frame,
width/advance/kerning, texture registration, translation IDs and live glyph
storage views, including missing-glyph nulls and BMP boundary indices.

The six padding-scanner regressions pass. Strict chunk 1412 re-audit reports
zero hard failures and zero soft warnings; port-commit coverage remains
native 202 / managed 189. The fresh 14-project gate passes with zero failures
(audit1412-full-suite.log). Parser/archive and live font-manager behavior
remain outside the verified scope. The uncredited ParseDefinition and
LoadHexFont bodies together total 49 lines and stay below the chunk floor.
