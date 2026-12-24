# Chunk 1451 advanced sound queries and MUSINFO

Port commit `4971dd12054e790bcc66516ad1519ab0f31952c3`.

Ten complete functions in `src/sound/s_advsound.cpp` cover 164 native
lines. The C# port measures sound duration, inspects sound links and
player lists, looks up archive sound names, and parses ordered MUSINFO
map entries. Player precaching shares the ported sound table.

Focused tests verify longest-choice duration, player sound resolution,
archive lookups, reserved-slot listings, and MUSINFO overrides. The
host supplies resource lookup, sound duration loading, and map
discovery. Live engine integration remains unverified.

Port coverage passed. The strict re-audit reported zero hard failures
and zero soft warnings for chunks 1450 and 1451.

The build completed with zero warnings. All 14 solution test projects passed after the matrix generator stopped replacing files whose content was unchanged.

## Follow-up audit

Duration queries now recognize the reserved DSEMPTY resource before
calling the duration loader. Regression coverage exercises both an
ordinary alias and a player slot bound to that resource. Port coverage,
strict re-audit, and all 14 solution test projects passed.
