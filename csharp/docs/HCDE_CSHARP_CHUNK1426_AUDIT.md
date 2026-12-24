# Chunk 1426 OpenAL channel controls

Port commit `2c5f753cd14f94dcd7b3e1063c750d8751ced9d3`.

Eight complete functions in `src/common/audio/sound/oalsound.cpp` account
for 176 native lines and 187 managed lines. The port covers channel
volume and pitch, stopping and recycling sources, sample offsets,
pause slots, device activity, source synchronization and 3D updates.

The managed controller preserves source call order and grouped pause
behavior. The spatial update retains the native near-source threshold,
rolloff inputs and Z-axis conversion. Invalid pause slots raise an
explicit error. The backend interface represents OpenAL calls, sound
engine notifications, rolloff and stopped-source purging.

Three focused tests passed against a recording backend. They cover source
membership after eviction, overlapping pause slots, underwater pitch,
relative positioning, device transitions and sample-offset errors.
Live OpenAL execution and native engine wiring were outside the tested scope.
The warnings-as-errors build passed. Port coverage and strict re-audit
passed with zero hard failures and zero soft warnings.

## Follow-up audit

Compared all eight native bodies with the managed controller and recording
backend tests. Reviewed source capture before channel-end callbacks, eviction
and recycling order, pause-slot transitions, synchronization filtering,
device gain ordering and the spatial threshold and axis conversion.
No new findings within the tested scope. Strict audit and coverage passed.

All 14 solution test projects passed with zero failures.
The fresh full gate passed all 14 projects with zero failures.
