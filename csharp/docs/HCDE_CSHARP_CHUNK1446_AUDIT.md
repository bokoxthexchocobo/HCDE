# Chunk 1446 Doom sound channel snapshots and diagnostics

Port commit `160048ce5849b5405f7408bb001bdd928b928ab9`.

Four complete functions in `src/sound/s_doomsound.cpp` cover 215 native
lines. The managed port captures sample positions in save order,
restores channels with evicted and absolute-time flags, applies legacy
pitch scaling, and schedules restart after the native two-tic delay.
The debug display draws the oldest channel first and honors its viewport
limit.

Three focused tests cover a managed JSON round trip, saved channel order,
source validation, sync cleanup after a failed position query, and debug
rendering. Native save archive compatibility and live playback remain
unverified.

The coverage tool counts physical file lines so embedded console color
markers agree with the C# migration integrity check.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.

## Follow-up audit

Reviewed snapshot ordering, sample offsets, legacy pitch conversion,
restored flags, sync cleanup, and debug placement against the native
functions. No new behavioral findings in the reviewed scope. Coverage,
strict re-audit, and all 14 test projects passed. Live playback and native
save archive compatibility remain unverified.
