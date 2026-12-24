# Chunk 1437 remaining ZMusic configuration

Port commit `19e5ad84cafe20f1c7d1fbb9e230ce10f1eac93c`.

Forty complete setting callbacks in `src/common/audio/music/music_config.cpp`
cover 200 native lines. The 115-line managed addition registers the remaining
FM synth, WildMidi, MMAPI, GME, sndfile, and tracker settings alongside the
software synth settings from chunk 1436.

Six focused tests across the two chunks cover the full and Lite registries,
bank flags, native OPN-to-ADL key mappings, replay gain overrides, and
validation of tracker sample rates. The registry uses the existing CVar
backend seams. Live ZMusic integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.

## Follow-up audit

Checked full and Lite availability, bank flags, OPN-to-ADL mappings,
replay gain, and tracker sample-rate validation against the native
callbacks. No new behavioral findings in the reviewed scope. Port coverage,
strict re-audit, and all 14 test projects passed. Live ZMusic integration
remains unverified.
