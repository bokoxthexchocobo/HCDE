# Chunk 1439 sound sequence interpreter

Port commit `790411429847d9c8139aecbc5db06a3029e8600a`.

Nine complete functions in `src/sound/s_sndseq.cpp` cover 267 native
lines. The 257-line managed port executes compiled SNDSEQ words and
handles sequence activation, delays, modes, child sequences, playback
updates, and stop sounds. The host supplies compiled definitions, source
dispatch, and randomness.

Four tests cover timed and playback-driven waits, loops, mode selection,
child completion, stop behavior, the shared delay-once rewrite, and
corrupted commands. The interpreter also caps non-yielding work per
tick. Live renderer playback remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.
