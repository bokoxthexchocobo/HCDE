# Chunk 1438 ambient sound actor lifecycle

Port commit `51641be96d50dbf956ca6fed3b8785f6c1fcd6d5`.

Six complete functions in `src/sound/s_advsound.cpp` cover 156 native
lines. The 145-line managed port uses parsed SNDINFO ambient definitions
to handle activation, ticking, deactivation, sound precaching, and
attenuation through host callbacks.

Three tests cover continuous playback and stop, randomized repeat timing,
distance and volume scaling, cached timing from sound length, and missing
definition or sound handling. Live renderer playback remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.
