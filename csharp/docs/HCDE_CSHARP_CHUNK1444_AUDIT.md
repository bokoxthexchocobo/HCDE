# Chunk 1444 Doom sound emitter dispatch

Port commit `e146f2e83ce89c661a3c5f17ad12bdc9afaca410`.

Twenty-five complete functions in `src/sound/s_doomsound.cpp` cover 187
native lines. The 175-line managed port routes gameplay sound requests and
channel controls for actors, sectors, polyobjects, detached points, and
non-positional sounds. It preserves compatibility checks, local playback,
rumble flag precedence, and source cleanup rules.

Four focused dispatch tests and the four spatial sound tests passed. They
cover source filtering, no-stop behavior, distance settings, relinking,
and the channel rules for stopping and changing sounds. Live actor and
renderer wiring remain unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.

## Follow-up audit

Compared actor and level filtering, local playback, no-stop checks,
rumble flag precedence, channel compatibility, and relink behavior with
the native dispatch functions. No new behavioral findings in the reviewed
scope. Port coverage, strict re-audit, and all 14 test projects passed.
Live actor and renderer wiring remain unverified.
