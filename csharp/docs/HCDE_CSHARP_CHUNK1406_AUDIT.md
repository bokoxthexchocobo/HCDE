# Chunk 1406: Palette range parser and identity helpers

Port commit: `8ae380b55f6097a98d270026f46c448a40a605a8`.

## Credited scope

All ranges belong to `src/common/engine/palettecontainer.cpp`.

| Native function | Range | Managed method |
| --- | --- | --- |
| FRemapTable::operator== | 362-369 | TablesEqual |
| FRemapTable::MakeIdentity | 377-393 | MakeIdentity |
| FRemapTable::IsIdentity | 401-411 | IsIdentity |
| FRemapTable::AddToTranslation | 641-784 | AddToTranslation |

Four whole functions total 180 physical native lines in one translation
unit. Every range passed uncredited checks before insertion. Credited
managed source has 137 lines. No declarations, intervening comments, scanner
bodies or previously credited range-operation bodies are counted.

## Behavior and boundaries

The parser uses the existing C-mode VmFScanner and chunk 1405 operations.
It accepts index ranges, bracketed integer RGB ranges, percent-prefixed
desaturation ranges with integer/float channels, hash-prefixed colorization,
and at-sign tint amounts. Source indices are checked after reading the
required separators. Target validation and its false result belong to the
underlying operation. Negative channel signs are rejected by the literal
grammar as in the native function. Hex integer indices and leading-dot
fractions are supported. Parsing returns immediately after one operation,
preserving native tolerance of trailing text.

MakeIdentity copies base palette entries, writes identity indices and makes
only nonzero entries opaque. Explicit count arguments represent native
NumEntries within the existing 256-entry backing arrays; unused entries
remain untouched. Equality compares counts and palette values, with a same
reference fast path; it deliberately ignores remap bytes. IsIdentity always
checks all 256 remap bytes and ignores palette values.

ApplyRegistryRange binds this real parser to chunk 1404's required AddRange
operation. It translates only VmScriptException to the registry's recoverable
range error. Bad grammar can therefore log and continue while unexpected
matching/storage failures propagate. A helper returning false is not changed
into an exception, matching native TRNSLATE's ignored operation result.

Base palette input is a snapshot. The caller must use matching palette/remap
resources for the parser and range-operation instance. Invalid entry counts
outside 0-256 are rejected rather than accessing outside the arrays.
Complete native palette-container ownership, automatic startup registration
and renderer/game playback remain outside this chunk.

## Validation

- Solution build with warnings as errors: zero warnings/errors.
- Focused parser suite: five passed, zero failed.
- Native reference: 20 expression outcomes and all 5,120 remap/palette entry
  pairs match, including five syntax errors, one false target-validation
  result, hex indices, fractional factors and accepted trailing text.
- Additional tests check partial entry counts, alpha preservation, untouched
  entries, palette-only equality, remap-only identity, diagnostics, and the
  recoverable error adapter.
- A real registry pipeline applies all five range forms, continues after a
  malformed range, copies an inherited translation and preserves independent
  arrays. Both range parsing and application execute the ported code.
- Coverage: native 180, managed 137, required minimum 90.
- Strict chunks 1405-1406 re-audit: zero hard failures, zero soft warnings.

The generator `csharp/tools/native_remap_parser1406.py` compiles the original
native parser and range operations with WSL g++, disabling floating-point
contraction. It reuses the preceding oracle's literal C++ data adapters and
adds a minimal C-mode scanner adapter for the selected numeric/punctuation
grammar. This is not the complete native FScanner; the comparison establishes
the selected parser dispatch and operation results, not all scanner syntax
or error-message formatting. Native console diagnostics are suppressed in
the oracle and are covered separately by managed tests. Matching uses the
same deterministic function on both sides. Other input combinations and a
running renderer were not exhaustively tested.

## Full solution gate

The required gate ran all 14 projects and returned failure. Twelve projects
passed, including MigrationMatrix 11/11, Scripting 1,132/1,132, Gamedata
1,146/1,146 and MapLoader 1,123/1,123. Client's host crashed after 1,229
reported passes; its partial Passed summary does not verify the assembly.
Playsim reported 20,739 passes and the same two
SectorEntryUsesNativeLineCheckOpening failures with ceiling=false for both
reverse values. These blockers were also recorded in earlier audits.

The five new parser tests and preceding chunk's seven-test audit passed
independently. No push was performed. Local logs: `conversion1406-build.log`,
`conversion1406-targeted.log`, `conversion1406-full-suite.log`, and
`conversion1405-reaudit.log`.

## Follow-up audit and GitHub gate

Reviewed the four credited functions against native source and regenerated
the 20-case oracle without fixture changes. No new defects were found.
Additional tests cover count-limited equality, zero-entry initialization and
propagation of unexpected matcher failures through the registry adapter.
All seven chunk-specific tests pass in the complete Client run.

The previously recorded full-gate blockers were repaired separately; see
HCDE_CSHARP_GITHUB_GATE_FIXES.md. The full gate now passes all 14 projects,
including Client 3,396/3,396 and Playsim 20,742/20,742, with zero failures.
Chunks 1392-1406 pass strict re-audit (zero hard/soft) and individual coverage
checks on their recorded port commits. Historical failed-run results above
remain the evidence from those earlier runs.
