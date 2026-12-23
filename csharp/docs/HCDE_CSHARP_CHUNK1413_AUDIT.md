# Chunk 1413: Character and shared text drawing

Port commit: `1fccdabfabf5617d8c02fe66b1568ca0ea810674`.

## Credited scope

Three complete active functions in `src/common/2d/v_drawtext.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| DrawChar, native varargs | 156-184 | 29 |
| DrawChar, VMVa_List | 186-209 | 24 |
| DrawTextCommon template | 257-354 | 98 |

Total: 151 native lines; managed module: 183 lines. Exact ranges passed
uncredited checks before tally insertion. The template is counted once,
with both byte and wide input behavior tested. Declarations, disabled
BuildTextTexture code under #if 0, the constant wide color helper,
intervening comments, DrawText wrappers/localization and VM action bindings
are excluded.

## Behavior and boundaries

Both character overloads use the same real drawing core: normalize color,
request the glyph, parse tags only when a picture exists, preserve an
explicit native-palette translation, multiply font and parameter RGBA with
native integer arithmetic, and submit a texture. The direct path supplies
its first tag; the VM path consumes it from typed arguments after glyph
lookup. Missing fonts/pictures and rejected tags do not draw. Required
native-callee failures propagate.

Shared text drawing computes combined integer/patch scales, defaults and
scales line height in place, resolves normal/bold colors, and processes
font-color controls and newlines. It preserves text parameter alpha while
modulating RGB, unlike the character function's alpha multiplication.
Palette translation IDs remain active even when a color escape changes
RGB and the color used for subsequent glyph lookup.

Mixed UTF-8/Windows-1252 text uses the existing decoder and native byte
length accounting; wide text counts 32-bit units. The length check occurs
before decoding, so a complete multibyte character may cross the bound.
Wide color escapes retain the native dummy helper's untranslated result
without consuming a following codepoint. Color-parser consumption is
bounded in the managed resource adapter.

Glyph advances are retained when a picture is absent. Cell dimensions and
monospacing override texture parameters in native order. Center alignment
uses integer spacing/2 initially; newline resets to the original x without
reapplying that adjustment. Renderer submissions own parameter snapshots,
preserving native per-draw state while subsequent characters mutate the
working parameters.

Typed font/picture and observed DrawParms fields replace native resources.
Font lookup/translation, tag parsing, texture parameter setup, texture
submission and byte color parsing are required callees. ABI vararg packing,
other DrawParms/tag fields, full palette/font-color algorithms, higher-level
DrawText wrappers and live screen/canvas VM bindings remain outside scope.

## Validation scope

`native_draw_text1413.py` extracts both actual character bodies and the
actual template, plus native UTF-8 decoder/mapping dependencies. Its direct
character path runs real C++ va_start/va_end; typed VM/tag, font and renderer
adapters capture the remaining calls. Twenty-one cases compare exact double
coordinate/dimension bits, colors, translations, every font lookup, tag
consumption, color-parser calls, setup calls, draw snapshots and final text
parameters. Callee adapter behavior is explicit and is not credited as a
native tag parser or renderer implementation.

Cases cover missing font/picture/tag rejection, palette and ordinary
translations, alpha modulation, color changes and undefined controls,
newlines, all monospacing modes, cell overrides, scaled line height,
byte/wide limits, UTF-8/Windows-1252/mixed input and wide color behavior.
Additional tests verify those boundaries independently, required-callee
failures, safe parser bounds, snapshot ownership and actual HEX glyph
resources feeding text drawing and pixel creation.

These checks do not exhaust arbitrary font metrics, malformed native
varargs/pointers, the complete draw-tag language, localization wrappers or
live backend/VM text rendering.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: eight passed, zero failed, including all 21 extracted
  native cases with exact coordinate bits and font/tag/draw traces.
- Port-commit coverage: native 151 / managed 183, minimum required 76.
- Strict chunks 1412-1413 re-audit: zero hard failures, zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,429, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1413-build.log, conversion1413-targeted.log and
conversion1413-full-suite.log. Chunk 1412's follow-up audit and passing
14-project gate were pushed before this port began.

## Follow-up audit before chunk 1414

Reviewed both native character overloads and the shared template against
the managed implementation. Regenerated all 21 native cases without a
content change; no new correctness findings were identified within the
documented callee-adapter scope. Rechecked deferred tag reads, palette
translation IDs, alpha/RGB rules, length accounting and decoder reuse,
color-control state, newline/monospace coordinates, missing-glyph advances,
mutable working parameters and per-draw snapshots.

The six padding-scanner regressions pass. Strict chunk 1413 re-audit reports
zero hard failures and zero soft warnings; port-commit coverage remains
native 151 / managed 183. The fresh 14-project gate passes with zero failures
(audit1413-full-suite.log). Full tag parsing, localization wrappers and live
screen/canvas VM binding remain outside the verified scope.
