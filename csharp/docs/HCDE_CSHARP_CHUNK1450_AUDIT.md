# Chunk 1450 SNDINFO player sound registration

Port commit `b50c6dc4599fdf2ea981c17ff8b417ab37ce8871`.

Ten complete functions in `src/sound/s_advsound.cpp` cover 164 native
lines. The 142-line managed registry covers player sound assignment,
alias target capture, ordered skin override replay, and selection of
player sounds for precaching. The parser and Strife voice loader share
the registry's resource assignment rules.

Regression tests cover compatibility redirects, inherited random sound
limits, aliases across skin overrides, replay order, and precache
selection. Live archive lookup, skin loading, and precache consumers
remain outside the verified scope.

The port coverage check passed. The strict re-audit reported zero hard
failures and zero soft warnings for chunks 1449 and 1450.

The build completed with zero warnings and all 14 solution test projects passed.

## Follow-up audit

Duplicating an ordinary sound previously looked it up as a player slot
and could bind the destination to silence. Duplication now retains the
IDs of direct sounds, aliases, and random groups. A regression test also
checks that an unknown source still yields silence.
