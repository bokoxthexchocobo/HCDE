# Chunk 1415: Music initialization and MIDI source loading

Port commit: `fe72dd993b9f99a1b3f2b086f43ad3e96fcd2e34`.

## Credited scope

Fourteen complete functions in `src/common/audio/music/i_music.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| zmusic_printfunc | 98-120 | 23 |
| mus_NicePath | 123-127 | 5 |
| mus_pathToSoundFont | 129-133 | 5 |
| mus_openSoundFont | 135-138 | 4 |
| mus_sfopenfile | 140-143 | 4 |
| mus_sfaddpath | 145-148 | 4 |
| mus_sfclose | 150-153 | 4 |
| SetupGenMidi | 163-177 | 15 |
| SetupWgOpn | 179-188 | 10 |
| SetupDMXGUS | 190-200 | 11 |
| I_InitMusic | 210-237 | 28 |
| I_SetRelativeVolume | 246-251 | 6 |
| I_SetMusicVolume | 258-262 | 5 |
| GetMIDISource | 301-339 | 39 |

Total: 163 native lines; managed module: 160 lines. All exact ranges passed
uncredited_range_check.py before tally insertion. No declarations, CVAR
macro bodies, dump commands or inter-function comments are credited.
All managed source work landed in the one port commit before tally/docs.

## Behavior and integration

The controller preserves initialization callback order, including volume and
enabled callbacks seeing the previous nomusic state and MIDI-device setup
seeing the new state. It installs all seven typed callbacks, forwards
soundfont handles and nullable results, applies message severity thresholds,
and skips startup bank lookups for lite builds.

GENMIDI uses the existing startup loader's shared validation helper. The
new adapter sends exactly 175 * 36 instrument bytes, matching the native
ZMusic_SetGenMidi fixed-size copies. The existing loader still retains
trailer bytes and clones resource/callback buffers. That helper integration
is uncredited. DMXGUSC takes priority over DMXGUS; xg.wopn uses full-name
lookup. Relative volume remains unclamped; the double factor is clamped
before conversion to float and backend/CVAR callbacks.

MIDI loading resolves the current-song sentinel, music namespace and
full-name fallback. It requires a complete 32-byte read and successful
rewind, identifies the header, forwards the complete data/type to source
creation, reports failure and disposes the reader on every return or throw.

## Evidence and limits

native_music_init1415.py compiles the fourteen extracted native function
bodies with full and ZMUSIC_LITE adapters. Twenty-one cases match exact
callback, resource, bank-byte, volume-bit, diagnostic and reader traces plus
returned handles, state and errors. Eight focused tests also check repeated
initialization state ordering, short-read/seek/non-MIDI stop stages, reader
cleanup when source creation throws, factor clamping and shared startup
buffer/trailer preservation.

Host adapters capture engine callees; they do not implement actual CVAR
callback bodies, soundfont/filesystem internals, MIDI identification or
synthesis/decoder internals. Dump commands, statistics, live audio playback
and engine binding remain outside this chunk's coverage.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: eight passed, zero failed; all 21 extracted native cases match.
- Six padding-scanner regressions pass.
- Port-commit coverage: native 163 / managed 160, minimum required 82.
- Strict chunks 1414-1415 re-audit: zero hard failures and zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,446, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1415-build.log, conversion1415-targeted.log and
conversion1415-full-suite.log. Chunk 1414's follow-up audit and fresh
14-project passing gate were pushed before this port began.

## Follow-up audit before chunk 1416

Reviewed all fourteen native bodies against the managed controller, shared
GENMIDI validator and reader lifetime handling. No new correctness findings
were identified within the documented host-adapter scope. Rechecked severity
thresholds, all seven callbacks, full/lite initialization order, bank sizes
and fallback priority, float conversion and volume ordering, namespace and
current-song resolution, short-circuit rewind, failure diagnostics and
reader disposal. The native ZMusic bank consumer copies exactly 175 * 36
bytes; the existing startup loader continues preserving trailer bytes.

All 21 extracted native fixtures regenerated unchanged. Six scanner
regressions pass; strict chunk 1415 re-audit reports zero hard failures and
zero soft warnings; port coverage remains native 163 / managed 160. The
fresh full gate passes all 14 projects with zero failures
(audit1415-full-suite.log). Live audio, decoder/synthesizer internals and
engine binding remain outside the audited scope.
