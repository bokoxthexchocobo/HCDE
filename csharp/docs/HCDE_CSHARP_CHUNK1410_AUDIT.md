# Chunk 1410: Section compilation, bounds and output

Port commit: `7303cce83611d50f60e4e24c9a69ddb0d35b5e91`.

## Credited scope

Three complete functions in `src/r_data/r_sections.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| CompileSections() | 184-223 | 40 |
| FindOuterLoops | 497-535 | 39 |
| ConstructOutput | 668-759 | 92 |

Total: 171 native lines; managed source: 202 lines. Exact ranges passed
uncredited checks before tally insertion. No declarations, intervening
comment bands, second translation unit or header helper bodies are credited.

## Behavior and dependencies

CompileSections traverses caller-ordered sector/mapsection buckets through
chunk 1409's actual connected-subsector traversal. It chooses the last
non-null sector in each raw group, repairs missing actual-sector references,
carries the prior sector across groups, uses sector zero initially, and
clears bucket storage. Actual-sector references remain separate from the
existing render-sector resource, matching the native distinction.

FindOuterLoops scans referenced endpoints, flushes loop bounds at separators
and the final sentinel, and selects containing bounds. It preserves FLT_MAX
empty bounds, the source's 1e32 comparison and conditional loop-start cursor
advance. In an outer/inner/larger-outer sequence, the reported start remains
the native cursor value rather than being silently corrected to the final
loop's true index. Unused aggregate-bounds and polyorg locals have no
observable result and are omitted. The resulting bounds directly feed
chunk 1409's section grouping.

ConstructOutput assigns global temporary line indices, omits separators,
collects distinct original same-sector two-sided sidedefs, and creates real
output arrays with section views into shared storage. It resolves line
partners after all indices exist, assigns owner sections, accumulates bounds,
stores sidedefs/subsectors, updates subsector back-references, and builds
first-section/count tables. Output retains native short mapsection
conversion, initial metadata and unassigned subsector tail slots. Sector
indices without groups remain -1; FixMissingReferences is not implemented
or credited, so degenerate missing back-references remain missing.

Typed side/linedef topology and actual-sector resources replace native
level pointers. Bucket order and side-map order are required dependencies;
their contents are validated as complete permutations of the real keys.
Native TMap algorithms and iteration order are not credited or approximated
implicitly. The native harness uses an explicitly sorted map adapter; the
managed comparison supplies that same ordering. Additional tests verify
that supplied reverse order is honored. No native-TMap enumeration parity
is claimed.

The supported path is the native one-shot section build. Allocator behavior,
FixMissingReferences, diagnostic printing, CreateSections startup wiring
and complete game rendering remain outside this chunk.

## Validation scope

`native_section_output1410.py` extracts the three actual bodies, the seven
previously ported connectivity/grouping dependencies, and the BoundingRect
header definition. Minimal array, map, geometry and level adapters compile
with WSL g++ and floating-point contraction disabled. Three fixture cases
compare raw groups, repaired actual sectors, outer-loop bounds/start,
sector index tables, every line/partner/side/owner, side/subsector arrays,
subsector back-references, temporary indices and section metadata/views.
Input outlines are explicitly supplied for these cases; the native outline
algorithm is not reimplemented in the harness.

Cases exercise cross-group partners, removed separators, sidedef filtering
and deduplication, repeated sides across groups, short conversion, nested
loops with conditional cursor advance, connected-group sector repair,
empty first sections, skipped later sections and unassigned subsectors.
Additional tests cover fallback order, shared backing arrays, map-provider
requirements, invalid resources and an actual managed pipeline from bucket
compilation through outlines/merging, bounds, grouping and output.

The fixtures do not establish exhaustive map geometry, native TMap ordering,
malformed-pointer behavior, complete renderer parity or startup integration.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: six passed, zero failed.
- Port-commit coverage: native 171 / managed 202, minimum required 86.
- Strict chunks 1409-1410 re-audit: zero hard failures, zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,403, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1410-build.log, conversion1410-targeted.log and
conversion1410-full-suite.log. Chunk 1409's follow-up audit and passing
14-project gate were pushed before this port began.

## Follow-up audit before chunk 1411

Reviewed all three credited bodies against their managed implementations
and regenerated the three extracted-native fixtures without a content
change. No new correctness findings were identified in the supported
one-shot build. Rechecked sector fallback traversal, FLT_MAX bounds and
conditional cursor advance, global line indexing, partner resolution,
sidedef topology filtering, output views, metadata and back-references.
Map-order dependencies and unported degenerate-reference repair remain
explicit limits of this audit.

Strict chunk 1410 re-audit reports zero hard failures and zero soft
warnings; port-commit coverage remains native 171 / managed 202. The fresh
full gate passes all 14 projects with zero failures
(audit1410-full-suite.log).

The remaining eight section/allocator/debug functions total 137 native
lines. They remain uncredited under the 150-line minimum rather than being
combined with a second translation unit or padded with declarations.
