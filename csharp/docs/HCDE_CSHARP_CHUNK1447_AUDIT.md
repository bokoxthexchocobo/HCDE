# Chunk 1447 Doom sound actions and resource commands

Port commit `69447860a760dced6082abbd3c438455b5e8faf8`.

Thirteen complete functions in `src/sound/s_doomsound.cpp` cover 157 native
lines. The 146-line managed port connects script and console sound actions
to the existing dispatch, reads sound lumps, resolves player sounds, and
selects nested random sounds through the host's synchronized draw.

Seven focused tests across the actions and dispatch slices cover packed
flags, detached coordinates, skin resolution, short reads, nested random
lists, console output, and local loop restrictions. The managed selector
reports malformed random lists instead of looping indefinitely. Live game
and renderer integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.

## Follow-up audit

Compared packed sound flags, detached origins, player-sound resolution,
short lump reads, nested random selection, and console guards against
the native functions. No new behavioral findings in the reviewed scope.
Port coverage, strict re-audit, and all 14 test projects passed. Live
game and renderer integration remains unverified.
