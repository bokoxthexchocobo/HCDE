# Chunk 1440 SNDSEQ compiler

Port commit `b6ade643be5c243045d39cc7f5295060aa474b47`.

Five complete functions in `src/sound/s_sndseq.cpp` cover 291 native
lines. The 282-line managed compiler uses the existing scanner to load
ordinary and level-specific SNDSEQ lumps, preserve sequence IDs on
replacement, emit interpreter words, and apply numeric and Hexen
translations. Its catalog can initialize the chunk 1439 interpreter.

Six test cases cover opcode encoding, level overrides, mode selection
through the interpreter, Hexen translation precedence, and diagnostics
for malformed scripts. Unterminated definitions are reported even when
they appear first in a lump. Live playback remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.

## Follow-up audit

A random-volume range that quantized to zero previously emitted a zero
divisor, so the managed interpreter stopped the sequence as corrupt.
The compiler now emits a range of one for that case, yielding the
configured base volume and preserving the random draw. Regression cases
cover equal endpoints and a narrow nonzero range.
