# Chunk 1449 SNDINFO loading and link integrity

Port commit `1389de499776343061c22dd132258f2d0ae96483`.

Seven complete functions in `src/sound/s_advsound.cpp` cover 165 native
lines. The 152-line managed port coordinates global and local SNDINFO
parsing, Strife voice registration, compatibility locking, and cycle
diagnostics. It checks link cycles before disabling their owners so
sounds that only reference a broken definition can still resolve.

Three focused tests cover ordered loading, valid aliases, mixed alias
and random-list cycles, and local reload behavior. Failed parses retain
the previous catalog. Live game-level wiring remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.

## Follow-up audit

Strife voice registration previously bypassed player-reserved slot checks
and could replace a compatibility alias instead of its linked resource.
The managed loader now rejects reserved slots and redirects valid
compatibility mappings. Regression coverage checks both cases.
