# Chunk 1422: Sound backend lifecycle and VOC loading

Port commit: `431ee344b20fbd7915953f37950101bc7ac8f187`.

## Credited scope

Five complete functions in `src/common/audio/sound/i_sound.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| I_InitSound | 246-291 | 46 |
| I_CloseSound | 294-301 | 8 |
| GetSampleTypeName | 303-313 | 11 |
| GetChannelConfigName | 315-323 | 9 |
| SoundRenderer::LoadSoundVoc | 353-501 | 149 |

Total: 223 native lines; managed module: 174 lines. All exact ranges passed
uncredited_range_check.py before tally insertion. Null-renderer no-op methods,
CVAR callbacks, declarations and inter-function comments are uncredited.
All managed source work landed in one port commit before tally/docs.

## Backend behavior

Initialization logs the backend, sets the module directory and checks both
-nosound and -nosfx before choosing a renderer. The no-sound path creates
the null renderer and returns before validation or SFX-volume application.
Other paths select null/eternity/OpenAL case-insensitively, retaining OpenAL
compile-time and runtime checks, missing-runtime diagnostics and invalid
renderer fallback. Invalid backends unload engine samples and are disposed
before the null fallback and volume callback.

CloseSound unloads engine samples before renderer disposal and clears the
reference after disposal. If unloading throws, the live renderer remains
available. A null-result null-renderer factory raises an explicit managed
error rather than leaving invalid state. Sample and channel labels preserve
all ABI cases plus invalid-value fallbacks.

Required host services represent factories, device availability, arguments,
module directory, CVAR callback, engine unload, diagnostics and raw loading.
Renderer internals and native null-renderer no-op methods are not newly
implemented or credited. Initialization models normal startup or startup
after prior close; repeated initialization without closing is not claimed.

## VOC behavior and corrections

The loader retains the native signature check and fixed 26-byte block start.
It processes old/new PCM headers, continuations, silence, ignored mark/text,
repeat offsets and extra format data, including native codec checks and
metadata retained when formats are rejected. It copies actual PCM bytes,
writes unsigned 8-bit silence and calls the raw backend once with nullable
data, declared length, frequency, channels, bit depth and loop offsets.
Unknown block diagnostics and raw backend results/errors are preserved.

Managed parsing checks complete block headers, payload bounds and minimum
format-header sizes before access. Checked decoded sizes prevent wrap, and
the final written size is verified. Malformed data raises InvalidDataException
rather than reproducing native out-of-bounds reads or uninitialized output.

Native codec 4 sets bits to +16, but the silence write branch checks -16.
The port corrects that branch to zero signed 16-bit silence and advance the
write position, retaining following PCM and loop offsets. This intentional
native bug correction is tested separately from native byte comparisons.
Rejected raw data is a nullable memory value, preserving null versus empty
buffer semantics.

## Evidence and limits

native_sound_backend1422.py compiles all five extracted native bodies in
OpenAL-enabled and NO_OPENAL variants with deterministic renderer/raw-load
adapters. All 34 cases match exact initialization/cleanup/diagnostic/raw-load
traces, selected renderer, flags/handles, raw PCM bytes and metadata, and
sample/channel labels. Cases cover all backend paths, fallback failures,
command-line gates, codec variants, continuations, loops, extra information,
unknown/unsupported blocks, empty/invalid signatures and EOF termination.

Twelve focused tests also cover six truncated/undersized block forms,
corrected 16-bit silence with following PCM and loop positions, no-sound
callback suppression, unload failure state, factory contract errors and raw
backend exception propagation. Every fixture renderer is disposed once.

Native malformed blocks can read outside input, and native 16-bit silence
can expose uninitialized output. Those cases are excluded from the native
oracle and validated against explicit managed expectations. Real OpenAL or
eternity backends, raw decoder/device internals, actual sound playback,
concurrent callbacks, repeated startup without prior close and native invalid
pointer/overflow behavior remain outside scope. Native-valid deterministic
cases establish adapter-level parity, not whole audio-engine readiness.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: twelve passed, zero failed; all 34 extracted native cases match.
- Six padding-scanner regressions pass; the new module has no padding hits.
- Port-commit coverage: native 223 / managed 174, minimum required 112.
- Strict chunks 1421-1422 re-audit: zero hard failures and zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,501, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1422-build.log, conversion1422-targeted.log and
conversion1422-full-suite.log. Chunk 1421's follow-up audit and fresh passing
14-project gate were pushed before starting this port.

## Follow-up audit before chunk 1423

Reviewed all five credited native bodies against the backend controller and
VOC parser. No new correctness findings were identified within the documented
adapter scope. Rechecked argument/module ordering, no-sound early return,
OpenAL build/runtime gates, validity/fallback and unload/disposal ordering,
format labels, VOC signature and block interpretation, codec metadata, loops,
PCM bytes and nullable rejected data. Truncation guards and corrected +16-bit
silence remain intentional managed corrections with separate expectations.

All 34 native fixtures regenerated unchanged. Six scanner regressions pass;
strict chunk 1422 re-audit reports zero hard failures and zero soft warnings;
port coverage remains native 223 / managed 174. The fresh full gate passes
all 14 projects with zero failures (audit1422-full-suite.log). Unsafe native
malformed/uninitialized cases, real renderer/device internals, repeated
startup without closing and concurrent/live playback remain outside scope.
