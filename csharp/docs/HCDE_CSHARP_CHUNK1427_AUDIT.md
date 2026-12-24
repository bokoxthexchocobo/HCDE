# Chunk 1427 OpenAL buffers and volume propagation

Port commit `17f6b165caa39911d89aae29f45fa82767e74a62`.

Eight complete functions in `src/common/audio/sound/oalsound.cpp` account
for 167 native lines and 174 managed lines. They cover SFX and music
volume propagation, buffer duration and sample counts, output rate, raw
PCM upload and buffer unloading.

Raw upload preserves signed 8-bit conversion, whole-frame alignment and
loop-point handling. Upload failures release the generated buffer,
including exceptions raised by the backend. Invalid length-query metadata
returns zero. The unsupported-loop warning is tracked per controller.
Unload stops matching sources through the chunk 1426 channel controller
before deleting the buffer.

Four focused tests passed against recording backends. The tests exercise
byte conversion, loop points, backend errors, cleanup, volume ordering
and shared channel state. A warnings-as-errors solution build passed.
Live OpenAL calls and device behavior remain outside the tested scope.
Port coverage passed and strict re-audit reported zero hard failures and
zero soft warnings.

## Follow-up audit

Compared the eight credited functions with the native renderer. Reviewed
signed-byte conversion, frame rounding, loop extension handling, error
checks, gain propagation, and stopping matching channels before buffer
deletion. No new findings in the tested scope. The per-controller warning
and exception cleanup remain documented managed behavior.

All 14 solution test projects passed with zero failures.
Coverage and strict re-audit passed. The matrix generator test failed on the first gate run, passed in isolation and passed on the full retry. All 14 projects passed on that retry.
