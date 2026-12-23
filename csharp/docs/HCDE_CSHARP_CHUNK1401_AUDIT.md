# Chunk 1401: Fixed-point BSP portal coverage

Port commit: `1ea9a1c298d3100d666cdd9f28d3df675f5fe530`.

## Credited scope

| Function in `src/r_data/portalgroups.cpp` | Range | Managed method |
| --- | --- | --- |
| FCoverageBuilder::GetIntersection | 112-140 | GetIntersection |
| FCoverageBuilder::PartitionDistance | 148-151 | PartitionDistance |
| FCoverageBuilder::PointOnSide | 159-162 | PointOnSide |
| FCoverageBuilder::CollectNode | 170-276 | CollectNode |
| BuildPortalCoverage | 291-311 | BuildPortalCoverage |

Five complete functions total 165 native lines in one translation unit.
All ranges passed the uncredited-range check before insertion. The managed
implementation has 139 lines. Declarations, native constructor, grouping
functions, and inter-function comments are excluded.

## Behavior and boundaries

Coverage displaces polygon vertices before signed 16.16 conversion, rounds
vertices and the original center to even, and traverses the BSP with that
unchanged center. Intersections reject parallel/outside segments and round
coordinates half up, including negative ties. Partition distance uses the
native float-rounded node length. The clipping epsilon is six fixed-point
units, not six map units.

Point classification preserves R_PointOnSide's DMulScale shift before its
comparison. Replacing it with an ordinary cross-product sign would change
the near-line behavior. This header callee is implemented as a dependency
without receiving native credit here.

Edges are assigned or split, clipped polygons are reconstructed with the
native endpoint rule, and children are visited front then back. Leaf indices
retain their traversal order and duplicates. Each recursion owns its scratch
lists instead of sharing native static arrays, allowing independent calls
to execute concurrently.

Typed immutable tree nodes replace tagged pointers. Empty polygons,
zero-length partitions, nonfinite/out-of-range displaced coordinates and
unknown tree types report explicit errors. The input adapter computes node
length from its fixed direction using native float precision. Portal group
creation, map-to-tree adapters, renderer clipper integration and complete
game playback are outside this chunk. Very deep tree stack exhaustion and
extreme-coordinate arithmetic overflow were not stress-tested.

## Validation

- Solution build with warnings as errors: zero warnings/errors.
- Focused regression suite: 11 passed, zero failed.
- Native differential oracle: 968 matching polygons across axis-aligned and
  diagonal BSP partitions, four polygon sizes, and positive/negative half-LSB
  displacement. Cases also exercise clipping tolerance and repeated splits.
- Additional tests cover parallel/outside/endpoint intersections, both signs
  of half-up rounding, shifted point classification, original-center epsilon
  routing, displacement, leaf ordering, duplicate indices, concurrent calls
  and invalid geometry.
- Coverage gate: native 165, managed 139, minimum 83.
- Strict re-audit of chunks 1400-1401: zero hard failures, zero soft warnings.

The reproducible oracle generator is
`csharp/tools/native_portal_coverage1401.py`. It extracts the actual native
builder and BuildPortalCoverage function bodies, compiles them with WSL g++,
and supplies minimal array/map/BSP adapters. Managed tests compare the
checked-in output fixture. This validates these algorithms rather than a
running native renderer.

## Full solution gate

The required gate was run across all 14 projects and returned failure.
MapLoader passed 1,122/1,122; Gamedata passed 1,146/1,146, including the new
chunk 1400 capacity test. Client's host crashed after 422 reported passes,
so its partial Passed summary does not establish a passing assembly.
Playsim passed 20,739 and failed the same two
SectorEntryUsesNativeLineCheckOpening cases with ceiling=false for both
reverse values.

MigrationMatrix initially passed ten tests and failed
CommittedMatrixMatchesGenerator. An isolated rerun passed all 11 tests.
The initial low-verbosity output did not identify its generator exception;
the transient failure is recorded rather than treating the full gate as
successful. No changes were made to unrelated Client/Playsim tests or the
matrix test implementation. No push was performed.

Local evidence: `conversion1401-build.log`, `conversion1401-targeted.log`,
`conversion1401-full-suite.log`, and `conversion1401-matrix-recheck.log`.

## Follow-up audit

Reviewed fixed conversion, float node lengths, shifted side classification,
intersection bounds and rounding, edge reconstruction, and recursive ordering
against the credited native functions. No new defects were found. Added a
translated, reversed-direction partition regression covering one-sided and
split polygons, intersection position, and partition distance. All 12 focused
tests pass, including the 968-case native oracle. Strict chunk 1401 re-audit
reports zero hard failures and zero soft warnings. Integration and extreme
geometry limits above remain outside this audit.
