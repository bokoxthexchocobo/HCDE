# Chunk 1436 software synthesizer configuration

Port commit `bf776169f3ee4dd9136754768ab77f2479439d7c`.

Forty-one complete setting callbacks in `src/common/audio/music/music_config.cpp`
account for 173 native lines. The 160-line port registers the FluidSynth,
GUS and TiMidity variables through the existing CVar registry, forwards
changes to a typed backend, updates normalized values, and requests a MIDI
restart when the backend signals one.

Three tests cover every registered callback, native defaults, full and
Lite availability, GUS aliases, normalized values, restart order, and
the FluidSynth replay gain override. Live ZMusic integration remains
unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.

## Follow-up audit

Compared the FluidSynth, GUS, and TiMidity declarations with the native
callbacks. Checked Lite availability, flag and key mappings, normalized
value storage before a restart, and the replay gain override. No new
behavioral findings in the reviewed scope. Coverage and strict re-audit
passed, and all 14 test projects passed. Live ZMusic remains unverified.
