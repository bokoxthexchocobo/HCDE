# Chunk 1435 OpenAL renderer startup and teardown

Port commit `2144a159441685826233ac71e7b249613bfc8563`.

Seven complete functions from `src/common/audio/sound/oalsound.cpp`
account for 383 native lines. The 374-line managed renderer opens a
device, configures a context, loads extension entry points, allocates the
source pool, and configures EFX and resampling. It disposes stream and
effect owners while the context is current, then closes the device.

Four recording-backend tests cover device fallback, context attributes,
source and resampler setup, ordered shutdown, and failures in context
activation and optional EFX setup. Live OpenAL device integration remains
unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. The warnings-as-errors build and all 14 solution test projects passed.
