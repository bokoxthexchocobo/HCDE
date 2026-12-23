# Chunk 1409: Subsector connectivity and section grouping

Port commit: `96c1f9251aa1855a2de67505764c2d81a48ce2da`.

## Credited scope

All seven complete functions are in `src/r_data/r_sections.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| MakeKey(int,int) | 139-142 | 4 |
| MakeKey(subsector) | 144-147 | 4 |
| GroupSubsectors | 167-175 | 9 |
| CompileSections(list,raw) | 231-274 | 44 |
| GroupSections | 543-569 | 27 |
| GroupWorkingSet | 577-637 | 61 |
| CheckForSharedSidedef | 645-658 | 14 |

Total: 163 native lines. Exact ranges passed uncredited checks before
insertion. Packed keys are used by actual subsector bucket production;
they are not unused helpers added for credit. No declarations, intervening
comment bands or second translation unit are credited.
Managed implementation: 168 physical lines.

## Behavior and boundaries

The port reuses chunk 1408 subsector, segment, sidedef and section objects.
GroupSubsectors preserves subsector input order within packed sector and
mapsection keys. CompileSections consumes one explicitly selected bucket,
pops seeds from the end, follows partner edges transitively, and removes
visited indices. It retains same-render-sector checks, miniseg merging and
the no-section-merge compatibility flag.

The caller chooses bucket traversal order. The no-argument native
CompileSections orchestrator, native TMap iteration and missing-sector
repair remain unported and uncredited. Tests sort keys explicitly on both
sides; they do not assert native TMap enumeration parity.

Section grouping requires one supplied outer-loop bound per section.
FindOuterLoops is not implemented or credited. Header BoundingRect distance
is an uncredited dependency: it preserves the native max/min edge-distance
formula, including its non-Euclidean behavior. GroupSections retains
contiguous sector/mapsection runs, the first-section special case and
skipping of later empty sections. GroupWorkingSet preserves strict <256
distance, transitive expansion, pointer-identity sidedef sharing, output
order and the section-to-group lookup.

Work items own copies of the outline subsector arrays. Group seeds transfer
their owned storage, while joined candidates retain theirs, matching the
native move/append distinction without changing chunk 1408's output.
Empty section input and a missing bound are explicit argument errors.
Triangulation, renderer registration and game startup remain outside scope.

## Validation

`native_section_grouping1409.py` extracts the seven actual function bodies
and BoundingRect definition, compiles with WSL g++ and floating-point
contraction disabled, and records five grouping cases plus two connectivity
cases. Minimal array/level/geometry adapters supply the resources; sorted
bucket traversal and explicit bounding boxes define the unported seams.

The tests compare section-to-group maps, ordered group membership,
concatenated subsector indices and remaining moved/retained work state.
Cases cover transitive distance, the exact 256 cutoff, long-distance shared
sides, sector/mapsection transitions, skipped empty sections, singleton
groups, and compatibility-flag connectivity. Additional assertions cover
reference-vs-value sidedef identity, null sides, packed arithmetic,
input-order buckets, non-Euclidean distance, argument errors, and actual
connectivity-to-outline-to-group integration.

This is selected-algorithm coverage with supplied bounds, not full native
map compilation or renderer parity. Arbitrary malformed graph resources,
extreme-coordinate distance arithmetic and complete maps are not exhausted.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: seven passed, zero failed.
- Port-commit coverage: native 163 / managed 168, minimum required 82.
- Strict chunks 1408-1409 re-audit: zero hard failures, zero soft warnings.
- Full solution gate: all 14 projects passed with zero failures, including
  Client 3,403, MapLoader 1,136, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1409-build.log, conversion1409-targeted.log and
conversion1409-full-suite.log. Chunk 1408's follow-up audit and its passing
full gate were published before this port began.

## Follow-up audit before chunk 1410

Reviewed all seven credited functions against the native source and
regenerated the five grouping and two connectivity fixtures without a
content change. No additional correctness findings were identified within
the credited scope. Rechecked seed pop order, dynamic partner worklist
growth, bucket membership, compatibility flags, contiguous run grouping,
strict distance cutoff, sidedef identity and seed-move/candidate-append
ownership. The supplied ordering and bounds boundaries remain explicit.

Strict chunk 1409 re-audit: zero hard failures and zero soft warnings.
Port-commit coverage remains native 163 / managed 168. The fresh full gate
passes all 14 projects with zero failures (audit1409-full-suite.log).
These checks do not establish native TMap iteration or full-map parity.
