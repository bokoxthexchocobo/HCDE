# GitHub push gate repairs

The queued chunks 1392-1406 were blocked by a Client host crash, a platform
assumption in a search-path test, and two trace-contact failures.

## Repairs

- VmRenderMemoryArena allocated using NativeMemory.AlignedAlloc but freed
  using NativeMemory.Free. Windows requires AlignedFree. The corrected pair
  prevents the fatal heap failure; released block pointers are cleared.
  Invalid negative/oversized allocations now fail before advancing state.
- The search-path test assumed Linux while running on Windows. The Unix
  path builder is now independently callable and tested on every OS; Collect
  keeps its original runtime platform selection. A separate test checks that
  dispatch, including the Windows absence of Unix search directories.
- A pitched ray touching a flat far-sector floor could be a few ulps below
  the opening after division. CombatTraceLineCheck normalizes contact within
  1e-12 before native opening classification. A regression distinguishes that
  roundoff from a full 16.16 step below the floor, which still blocks.

The conversion tally claims no new native lines for these repairs. Existing
test assertions were retained; none were skipped or disabled. The shared
native LineCheck implementation was not weakened or rewritten.

## Validation

- Full solution build with warnings as errors: zero warnings/errors.
- Full 14-project gate passes with zero failures, including Client 3,396,
  Playsim 20,742, MigrationMatrix 11 and Scripting 1,132.
- Strict chunks 1392-1406 re-audit: zero hard failures and soft warnings.
- All 15 queued chunks pass coverage against their original port SHAs.
- Chunk 1406 oracle regenerated without changes; seven parser tests pass.

Evidence: github-gate-build.log and github-gate-full-suite.log. Earlier
diagnostic logs reproduce the Client crash and trace failures before repairs.
