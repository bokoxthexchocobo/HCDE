# Chunk 1408: Section outlines and line merging

Port commit: `a5c6062379dd0c7002bb26459cc206367f9ee734`.

## Credited scope

| Function in `src/r_data/r_sections.cpp` | Range | Managed method |
| --- | --- | --- |
| FSectionCreator::MakeOutlines | 282-304 | MakeOutlines |
| FSectionCreator::MakeOutline | 312-446 | MakeOutline |
| FSectionCreator::MergeLines | 454-488 | MergeLines |

Three whole functions total 193 physical native lines in one translation
unit. All ranges passed uncredited checks. Managed source has 196 lines.
Declarations, intervening comments, grouping algorithms, allocator bodies,
angle-helper bodies, triangulation and output finalization are excluded.

The preceding palette translation unit has only 47 uncredited function
lines left (DetermineTranslucency and GenerateGlobalBrightmapFromColormap),
which remain uncredited rather than padding them with another file.

## Behavior and boundaries

MakeOutlines invokes a required compiled-subsector-group provider, builds
real section/line objects and only then assigns partner references. The
CompileSections implementation itself is not ported or credited here.
Typed vertex, side, segment and subsector inputs replace native pointers.
Managed objects provide stable line references without a native arena.

MakeOutline excludes same-render-sector partner segments from boundaries,
retains every original sidedef reference, and records outer minisegs. It
prefers a real sidedef whose first vertex is the segment's first vertex,
then joins segments by exact coordinate equality. Real sides outrank
minisegs when selecting a continuation. Signed round-to-even BAM-normalized
turns determine ambiguous choices, preserving native deltaangle behavior
rather than choosing an absolute-angle minimum.

Output retains native separators, reference segments, original side
duplicates, sector/mapsection IDs, group indices, temporary index -1 and
initial false flags. Unclosed-loop diagnostics retain the source's first
loop position. Native closure-check timing is preserved: if the final pick
consumes the last remaining segment, there is no extra terminal closure
validation. This port does not claim to repair malformed native node data.

MergeLines scans backward and compares sidedef object identity. It extends
unpartnered lines or merges both partnered sides when reverse adjacency
agrees, preserving original segment references and updating endpoints.
Separators prevent cross-loop merging. Managed guards reject invalid
subsector indices/nonfinite coordinates and avoid deleting a missing
partner-line index. Compiled grouping, outer-loop analysis, triangulation,
renderer registration and complete game playback remain outside this scope.

## Validation

- Solution build with warnings as errors: zero warnings/errors.
- Focused outline suite: six passed, zero failed.
- Five extracted-native geometry cases match every output section, line,
  side/subsector reference, partner reference and initial metadata field.
  Cases cover shuffled closed geometry, disconnected open edges, multiple
  loops/minisegs, reverse-adjacent paired merging and signed-turn selection.
- Additional tests verify diagnostics/separators, unpartnered merging,
  reference-vs-value sidedef identity, retained original sides, internal
  same-sector edges, empty groups, coordinate-equal distinct vertices,
  input ownership and required-resource errors.
- Coverage: native 193, managed 196, required minimum 97.
- Strict chunks 1407-1408 re-audit: zero hard failures, zero soft warnings.

`csharp/tools/native_section_outlines1408.py` extracts all three actual
native bodies and compiles with WSL g++ and floating-point contraction
disabled. Minimal geometry/array/allocation adapters provide the recorded
inputs; grouping returns those same explicitly supplied groups. A small
angle adapter reproduces atan2 and signed BAM normalization. This checks the
selected algorithm cases rather than the complete native grouping pipeline
or renderer. Arbitrary near-tie angles, extreme coordinates and full maps
were not exhaustively tested.

## Full solution gate

All 14 projects pass with zero failures, including Client 3,403/3,403,
MapLoader 1,129/1,129, Playsim 20,742/20,742, MigrationMatrix 11/11 and
Scripting 1,132/1,132. The audit of chunk 1407 and the authorized six-branch
cleanup were published before starting this port; the two unmerged tips
remain reachable through their published archive tags.

Evidence: conversion1408-build.log, conversion1408-targeted.log and
conversion1408-full-suite.log.

## Follow-up audit before chunk 1409

Reviewed all three credited bodies against their managed implementations;
no additional correctness findings were identified within this scope.
Regenerated the five extracted-native fixtures without a content change.
Rechecked real-side preference, signed turn ordering, first-loop diagnostic
coordinates, deferred partner assignment, reverse partner adjacency and
sidedef reference identity. The documented terminal closure-check quirk and
missing-partner guard remain deliberate boundaries, not additional credit.

The strict chunk 1408 audit reports zero hard failures and zero soft
warnings; port-commit coverage remains native 193 / managed 196. The fresh
14-project gate passes with zero failures (audit1408-full-suite.log).
The fixture cases do not establish exhaustive geometric or renderer parity.
