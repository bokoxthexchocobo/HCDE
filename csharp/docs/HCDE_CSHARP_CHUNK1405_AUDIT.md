# Chunk 1405: Palette remap range operations

Port commit: `7280e8d88feda6cd4c33ba903ce378a04f904f3d`.

## Credited scope

All credited ranges belong to `src/common/engine/palettecontainer.cpp`.

| Native function | Range | Managed method |
| --- | --- | --- |
| IndexOutOfRange(int) | 332-342 | IndexOutOfRange |
| IndexOutOfRange(int,int) | 344-348 | IndexOutOfRange |
| IndexOutOfRange(int,int,int,int) | 350-354 | IndexOutOfRange |
| FRemapTable::AddIndexRange | 419-452 | AddIndexRange |
| FRemapTable::AddColorRange | 460-517 | AddColorRange |
| FRemapTable::AddDesaturation | 525-571 | AddDesaturation |
| FRemapTable::AddColourisation | 579-602 | AddColourisation |
| FRemapTable::AddTint | 610-633 | AddTint |
| FRemapTable::AddColors | 792-813 | AddColors |

Nine whole functions total 230 physical native lines in one translation
unit. All ranges passed uncredited checks before tally insertion. The
managed source has 160 lines. Declarations, intervening comments, identity
initialization and the AddToTranslation string grammar are not credited.

## Behavior and boundaries

The three validator overloads consolidate into one loop which logs every
invalid argument in native order, then returns whether any failed. Invalid
indices return false before table mutation or matching.

Index ranges swap reversed endpoints and targets, round double interpolation
away from zero, and apply global remapping to both destination and source.
Single-index ranges use the first target, unlike the midpoint rule in the
player colorset helper. RGB ranges interpolate with doubles, truncate to
integers and retain native PalEntry byte wrapping rather than saturating.

Desaturation clamps factors to 0-2, swaps reversed factors, and uses the
77/143/37 weighted intensity. Colourisation uses its native double luminance;
tint retains float arithmetic and amount scaling. Both deliberately exclude
the end index and do not reverse descending ranges. Source colors always
come from the base palette rather than earlier table edits.

Imported colors consume sequential RGB bytes and write through global
destination remapping. Transparency compares the mapped destination with the
requested transparent index, so palette index zero can remain opaque when a
different transparent index is requested. Empty/reversed ranges retain
native operation-specific return and mutation behavior.

Palette and global remap inputs are snapshots. Existing Client RemapTable
arrays are reused. Matching and diagnostics are required host callees.
Matcher invocation/write order follows the source: desaturation matches
before publishing the palette value; color ranges/tint/imports publish the
palette value before matching. Operations are not transactional on host
errors. Invalid matched indices are rejected explicitly. Managed guards
also reject nonfinite desaturation factors and truncated RGB input.

The implementation supports standard 256-entry tables. Full range-string
parsing, native palette-container ownership/storage, renderer integration and
startup registration remain outside this chunk. The AddColors operation is
tested as a real binding to chunk 1404's palette dispatch. Caller wiring of
the other range grammar is still required.

## Validation

- Solution build with warnings as errors: zero warnings/errors.
- Focused range suite: six passed, zero failed.
- Native reference: all 84 return values and 21,504 remap/palette entry pairs
  match across six operations, seven ranges and two base palettes. Cases
  include reversed/single/out-of-bounds ranges, nonidentity remapping, byte
  wrapping, out-of-normal tint amounts and desaturation factor clamping.
- Additional tests cover ordered diagnostics without mutation, first-target
  selection, exclusive endpoints, mapped transparency, truncated input,
  matcher write order, nonfinite factors and actual registry/JASC decoding.
- Coverage: native 230, managed 160, minimum 115.
- Strict chunks 1404-1405 re-audit: zero hard failures, zero soft warnings.

The reproducible generator `csharp/tools/native_remap_ranges1405.py` extracts
the original native functions and their identity-initialization dependency,
compiles with WSL g++ and floating-point contraction disabled, and writes the
checked-in binary fixture. Identity initialization is fixture support and is
not newly credited. The oracle suppresses console diagnostics; managed tests
verify their text and order separately. An identical deterministic matcher
isolates the table algorithms rather than validating a native color matcher
or a running renderer. The oracle samples selected channel/range inputs;
it does not exhaust the complete input space.

## Full solution gate

The required 14-project gate returned failure. Twelve projects passed,
including MigrationMatrix 11/11, Scripting 1,132/1,132, Gamedata 1,146/1,146
and MapLoader 1,123/1,123. Client reported 2,937 passes and one failure in
Collect_IncludesLinuxSharePaths before its test host crashed; its complete
assembly remains unverified. Playsim reported 20,739 passes and the same two
SectorEntryUsesNativeLineCheckOpening failures with ceiling=false for both
reverse values. These blockers were recorded in preceding audits.

The six new range tests and the preceding audit's combined 19 tests passed
independently. No push was performed. Local logs: `conversion1405-build.log`,
`conversion1405-targeted.log`, `conversion1405-full-suite.log`, and
`conversion1404-reaudit.log`.

## Follow-up audit

Compared all nine credited functions with native code and regenerated the
84-case binary oracle without fixture changes. No new defects were found.
Added checks for half-step index rounding away from zero, constructor input
snapshots and the different zero-count import return rules at starts zero
and one. All seven focused tests pass; strict re-audit remains zero hard
failures and zero soft warnings. The prior integration and input-space
limits above still apply.
