# Chunk 1430 OpenAL listener and environment transitions

Port commit `69fb688863845ed717683ebd8ba200b1568cd4b1`.

The two complete functions in `src/common/audio/sound/oalsound.cpp` cover
163 native lines and 123 managed lines. The port updates listener orientation
and position, selects forced, dry or profile reverb, and handles transitions
into and out of water.

The managed listener uses the existing reverb catalog and shares the water
flag with the channel controller. The backend applies reverb, filters and
pitch in native order, reports modified presets, and supplies the active
channels. Water transitions exclude UI and unbound sources.

Three recording-backend tests and the warnings-as-errors build passed.
Port coverage passed and strict re-audit reported zero hard failures and
zero soft warnings. Live OpenAL and EFX integration remain outside the
tested scope.

All 14 solution test projects passed with zero failures.
