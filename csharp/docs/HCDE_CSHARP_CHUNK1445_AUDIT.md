# Chunk 1445 Doom sound lifecycle and level updates

Port commit `bb7692b3fc79baed8460a429ebb571f4cbbc55d7`.

Seven complete functions in `src/sound/s_doomsound.cpp` cover 183 native
lines. The 174-line managed port coordinates sound and music startup,
shutdown, level-specific SNDINFO and SNDSEQ reloads, sound precaching,
listener updates, and sequence ticks across levels.

Three focused tests exercise initialization and shutdown order, reloads
when definitions change, primary-level precaching, and listener and
sequence updates while running or paused. Live engine and renderer
integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.

## Follow-up audit

Compared renderer and engine lifecycle order, level-specific definition
reloads, actor and level precaching, and listener and sequence updates
with the native functions. No new behavioral findings in the reviewed
scope. Port coverage, strict re-audit, and all 14 test projects passed.
Live engine and renderer integration remains unverified.
