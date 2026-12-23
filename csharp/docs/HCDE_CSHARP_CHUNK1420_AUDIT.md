# Chunk 1420: Song switching and console controls

Port commit: `0b8fc6db92bf90aa86a3e55279f15b99fe51e198`.

## Credited scope

Three complete functions in `src/common/audio/music/music.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| S_ChangeMusic | 691-834 | 144 |
| changemus | 943-969 | 27 |
| stopmus | 977-982 | 6 |

Total: 177 native lines; managed module: 129 lines. All exact ranges passed
uncredited_range_check.py before tally insertion. Previously credited
lookup/lifecycle/stream functions, declarations and inter-function comments
are excluded. All managed source work landed in one port commit before
tally/docs. The native local handle is initialized null and never assigned;
its unreachable non-null branch is folded without changing behavior.

## Behavior and integration

ChangeMusic checks enabled state and playlist gating before game-specific
lookup. The actual name/order callback runs before null/empty handling.
Same-song comparison precedes URI stripping and preserves looping checks,
subsong acceptance/rejection and restart behavior. A same-song backend start
failure still creates the stream and returns true, matching native behavior.

Only lowercase file:// is stripped. Music opens through chunk 1419 and is
fully read and rewound before old music stops. A missing/unopened file leaves
the old song intact. Zero volume or a disabled state after rewind records
name/order/loop/LastSong and disposes the reader without backend opening.

Device, mod-player and volume maps are queried in native order. A present
volume override bypasses replay gain; otherwise the required gain service
runs. Reader wrapping transfers ownership; mod-player setting occurs before
backend song opening. Open errors preserve native diagnostic/state timing,
including the cleared current name in the load-failure print. Metadata is set before
new playback starts; a new-song start failure returns false with the loaded
handle retained and base order zero. Successful starts use the real chunk
1418 gain/callback/stream sequence and then commit the requested order.

ChangeCommand checks enabled state, clears the actual playlist before a
request, parses the optional order through the native atoi service and
uses native loop/force defaults. Without a request it prints current status.
StopCommand clears the playlist, uses the real lifecycle stop with force
false and clears LastSong so volume changes do not restart the song.

The caller supplies consistent chunk 1419 lifecycle, chunk 1418 streams and
playlist instances and binds lifecycle ChangeMusic to this controller. A
focused test exercises Lifecycle.StartMusic through real switching followed
by StopCommand. Explicit host services provide maps, full reads/rewind,
backend format/status/open/start, replay gain, settings, CVARs and diagnostics.
No actual replay-gain analysis or decoding is credited here.

## Evidence and limits

native_music_change1420.py compiles all three extracted native bodies plus
the previous native lifecycle/stream bodies for integration. It executes
only the prior generator's declaration/setup prefix, stopping before its
case generation, and replaces the previous ChangeMusic stub with the actual
native body. Type/callee adapters preserve the native control flow.

All 38 cases match exact lookup/read/rewind/map/wrapper/backend/gain/stream
and console traces, return values, metadata, handles, pause/stream state,
volume float bits and playlist size. Cases cover disabled/playlist gates,
lookup remapping/order changes, null/empty names, same-song paths, URI case,
resource failures, deferred playback, overrides, backend open/start/stream
failures, default finder behavior and both commands, including atoi prefix
parsing. Opaque handles use logical IDs and comparisons use ASCII fixtures.

Eight focused tests cover those fixtures, four pre-transfer exception stages,
new-song versus same-song start-failure semantics and lifecycle/console
integration. Pre-transfer files close on read/rewind/replay/wrap exceptions;
read/rewind failures preserve old playback. Successful wrapping transfers
ownership to the host backend. All normal fixture file/stream resources
close exactly once, with fixture cleanup after observation excluded from
the native trace.

The oracle uses deterministic I/O, maps and music backend adapters. Real
replay-gain analysis, post-transfer backend exception cleanup, arbitrary
non-ASCII folding, concurrent/reentrant callbacks, decoding, audio devices
and live engine binding remain outside coverage. Native undefined argument
cases, such as atoi overflow, are not claimed. This validates the credited
adapter-level switching behavior, not whole-engine playback readiness.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: eight passed, zero failed; all 38 extracted native cases match.
- Six padding-scanner regressions pass; the new module has no padding hits.
- Port-commit coverage: native 177 / managed 129, minimum required 89.
- Strict chunks 1419-1420 re-audit: zero hard failures and zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,479, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1420-build.log, conversion1420-targeted.log and
conversion1420-full-suite.log. Chunk 1419's follow-up audit and fresh passing
14-project gate were pushed before starting this port.

## Follow-up audit before chunk 1421

Reviewed all three credited native bodies against the switching controller
and real lifecycle/stream integration. No new correctness findings were
identified within the documented adapter scope. Rechecked enabled/playlist
gates, lookup order changes, same-song/subsong/restart branches, URI stripping,
read/rewind before old-song shutdown, deferred playback, map lookup order,
volume override versus replay gain, reader transfer, mod setting and open
diagnostics, start-failure metadata and console command defaults/cleanup.

All 38 native fixtures regenerated unchanged. Six scanner regressions pass;
strict chunk 1420 re-audit reports zero hard failures and zero soft warnings;
port coverage remains native 177 / managed 129. The fresh full gate passes
all 14 projects with zero failures (audit1420-full-suite.log). Replay-gain
analysis, post-transfer backend exceptions, asynchronous/reentrant callbacks,
actual decoding/device output and live engine binding remain outside scope.
