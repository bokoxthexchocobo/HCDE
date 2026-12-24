# Chunk 1433 OpenAL callback stream playback

Port commit `aca4c4bd8b443665aa5c85b3f7fc0811e04895cb`.

Nine complete functions in `src/common/audio/sound/oalsound.cpp` cover
198 native lines. The 226-line managed port starts and stops callback
streams, applies volume and pause changes, reports frame position and
latency, and refills the queue or restarts it after an underrun.

The host supplies the initialized source, four buffers, and a shared
stream lock. Three recording-backend tests cover partial fills, state
changes, queue rollover, underrun recovery, exhaustion, latency, and
source errors. Live OpenAL playback remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero
soft warnings. The warnings-as-errors build and all 14 solution test
projects passed.

## Follow-up audit

Compared queue priming, pause and stop, offset accumulation, latency,
and underrun recovery against the native functions. No new behavioral
findings in the reviewed scope. The managed port serializes position
queries and queue changes under one shared lock. Recording backends
verify queue ordering and frame positions. Live playback remains
unverified.
