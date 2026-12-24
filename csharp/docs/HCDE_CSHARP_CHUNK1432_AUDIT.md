# Chunk 1432 OpenAL sound startup

Port commit `4e2fec603599a2bb6f28ccb5c049ec13eb554cc3`.

`StartSound` and `StartSound3D` span 276 native lines in
`src/common/audio/sound/oalsound.cpp`. The 199-line managed port handles
source acquisition and eviction, 2D and 3D positioning, rolloff, reverb,
seek offsets, and cleanup after OpenAL errors. It uses the existing buffer
length query and shares the free, active, reverb, and pause state with the
channel controller.

Four recording-backend tests passed. They cover paused playback and resume,
failed setup and binding, priority and distance eviction, manual and
linear attenuation, and absolute and elapsed seek offsets. Live OpenAL
playback remains unverified.

Port coverage passed. Strict re-audit of chunks 1426 through 1432 reported
zero hard failures and zero soft warnings.

The warnings-as-errors build and all 14 solution test projects passed.

## Follow-up audit

Reviewed source selection and eviction, pause and reverb membership,
2D and 3D attenuation, resume offsets, and failure cleanup against the
two native functions. No new behavioral findings in the reviewed scope.
The 2D zero-length loop still submits the native non-finite offset, while
the 3D path submits zero. Recording backends verify call order and state
transitions. Live device behavior remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero
soft warnings.
