# Chunk 1431 OpenAL effects and stopped sources

Port commit `2d8ba3dae7c0c1696985beb549d4b3689fe28938`.

Four complete functions in `src/common/audio/sound/oalsound.cpp` cover
155 native lines and 165 managed lines. They cover AL and ALC error
reporting, stopped-source cleanup, and cached reverb effect configuration.

The effect loader tries EAX reverb, standard reverb, and null effects in
native order. It clamps preset parameters to the native EFX ranges,
preserves pan values for EAX, and reapplies settings when marked modified.
The managed controller releases failed allocations and disposes cached
effects it owns. Source cleanup walks a snapshot so removal cannot skip
an adjacent stopped entry. Chunk 1426 exposes the shared active-source
view for this operation.

Three focused recording-backend tests and a warnings-as-errors build
passed. Coverage passed and strict re-audit reported zero hard failures
and zero soft warnings. Live OpenAL and EFX integration remain outside
the tested scope.

All 14 solution test projects passed with zero failures.

## Follow-up audit

Reviewed error retrieval and reporting, effect fallback and cache behavior,
parameter clamps, and removal of adjacent stopped sources against the native
functions. No new findings in the reviewed scope. Port coverage and strict
re-audit passed. The full gate passed all 14 projects with zero failures.
