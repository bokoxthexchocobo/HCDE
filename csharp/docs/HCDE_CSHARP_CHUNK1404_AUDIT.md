# Chunk 1404: Translation registry and player dispatch

Port commit: `211efd985a3275f2befe81f246ed54ff24f99115`.

## Credited scope

| Function in `src/r_data/r_translate.cpp` | Range | Managed method |
| --- | --- | --- |
| R_BuildPlayerTranslation | 613-626 | BuildPlayerTranslation |
| R_GetPlayerTranslation | 634-646 | GetPlayerTranslation |
| R_FindCustomTranslation | 684-718 | FindCustomTranslation |
| R_ParseTrnslate | 726-804 | ParseTrnslate |
| _Translation.AddTranslation | 817-829 | AddTranslation |

Five whole functions total 154 physical native lines in one translation
unit. All passed uncredited-range checks before insertion. The credited
managed module has 184 lines. No declarations, intervening comments or
SetPlayerTranslation class-binding code is counted. Scanner dependency
repairs receive no native credit.

## Behavior and boundaries

Player dispatch uses the existing recoloring implementation and writes player,
extra and rain-pillar slots in native order. Packed RGB translation selects a
colorset's representative color before conversion to HSV, including when a
short colorset lump subsequently falls back to generated recoloring.

Name lookup preserves Ice, None, RainPillar1-8 and Player1-8 precedence over
custom names. Other names use case-insensitive lookup and return -1 when
absent. Parsing clears custom names and the custom translation slot, scans
all supplied lumps in order, copies numeric or named bases, creates identity
bases when omitted, and stores actual tables. Later names replace earlier
bindings without mutating inherited source arrays. Numeric standard bases
must be 0-6; Ice is available as a named base.

Resource lookup takes precedence over range parsing. The existing ReadPalette
implementation decodes actual resource bytes, including JASC palettes tested
here. Optional signed palette starts are forwarded to the required AddColors
callee. RecoverableRangeException is the explicit adapter equivalent of
native CRecoverableError: only that error is logged and parsing continues.
Unexpected errors propagate; incomplete definitions are not published.
Diagnostic presentation belongs to the supplied sink rather than native
colored console formatting.

User palette registration copies all 256 alpha values, matches every RGB
entry including zero, and invokes user-slot storage. Invalid matched indices
fail before storage. Storage deduplication is a host responsibility, as in
the native call to GPalette.StoreTranslation.

Get/update/store/clear, player state, resource lookup, range application,
palette application, matching and diagnostics are required host operations.
Tests connect them to actual in-memory stored arrays and the existing real
recoloring, range and palette helpers. Complete AddToTranslation syntax,
native palette-manager ownership/deduplication internals, resource discovery,
startup registration and renderer integration are outside this chunk.

## Scanner dependency repair

The new parser tests exposed stale token types in VmFScanner's C-mode numeric
branch. Numeric base IDs inherited ':' as their type, and signed palette
offsets inherited '+' or '-'. ReadNumberToken now sets integer/float types.
Hex prefixes, leading-dot fractions, exponent signs and separate arithmetic
signs are handled explicitly; malformed numbers report scanner errors.
These repairs land in the same source port commit without new native credit.

## Validation

- Solution build with warnings as errors: zero warnings/errors.
- Registry regression tests: 11 passed, zero failed.
- Focused scanner suite: eight passed, zero failed.
- Tests exercise multiple lumps, numeric/hex and named inheritance, snapshot
  isolation, overrides, reset, reserved names, exact built-in slot bounds,
  real palette decoding and signed offsets, recoverable/unexpected errors,
  malformed input, actual player updates, representative-color precedence,
  alpha preservation, user-table storage and failed-match publication rules.
- Coverage: native 154, managed 184, required minimum 77.
- Strict chunks 1403-1404 re-audit: zero hard failures, zero soft warnings.

This chunk uses native source comparison and effectful managed integration
tests. No new native executable oracle was built for its parser/dispatch
wrappers; the recoloring and palette callees retain their existing audit
coverage. The preceding chunk's seven-test audit and unchanged 144-case
native oracle also passed during this turn.

## Full solution gate

The required gate ran all 14 projects and returned failure. Twelve projects
passed, including Scripting 1,132/1,132, MigrationMatrix 11/11, Gamedata
1,146/1,146 and MapLoader 1,123/1,123. Client's host crashed after 1,607
reported passes; its partial Passed summary is not a passing assembly.
Playsim reported 20,739 passes and the same two
SectorEntryUsesNativeLineCheckOpening failures with ceiling=false for both
reverse values. The crash and these failures were recorded in prior audits.

No push was performed. Local logs: `conversion1404-build.log`,
`conversion1404-targeted.log`, `conversion1404-scanner.log`,
`conversion1404-full-suite.log`, and the preceding chunk's
`conversion1403-reaudit.log`.

## Follow-up audit

Compared all five credited functions with native code, including partial
publication on parse failure, inherited inactive flags and resource-index
selection. No new defects were found. A regression verifies a negative
resource index falls back to range parsing, a later bad base does not undo
an earlier stored definition, and clearing custom definitions preserves the
user slot. The 12 registry and seven preceding recoloring tests pass together
(19/19). Strict chunk 1404 re-audit remains zero hard failures and zero soft
warnings. The native-executable and integration limits above still apply.
