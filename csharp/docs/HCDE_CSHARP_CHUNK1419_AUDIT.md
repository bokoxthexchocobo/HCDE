# Chunk 1419: Music lookup and playlist lifecycle

Port commit: `6288b3c177523510f1fd200edff527b097f51b43`.

## Credited scope

Eleven complete functions in `src/common/audio/music/music.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| OpenMusic | 100-123 | 24 |
| MusicExists | 125-141 | 17 |
| S_SetMusicCallbacks | 143-147 | 5 |
| MusicEnabled | 149-152 | 4 |
| S_UpdateMusic | 355-377 | 23 |
| S_ActivatePlayList | 405-421 | 17 |
| S_StartMusic | 430-433 | 4 |
| S_RestartMusic | 842-855 | 14 |
| S_MIDIDeviceChanged | 864-874 | 11 |
| S_GetMusic | 882-897 | 16 |
| S_StopMusic | 905-935 | 31 |

Total: 166 native lines; managed module: 145 lines. All exact ranges passed
uncredited_range_check.py before tally insertion. Stream functions already
credited to chunk 1418, declarations, the four-line DefaultFindMusic helper
and inter-function comments are not credited. All managed source work
landed in one port commit before tally/docs.

## Behavior and integration

Lookup prefers existing external files, then the supplied finder and music
namespace. Exactly -1 means missing; zero-length lumps are not opened and
are not diagnosed as missing. Existing external files do not fall back when
opening fails. MusicExists handles null without calling the filesystem and
shares lookup/length rules without opening a reader. The immutable callback
pair preserves LookupFileName identity; a missing managed finder is resolved
to the native DefaultFindMusic result by the real lookup helper. Enabled
state retains short-circuit enabled/nomusic evaluation.

Update calls the backend update and playing checks, then advances/activates
a playlist or force-stops. Activation records its initial position, stops
the current song and visits candidates forward or backward until success
or one complete cycle, then clears and prints failure. Start preserves the
native default force=false. Restart checks volume and detaches LastSong
before ChangeMusic; MIDI device reload snapshots name/order/loop before
stopping and uses that snapshot. Current music reports null/zero for an
empty name even if other state remains populated.

Stop respects an active playlist unless forced. It resumes music and stops
the actual shared chunk 1418 stream before stopping the backend song,
clears the song handle before closing it, then moves name to LastSong.
BackendException explicitly maps native std::runtime_error recovery: close
any remaining handle and clear the name, preserving the previous LastSong
on failure. Other exception types and errors during recovery close propagate.
The recovery intentionally retains native state, including a stream left
alive when an earlier resume/stop stage fails; fixture cleanup after the
observed result is outside the native parity trace.

Required services provide filesystem/lump calls, playlist navigation,
ChangeMusic, status/MIDI/update, enabled/volume state and backend stop/close.
Chunk 1418 supplies real shared handle, stream ownership and pause/resume
behavior. ChangeMusic/song opening internals remain an explicit callee seam.

## Evidence and limits

native_music_lifecycle1419.py compiles all eleven extracted native bodies
plus the previous stream bodies for integration. It reuses prior adapter
declarations without executing that generator; a CVAR adapter supports both
callback and scalar access without editing native function bodies.

All 36 cases match full lookup/file-close, playlist, shared stream and backend
traces, enabled/existence results, returned reader identity, current-music
values, metadata/handle/pause/stream/playlist state and propagated errors.
Cases cover default/custom finder results, missing/empty lumps, failed
external/reopen operations, playlist gating and cycling, restart volume and
enabled rules, MIDI checks, update progression, runtime-error recovery and
non-runtime propagation. Opaque handles use logical IDs in diagnostics.

Seven focused tests cover those fixtures, clear-before-close recovery and
LastSong preservation, recovery-close failure, unrelated exception types,
restart detachment, playlist exhaustion and callback identity/default lookup.
Successful fixture file readers and stream resources are closed once.

The oracle uses deterministic filesystem, playlist and backend adapters.
It does not implement real I/O, playlist parsing, ChangeMusic/song creation,
async/reentrant backend mutations, audio devices, synthesis or live playback.
These results establish the credited adapter-level control flow, not whole
music-engine readiness.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: seven passed, zero failed; all 36 extracted native cases match.
- Six padding-scanner regressions pass; the new module has no padding hits.
- Port-commit coverage: native 166 / managed 145, minimum required 83.
- Strict chunks 1418-1419 re-audit: zero hard failures and zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,471, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1419-build.log, conversion1419-targeted.log and
conversion1419-full-suite.log. Chunk 1418's follow-up audit and fresh passing
14-project gate were pushed before starting this port.

## Follow-up audit before chunk 1420

Reviewed all eleven native bodies against the managed lookup, playlist and
shared stream implementation. No new correctness findings were identified
within the documented adapter scope. Rechecked external-file precedence,
the exact -1 sentinel, empty lumps, default finder behavior, enabled checks,
update/playlist ordering, forward/backward cycle exhaustion, restart
detachment, MIDI metadata snapshots, current-music results, playlist stop
gating and clear-before-close runtime-error recovery.

All 36 native fixtures regenerated unchanged. Six scanner regressions pass;
strict chunk 1419 re-audit reports zero hard failures and zero soft warnings;
port coverage remains native 166 / managed 145. The fresh full gate passes
all 14 projects with zero failures (audit1419-full-suite.log). Recovery-close
errors and unrelated exception types retain their tested propagation.
Actual I/O, ChangeMusic internals, asynchronous/reentrant backend mutations,
playlist parsing and live audio remain outside this audit's scope.
