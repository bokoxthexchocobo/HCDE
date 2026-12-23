# Chunk 1407: Palette container and translation storage

Port commit: `d4242cd638e00531b4076f8cfef2049480c27111`.

## Credited scope

All ranges belong to `src/common/engine/palettecontainer.cpp`.

| Native function | Range | Managed method |
| --- | --- | --- |
| PaletteContainer::Init | 45-58 | Init |
| PaletteContainer::SetPalette | 60-139 | SetPalette |
| PaletteContainer::Clear | 148-153 | Clear |
| PaletteContainer::AddRemap | 190-206 | AddRemap |
| PaletteContainer::UpdateTranslation | 214-218 | UpdateTranslation |
| PaletteContainer::AddTranslation | 226-235 | AddTranslation |
| PaletteContainer::CopyTranslation | 243-246 | CopyTranslation |
| PaletteContainer::TranslationToTable | 254-265 | TranslationToTable |
| PaletteContainer::StoreTranslation | 273-291 | StoreTranslation |

Nine complete functions total 167 physical native lines in one translation
unit. Every range passed uncredited checks. Managed source has 201 lines.
Declarations, intervening comments, brightmap generation, translucency
inference and existing identity/CRC/equality callee bodies are not credited.

## Behavior and boundaries

Initialization resets owned pools and slots, clears the brightmap flag,
registers inactive identity as translation zero and configures a required
color matcher. Its base palette array remains live for the configured
matcher; index-map and ice-color inputs are copied for managed ownership.

Palette setup keeps raw colors opaque, applies optional transparency to the
base/identity palettes, updates the identity checksum, selects white/black
using the native exclusive upper bound 255, and builds gray/ice maps. Gray
and ice intensities preserve the native 77/143/37 weights and shifts. Gray
and ice map entry zero remain transparent independently of the palette's
transparent-index selection. Matching is performed by the required host.

The pool computes the existing native CRC helper over the full 256-color
array, then compares entry counts, palette values and inactive state. It
ignores remap-byte differences and owns independent copies with stable
managed references and pool indices. Even unused trailing palette entries
affect that full-array checksum, matching native behavior for shorter maps.

Slot storage deduplicates by palette/count before checking its 65,535-entry
limit, deliberately ignoring inactive state. Low-level addition returns the
last added packed ID. Updates grow sparse slots. Copy shares the stored
reference, invalid lookups fall back to identity and luminosity lookups
return null. Clear releases registry ownership; slot-only clearing retains
pooled objects.

Managed safety guards reject invalid palette lengths, invalid matcher
indices, excessive entry counts and low-level packed-index overflow. Store
skips sparse null entries instead of dereferencing them. Native unmanaged
arena allocation is replaced by managed object ownership. Player-table
adapters copy data and inactive state and explicitly require 256 entries;
pool operations retain support for counts 0-256. Other native remap flags,
automatic startup registration and renderer/game playback are outside this
chunk. The supplied matcher must belong to this container's palette setup.

## Validation

- Full solution build with warnings as errors: zero warnings/errors.
- Focused container tests: six passed, zero failed.
- Derived-map reference: exact agreement with original native SetPalette for
  transparency -1, 0, 17, 255 and 256, including raw/base colors, identity,
  grayscale/ice maps, nearest white/black and global remapping.
- Tests exercise matcher configuration, copied index-map inputs, clearing
  and reinitialization, pool-vs-slot deduplication, input copies, short-entry
  checksum behavior, shared aliases, sparse slots, luminosity nulls,
  identity fallback and both 65,535/65,536 index boundaries.
- A real registry pipeline uses this container for get/update/store/clear,
  applies the existing parser/range operations, inherits custom maps, builds
  player translations and registers user colors. This is effectful storage,
  not a simulated command plan.
- Coverage: native 167, managed 201, required minimum 84.
- Strict chunks 1406-1407 re-audit: zero hard failures, zero soft warnings.
- Required full gate: all 14 projects passed, zero failures. Client passes
  3,402/3,402; Playsim 20,742/20,742; MigrationMatrix 11/11; Scripting
  1,132/1,132. Gate blockers were repaired before the preceding GitHub push;
  see HCDE_CSHARP_GITHUB_GATE_FIXES.md.

`csharp/tools/native_palette_container1407.py` extracts the actual native
SetPalette and identity helper, using WSL g++ and minimal data/nearest-color
adapters. It injects the same deterministic matcher on both sides. The
fixture uses a grayscale input palette and varied ice colors; chromatic
base-palette combinations are not exhaustively covered. The oracle omits
checksum output; managed tests verify the existing CRC helper integration.
Pool/slot behavior is checked against native source and managed integration
tests, not a separate native pool executable or a running renderer.

Local evidence: conversion1407-build.log, conversion1407-targeted.log and
conversion1407-full-suite.log.

## Follow-up audit and branch cleanup

Reviewed all nine credited functions against native source. No new defects
were found. The original five-case fixture regenerates unchanged, and a
second five-case native fixture now covers a chromatic base palette to
distinguish the individual luminance weights and ice-map indexing. All seven
container tests pass in the full gate: all 14 projects pass with zero
failures, including Client 3,403 and Playsim 20,742. Strict re-audit and
recorded-port coverage pass.

The user also authorized removal of five old GitHub cursor branches and the
local backup/local-june-crash-fix branch. Four remote branches were merged.
The two unmerged tips were preserved as published annotated tags before
deletion: archive/local-june-crash-fix-a182cbe0d and
archive/native-managed-matrix-1392-3df6-91974ca37. The latter preserves its
151 commits not reachable from main. Remote changes were atomic and guarded
by expected branch-tip leases. Main was not deleted or rewritten.

Evidence: conversion1407-reaudit-build.log and conversion1407-reaudit-full.log.
