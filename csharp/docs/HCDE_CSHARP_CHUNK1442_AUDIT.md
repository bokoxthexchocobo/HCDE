# Chunk 1442 sound sequence state and mode queries

Port commit `2dfe8efa98eb6ab773fb66e3f598e89b7fcc0f64`.

Thirteen complete functions in `src/sound/s_sndseq.cpp` cover 206 native
lines. The 149-line managed port captures and restores sequence state,
including source identity, playback offsets, choices, and parent-child
links. It also applies relative state changes and compares nested modes.

The managed snapshot reapplies saved attenuation on restore and resolves
sequence IDs by name against the current catalog. Three focused tests
cover a JSON round trip with reordered definitions, changes to active
nodes, source types, invalid snapshot data, and nested or cyclic modes.
Native save archive interoperability and live playback remain unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.

## Follow-up audit

Reviewed source and link restoration, name-based choice resolution,
relative offset changes, loop flags, and nested mode queries. No new
behavioral findings in the reviewed scope. Port coverage, strict re-audit,
and all 14 test projects passed. Native save archive interoperability
and live playback remain unverified.
