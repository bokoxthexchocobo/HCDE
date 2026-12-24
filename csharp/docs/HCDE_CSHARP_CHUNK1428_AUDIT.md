# Chunk 1428 OpenAL diagnostics and device options

Port commit `7ee7df10524a733c16096e7299e49a26117b14b4`.

Six complete functions in `src/common/audio/sound/oalsound.cpp` account
for 153 native lines and 175 managed lines. They cover status and source
statistics, driver reporting, device and resampler menus, and selection
of the lowest-priority bound source for eviction.

The port preserves device fallback queries, independent error checks for
core and EFX diagnostics, console formatting, and menu defaults. Source
ranking prefers lower priority, then greater distance, and retains
iteration order for exact ties. The managed resampler menu handles missing
entry points and omits missing names.

Four focused tests passed against a recording backend, and the solution
built with warnings treated as errors. Live OpenAL queries and menu
binding remain outside the tested scope. Coverage passed on the port
commit. Strict re-audit reported zero hard failures and zero soft warnings.

All 14 solution test projects passed with zero failures.

## Follow-up audit

Compared the six native functions with the managed diagnostics and recording
backend tests. Reviewed query ordering, independent core and EFX errors,
current-device fallback, the device-list terminator, resampler availability,
and priority and distance tie-breaking. No new findings in the tested scope.
Coverage and strict re-audit passed.
The fresh full gate passed all 14 projects with zero failures.
