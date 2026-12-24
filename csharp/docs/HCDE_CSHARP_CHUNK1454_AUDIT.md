# Chunk 1454 screen wipe timing, fade, and melt

Port commit `d3ead17176151686d4dd765350e802257fe43860`.

Six complete functions in `src/common/2d/wipe.cpp` cover 194 native
lines. The C# port handles the 32-tick crossfade, the melt's random
strip initialization and interpolation, and the capped and interpolated
frame loops. The host supplies textures, drawing, frame timing, sound
pausing, and overlay drawing.

Tests verify fade alpha, strip geometry, zero-tick behavior,
frame and overlay order, and state restoration at completion.
The burn effect and live renderer integration remain outside the
verified scope.

Port coverage and the strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.
