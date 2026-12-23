# Chunk 1421: Replay-gain lifecycle and persistence

Port commit: `a2ff177df80383db90ecadd80b0545f227f61b3d`.

## Credited scope

Four complete functions in `src/common/audio/music/music.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| SaveGains | 515-531 | 17 |
| ReadGains | 533-551 | 19 |
| setreplaygain | 553-572 | 20 |
| CheckReplayGain | 574-689 | 116 |

Total: 172 native lines; managed module: 143 lines. All exact ranges passed
uncredited_range_check.py before tally insertion. Existing replay-gain helper
implementations, hashing, declarations and inter-function comments receive
no additional credit. All managed source work landed in one port commit
before tally/docs.

## Behavior and reuse

Persistence constructs the app-data replaygain.ini path, opens Gains and
writes existing cache values using native-compatible six-decimal formatting.
It attempts config writing even when section creation fails. ReadGains uses
the existing read-once cache flag and lazily parses section entries with the
existing strtod-compatible float parser. The flag is set before loading;
a failed first read does not retry, matching native behavior.

Check resets volume to one before fluid/mod callbacks and the replay-gain
enabled check. It opens the song, obtains the narrowed length, transfers the
reader, reads config and calls the cache-key service. Empty or skipped keys
do not clear the previous current hash. Cached gain bypasses decoding; missing
gain is measured only when calculation is enabled.

A local decoder starts subsong zero without looping. External-player formats
close immediately. Existing PCM sample helpers prepare all four int16/float
mono/stereo cases with native scaling and the greater-than-eight-minute cap.
The decoder closes before analyzer creation. Initialization and analysis
status must equal GAIN_ANALYSIS_OK before retrieving, printing, caching,
applying and saving a calculated gain. Calculated gain remains unclamped.

The manual command reuses the real existing command/gain helpers, including
active-song/hash checks, usage text, numeric-prefix parsing, the upper 10 dB
cap and save-before-volume-update order. Shared chunk 1418 state supplies
music volume, active handle and replay-gain enablement.

## Ownership correction

Native CheckReplayGain allocates a music-reader wrapper before hash/cache
checks but leaves it allocated on several pre-decoder exits. The managed
port releases unconsumed wrappers on empty-key, cached-gain, calculation-off
and exception paths. Successful wrapping owns the file; decoder opening owns
the wrapper even on failure. Local files close if length/wrapping fails, and
decoder/analyzer/config scopes release resources on errors.

This is an intentional native leak correction. Wrapper/file destruction is
not included in the native call-trace oracle; managed ownership assertions
cover it separately. Decoder, analyzer and config closures are native-traced.
Host adapters must honor the documented transfer contract, including errors
after decoder ownership is accepted.

## Evidence and limits

native_replay_gain1421.py compiles all four extracted bodies with prior native
lookup/stream integration and deterministic config/decoder/analyzer adapters.
It reuses prior generator declarations without running prior case generation.
All 32 cases match exact callback/config/decode/analyzer traces, prepared
channel float bits, persistence values, volume bits and current hash.

Cases cover all four PCM formats, unsupported input preparation, empty fills,
the analysis time cap, cached/empty-key/disabled paths, repeated checks,
config read-once and section failures, prefix/hex parsing, decoder open/start/
external-output failures, analyzer status failures, uncapped calculated gain,
manual caps, signed zero, usage and missing-song/hash diagnostics.

Ten focused tests also check resource cleanup across six exception stages,
cache-exit wrapper disposal, failed read-once behavior and calculated versus
manual caps. All created managed files, readers, configs, decoders and
analyzers close exactly once in those tests.

Existing cache, numeric formatting/parsing, command and sample helpers are
reused. Cache-key computation remains an unchanged required callee; actual
file decoding, gain-filter/analyzer mathematics, config I/O and map internals
are adapters rather than newly validated implementations. Fixture map order
is the adapter's insertion order. Invalid native formats, platform-specific
NaN parsing, concurrent callbacks, live audio and engine binding are outside
scope. This establishes the credited orchestration and prepared samples,
not complete replay-gain or whole-engine playback readiness.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: ten passed, zero failed; all 32 extracted native cases match.
- Six padding-scanner regressions pass; the new module has no padding hits.
- Port-commit coverage: native 172 / managed 143, minimum required 86.
- Strict chunks 1420-1421 re-audit: zero hard failures and zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,489, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1421-build.log, conversion1421-targeted.log and
conversion1421-full-suite.log. Chunk 1420's follow-up audit and fresh passing
14-project gate were pushed before starting this port.

## Follow-up audit before chunk 1422

Reviewed all four native bodies against the managed controller and reused
cache/number/command/PCM helpers. No new correctness findings were identified
within the documented adapter scope. Rechecked config path and write order,
read-once failure semantics, volume/callback gates, cache-key/hash state,
cached versus calculated paths, four PCM preparations and time cap, decoder
closure before analysis, analyzer status checks, persistence and manual caps.

All 32 native fixtures regenerated unchanged. Six scanner regressions pass;
strict chunk 1421 re-audit reports zero hard failures and zero soft warnings;
port coverage remains native 172 / managed 143. The fresh full gate passes
all 14 projects with zero failures (audit1421-full-suite.log). The intentional
wrapper leak correction remains separately covered by managed ownership
tests, including service exceptions. Actual hashing/decoding/analysis,
config I/O, post-transfer host ownership violations and live playback remain
outside the audited scope.
