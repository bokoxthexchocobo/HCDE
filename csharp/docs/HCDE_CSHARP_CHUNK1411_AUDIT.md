# Chunk 1411: Player and sector view blending

Port commit: `6f812ed837122920633c2aa62161e15a04a1537c`.

## Credited scope

Four complete functions in `src/rendering/2d/v_blend.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| V_AddBlend | 81-94 | 14 |
| V_AddPlayerBlend | 102-236 | 135 |
| V_CalcBlend | 244-402 | 159 |
| V_DrawBlend | 410-422 | 13 |

Total: 321 native lines; new managed module: 248 lines. Exact ranges passed
uncredited checks before tally insertion. The first two functions total
149 lines, so this chunk ports the coherent full calculation/draw pipeline
rather than counting declarations or padding a partial chunk. The remaining
137 section/allocator/debug lines in r_sections.cpp stay uncredited.

DamageToAlpha data, CVAR declarations, comments between functions, external
smoothing/plane/palette helpers and renderer internals are not credited.

## Behavior and integration

AddBlend preserves native float arithmetic and accumulated-alpha color
weights, including the exact no-op for nonpositive incoming alpha.
AddPlayerBlend follows linked inventory resources and optional virtual
GetBlend calls, raises the inventory alpha cap, then applies pickup, pain,
poison, hazard and ice effects in native order. It retains uint counter
arithmetic, integer truncation, the lookup cap at 113, pain smoothing,
palette-flash variants, strict hazard timer/blink boundaries and final
opacity capping. The traversal follows next links after each callback,
including links changed by that call.

CalcBlend resolves the camera's player and fullbright state; selects
height-sector/global/self colormaps or 3D-floor fog; checks next-plane
heights and fade-walls casters; retains legacy fog alpha and truecolor
colormap conversion; separates multiplicative colors from additive water
fades; handles torch/night-vision modulation; layers player effects and
camera/console fade-to colors; adds the gated FakeRadio/AO darkening pass;
and clamps final RGB channels. DrawBlend submits a full-view multiply
rectangle first, then the byte-truncated additive rectangle, retaining
native zero-alpha draw submissions.

Typed resources supply actor/player state, sector/light records and CVAR
settings. Plane height/side queries, colormap conversion, fullbright-mode
queries and drawing are explicit native-callee boundaries. Inventory/pain
virtual methods may be absent and produce native zero colors; required
callee failures propagate. These adapters do not implement the full VM,
native plane/palette algorithms or renderer backend.

The existing software player accumulator delegates composition to this
same new helper. Its supported effects and frame application remain as
before. The existing pain lookup table is shared, and its smoothing formula
is extracted for both paths without changing the old validated input
range. All three source-file changes land together in the port commit;
only the new module contributes to this chunk's managed coverage. Complete
CalcBlend/DrawBlend binding into the running client host is still outside
this slice; no full-game rendering parity is claimed.

## Validation scope

`native_view_blend1411.py` extracts all four actual bodies, their original
DamageToAlpha data and the actual external smoothing helper. Typed C++
adapters supply virtual-call results, plane results, colormap conversion,
camera/global/CVAR resources and Dim draw capture. WSL g++ runs with
floating-point contraction disabled. The 24 fixtures compare every float
bit in direct player blending and complete calculation, modulation color,
colormap-conversion calls and the full ordered draw-command stream.

Cases cover combined inventory/pickup/pain/poison/hazard/ice effects,
inventory caps above 0.5, damage lookup saturation, smoothing, palette
variants, height-sector regions, black/nonblack multiplicative maps,
underwater truncation, 3D-floor fog/caster/boundary cases, fullbright gates,
software/hardware torch modes, night vision, camera-less and nonplayer
cameras, fade-to fallback, and FakeRadio/AO clamping. Additional regressions
check virtual-call order, linked-list mutation, preserved counters, signed
zero/nonpositive alpha, required dependency failures, plane-query positions,
strict hazard boundaries and actual multiply-before-additive drawing.

The fixtures do not exhaust floating-point edge cases, malformed native
pointers, full VM side effects or complete map/renderer integration.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: 11 passed, zero failed; all 24 native cases match exact
  float bits and draw-command streams.
- Port-commit coverage: native 321 / managed 248, minimum required 161.
- Strict chunks 1410-1411 re-audit: zero hard failures, zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,414, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1411-build.log, conversion1411-targeted.log and
conversion1411-full-suite.log. Chunk 1410's follow-up audit and its passing
14-project gate were pushed before starting this port.

## Follow-up audit before chunk 1412

Reviewed all four native bodies and the shared software composition/pain
integration. Regenerated all 24 native cases without a content change;
no new correctness findings were identified within the documented adapter
scope. Rechecked uint counters, layer/callback order, linked inventory,
palette flags and caps, height-sector and next-plane selection, fullbright
gates, fade-to camera fallback, overlay clamping and draw submission order.

Strict chunk 1411 re-audit reports zero hard failures and zero soft
warnings; port-commit coverage remains native 321 / managed 248. The fresh
full gate passes all 14 projects with zero failures
(audit1411-full-suite.log). Full VM side effects and live renderer-host
binding remain outside the verified scope.
