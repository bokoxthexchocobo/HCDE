# Chunk 1402: Standard and blood palette translations

Port commit: `ce76dc2a653074f420c383926d5db61c0402d67c`.

## Credited scope

| Function in `src/r_data/r_translate.cpp` | Range | Managed method |
| --- | --- | --- |
| CreateBloodTranslation | 168-207 | CreateBloodTranslation |
| R_InitTranslationTables | 217-339 | Initialize |

Two complete functions total 163 physical native lines from one translation
unit. Both ranges passed uncredited checks before tally insertion. Managed
source has 155 lines. Declarations, comments between functions, palette
manager internals, serialization, and player HSV recoloring are excluded.

The four remaining portal-grouping functions in the previous translation
unit total 137 lines (18 + 45 + 68 + 6). They remain uncredited because they
fall below the 150-line minimum; no unrelated native ranges were combined.

## Behavior and boundaries

Initialization publishes 64 player, extra-player and rain-pillar identities,
one additional menu-player identity, 32 corpse identities, and eight standard
translations. Doom/Chex and Heretic remap their native ramps. Strife includes
all seven variants, merchant hair, alternate clothing ranges, the C0 index
exception, and F1-FB special endpoints. Standard slot seven receives an exact
copy of the supplied ice table. Unchanged nonzero palette entries are opaque;
identity entry zero preserves the base palette's alpha.

Blood translation reserves slot zero, compares cached RGB independently of
alpha, enforces the native 65,535-color limit, and returns slot/index packed
IDs. Each source color's largest RGB component sets brightness. Integer
products divide by 255 before color matching. Index zero stays transparent;
other palette colors are opaque. A black requested color receives its own
nonzero translation ID instead of colliding with the reserved entry.

Color matching is a required host callee; tests also exercise the existing
real VmPaletteBestColor implementation. Matcher exceptions propagate, and
invalid indices fail before publishing a partial table or consuming a color
ID. Full 65,535-color exhaustion was not stress-tested.

The implementation uses Client's uint palette representation. The existing
Playsim remap model is tied to separate font state; this general table store
does not modify that global state. Palette and ice inputs are snapshots,
and each published identity has independent mutable arrays. Native palette
container deduplication and shared identity storage are not reproduced or
credited. The caller must supply the current palette/ice resources. Renderer
registration, startup orchestration and full game playback remain outside
this chunk.

## Validation

- Full solution build with warnings as errors: zero warnings/errors.
- Focused regression tests: nine passed, zero failed.
- Extracted native reference matches every remap byte and palette value for
  seven game types/flag combinations and six blood requests: 62 tables,
  15,872 remap/palette entry pairs, plus packed blood IDs.
- Tests also check all identity slot counts, alpha handling, input snapshots,
  independent arrays, Strife endpoints, real nearest-color integration,
  RGB-only cache reuse and failure-before-publication.
- Coverage gate: native 163, managed 155, required minimum 82.
- Strict chunks 1401-1402 re-audit: zero hard failures, zero soft warnings.

`csharp/tools/native_translation_tables1402.py` extracts both original native
function bodies, compiles them with WSL g++, and writes the checked-in binary
fixture. Its minimal palette manager stores the actual generated tables.
The oracle injects the same deterministic color matcher on both sides to
isolate the credited brightness/table logic; it does not validate a native
renderer or the color matcher's own algorithm.

## Full solution gate

The required 14-project gate returned failure. Twelve projects passed,
including MigrationMatrix 11/11, MapLoader 1,123/1,123 and Gamedata
1,146/1,146. Client reported 672 passes and one failure in
Collect_IncludesLinuxSharePaths before its host crashed; its assembly remains
incompletely verified. Playsim reported 20,739 passes and the same two
SectorEntryUsesNativeLineCheckOpening failures with ceiling=false for both
reverse values. These blockers were also recorded in prior chunk audits.

The nine new translation tests passed independently in Client's focused
suite. No push was performed. Logs: `conversion1402-build.log`,
`conversion1402-targeted.log`, `conversion1402-full-suite.log`, and the
preceding audit's `conversion1401-reaudit.log`.

## Follow-up audit

Reviewed both credited functions against native code and regenerated the
79,384-byte oracle without fixture changes. No new defects were found.
Additional regressions verify repeated initialization appends native slot
sets while preserving the blood cache, matcher index zero is accepted, and
both negative and oversized matcher results fail before publication. All 11
focused tests pass. Strict re-audit remains zero hard failures and zero soft
warnings. The integration and full-capacity limits above still apply.
