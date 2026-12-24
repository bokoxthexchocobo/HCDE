# Chunk 1441 sound sequence source controls

Port commit `d0c49e1b4d6339593e95d7ac06ae999310a8ffab`.

Nineteen complete functions in `src/sound/s_sndseq.cpp` cover 208 native
lines. The 114-line managed controller connects the compiled SNDSEQ catalog
to actor, sector, and polyobject starts and stops. It also exposes active
sector sequence queries, slot lookup, and sound precache marking.

Focused tests cover replacement order, missing names and numbers, stored
sector channel flags, source identity, and precache results. The compiler
and interpreter tests also passed. Live renderer integration remains
unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.
