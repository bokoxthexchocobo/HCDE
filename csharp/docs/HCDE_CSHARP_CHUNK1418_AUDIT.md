# Chunk 1418: Music streams and PCM lifecycle

Port commit: `191766efd24685f44b0805557396baff45306316`.

## Credited scope

Eleven complete functions in `src/common/audio/music/music.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| S_CreateCustomStream | 164-182 | 19 |
| S_StopCustomStream | 184-193 | 10 |
| S_PauseAllCustomStreams | 195-205 | 11 |
| FillStream | 208-241 | 34 |
| S_CreateStream | 244-264 | 21 |
| S_PauseStream | 267-270 | 4 |
| S_StopStream | 272-279 | 8 |
| S_StartMusicPlaying | 288-312 | 25 |
| S_PauseMusic | 322-330 | 9 |
| S_ResumeMusic | 339-347 | 9 |
| S_ResetMusic | 385-394 | 10 |

Total: 160 native lines; managed module: 160 lines. All exact ranges passed
uncredited_range_check.py before tally insertion. No declarations, global
containers, inter-function comments or remaining engine/playlist functions
are credited. All source work landed in one port commit before tally/docs.

## Behavior and integration

Custom streams validate channel count, narrow the native size parameter,
select float32/int16 format and forward the real callback/user-data pair.
Successful streams play before registration. Stop removes by reference
identity before disposal. Global custom pause state is sticky: repeated
requests do nothing, including for a stream created after the last pause.

FillStream preserves float fill/gain and signed-16 conversion with reusable
storage, native float operation order and scaling by 1/32768. The integer
backend receives half the output byte count. Partial trailing bytes retain
native behavior on success; failed fills clear every output byte. Creation
records the backend format, doubles non-float buffer sizes and always
requests float output. Replacements are created before the previous stream
is disposed, without an extra Stop; a nonpositive new buffer size retains
the previous stream. Stop clears ownership before disposal.

Playback start rescales relative volume before stop, runs fluid/mod gain
callbacks before backend start, preserves null-error diagnostics and only
notifies volume on success. Pause/resume commit state after backend and
stream calls. Reset only force-stops when paused and clears state after
successful stop. Failed backend calls propagate without a success fallback.

Required host services provide actual stream/device and ZMusic operations.
The relative-volume getter/setter is the explicit integration seam to
I_SetRelativeVolume and chunk 1415; no additional native credit is assigned
to that callee. Logical song IDs represent opaque native handles, including
pointer-style debug text. A fill with no active song raises an explicit
managed error rather than forwarding an invalid native handle.

## Evidence and limits

native_music_streams1418.py compiles the eleven extracted native bodies.
All 28 cases match exact PCM output bytes, callback/creation/start/stop/
pause/disposal order, diagnostics, float-bit volume state and return values.
Cases include float/int16/other input-format handling, gain factors, a
zero saved-relative divisor, start/fill/creation failures, null error text,
zero/negative output sizes, odd byte lengths, 64-bit custom-size narrowing,
absent handles, repeated pause/resume and stream replacement/retention.

Six focused tests cover those fixtures, callback/user-data identity and
channel rejection, registered music callback failure clearing, replacement
ownership, pause/reset exception state and sticky custom-pause behavior.
Every successfully created fixture stream is disposed exactly once.

The oracle targets little-endian float32/int16 and deterministic single-thread
backend adapters. It does not decode music or drive an audio device, test
concurrent callbacks, callbacks after song teardown, native invalid buffer/
pointer use, arbitrary backend partial writes, playlist/update logic or
whole-engine playback. Stream fill assumes a successful backend fills the
requested byte range, as the native caller does. Live audio and runtime
engine binding remain outside this chunk's validated scope.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: six passed, zero failed; all 28 extracted native cases match.
- Six padding-scanner regressions pass; the new module has no padding hits.
- Port-commit coverage: native 160 / managed 160, minimum required 80.
- Strict chunks 1417-1418 re-audit: zero hard failures and zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,464, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1418-build.log, conversion1418-targeted.log and
conversion1418-full-suite.log. Chunk 1417's follow-up audit and fresh passing
14-project gate were pushed before starting this port.

## Follow-up audit before chunk 1419

Reviewed all eleven native bodies against the managed stream controller.
No new correctness findings were identified within the documented adapter
scope. Rechecked custom format/channel selection and ownership, sticky pause
state, PCM buffer lengths and float operation order, failure clearing,
format-driven output sizing, create-before-dispose replacement, nonpositive
buffer retention, relative-volume/gain callback order, start diagnostics and
pause/resume/reset state commits after successful backend calls.

All 28 native fixtures regenerated unchanged. Six scanner regressions pass;
strict chunk 1418 re-audit reports zero hard failures and zero soft warnings;
port coverage remains native 160 / managed 160. The fresh full gate passes
all 14 projects with zero failures (audit1418-full-suite.log). Concurrent
callbacks, arbitrary backend partial writes, invalid native buffers/handles,
actual device output and live engine binding remain outside this audit.
