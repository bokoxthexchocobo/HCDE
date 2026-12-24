# Chunk 1429 OpenAL decoded loading and renderer updates

Port commit `701c8043ac65590fa4fc759ff6d1ff955f5a185c`.

Eight whole functions in `src/common/audio/sound/oalsound.cpp` cover
165 native lines and 177 managed lines. The port maps PCM formats,
uploads decoded bytes, translates and clamps loop tags, handles device
disconnects, and provides channel timing and audibility calculations.

The decoder closes before upload. The managed port rejects invalid
decoder byte counts and cleans up allocated buffers when upload fails
or a backend call throws. The renderer resets on a disconnect and skips
source purging for that update. The clock, decoder, and device operations
are supplied through a backend interface.

Three recording-backend tests and a warnings-as-errors build passed.
Coverage passed on the port commit and strict audit reported zero hard
failures and zero soft warnings. Live decoding, OpenAL device calls and
clock integration remain outside the tested scope.

All 14 solution test projects passed with zero failures.

## Follow-up audit

Compared the eight credited functions with the native renderer and the
recording backend tests. Reviewed PCM format selection, decoder disposal,
read sizes, upload cleanup, loop scaling and bounds, disconnect recovery,
clock conversion and audibility. No new findings within the tested scope.
The managed byte-count guard and exception cleanup remain intentional.
Coverage and strict re-audit passed.
The fresh full gate passed all 14 projects with zero failures.
