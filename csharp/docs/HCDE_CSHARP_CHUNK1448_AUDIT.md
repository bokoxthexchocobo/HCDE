# Chunk 1448 Doom player sound resolution

Port commit `3ecfb6069ecbfcda5e97f5b01567f27e94621deb`.

Six complete functions in `src/sound/s_advsound.cpp` cover 157 native
lines. The 134-line managed port integrates player slot lookup with the
existing sound resource resolver. It also selects actor sound classes from
skin and player settings, resolves extended names, and compares sound
identity through aliases while preserving random group identity.

Twenty focused tests cover existing resource resolution plus the new
skin, Hexen fallback, extended-name, and equivalence behavior. Live
playback remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.

## Follow-up audit

Extended-name lookup previously passed the base name through even when
neither candidate existed. The lookup now returns the native no-sound
result in that case. A regression assertion covers a missing variant
and base name alongside the existing successful fallback.
