# Chunk 1416: Soundfont path and resource readers

Port commit: `2b6cb6f12211fadde4725228535d451806848f6b`.

## Credited scope

Eighteen complete functions in `src/common/audio/music/i_soundfont.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| FSoundFontReader::LookupFile | 53-67 | 15 |
| FSoundFontReader::AddPath | 75-95 | 21 |
| FSoundFontReader::pathcmp | 97-100 | 4 |
| FSoundFontReader::Open | 108-123 | 16 |
| FSoundFontReader::open_interface | 131-139 | 9 |
| FSF2Reader::FSF2Reader | 148-152 | 5 |
| FSF2Reader::OpenMainConfigFile | 160-168 | 9 |
| FSF2Reader::OpenFile | 170-178 | 9 |
| FZipPatReader::FZipPatReader | 186-190 | 5 |
| FZipPatReader::~FZipPatReader | 192-195 | 4 |
| FZipPatReader::OpenMainConfigFile | 197-200 | 4 |
| FZipPatReader::OpenFile | 202-215 | 14 |
| FPatchSetReader::FPatchSetReader | 223-262 | 40 |
| FPatchSetReader::OpenMainConfigFile | 265-270 | 6 |
| FPatchSetReader::OpenFile | 272-280 | 9 |
| FLumpPatchSetReader::FLumpPatchSetReader | 288-296 | 9 |
| FLumpPatchSetReader::OpenMainConfigFile | 298-301 | 4 |
| FLumpPatchSetReader::OpenFile | 303-311 | 9 |

Total: 192 native lines; managed module: 189 lines. Every exact range passed
uncredited_range_check.py before tally insertion. Declarations, header
accessors, manager discovery/selection and inter-function comments are not
credited. All managed source work landed in one port commit before tally/docs.

## Behavior and integration

Reader lookup searches paths from newest to oldest before the unprefixed
name. AddPath normalizes backslashes and trailing slashes, rejects empty
or disallowed absolute paths and moves comparison-equal paths to the end.
Loose POSIX patch sets use case-sensitive comparison; other readers use
case-insensitive comparison. Null Open names select the main config and its
reported filename; lookup failures report an empty resolved filename.

SF2 readers generate real UTF-8 soundfont config bytes and only open matching
filenames. ZIP readers prefer existing archive entries using new/seekable
reader semantics, then fall back to loose files only when the entry is absent.
Loose config construction probes the direct filename, then all platform
fallback directories without stopping at a success: the last match wins.
Lump readers retain the original config lookup index, normalize the base
path, reject absolute filenames and reopen only found combined lump paths.

The existing cmdlib path normalization/extraction helpers are reused.
Required services supply native absolute-path classification and I/O.
Closed native readers are represented by null handles. Successful music
wrappers take ownership; failed wrapping disposes the handle and propagates
the exception. Native archive destruction is represented by idempotent
managed disposal. AsBackendReader connects to chunk 1415's typed callbacks.
Header-level base-path/main-name polymorphism and managed lifetime guards
are integration work, with no additional native credit.

## Evidence and limits

native_soundfont_readers1416.py compiles the eighteen extracted native
bodies in Windows and POSIX variants. All 26 fixture cases match exact
open/lookup/archive/new-seekable/wrapper traces, generated config bytes,
search-path order, resolved filenames, returned reader identities and
base/main-config names. Fixtures use ASCII paths; a separate managed test
checks UTF-8 config output. Native file-handle destruction is not instrumented
by this oracle; managed ownership tests check probe/result disposal and
wrapper transfer/failure cleanup. Archive destruction is traced natively.

Six focused tests cover those fixtures, last-match probe cleanup, typed
backend callbacks and single archive disposal, wrapper failure propagation,
existing-entry read failure without loose fallback, and UTF-8 config bytes.
The host adapters do not implement real loose-file/archive/lump I/O or
music-wrapper internals. Arbitrary non-ASCII case folding, manager discovery
and selection, decoder/synthesizer internals and live audio are outside this
chunk's coverage. This is an adapter-level port, not a live playback claim.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: six passed, zero failed; all 26 extracted native cases match.
- Six padding-scanner regressions pass; the new module has no padding hits.
- Port-commit coverage: native 192 / managed 189, minimum required 96.
- Strict chunks 1415-1416 re-audit: zero hard failures and zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,452, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1416-build.log, conversion1416-targeted.log and
conversion1416-full-suite.log. Chunk 1415's follow-up audit and fresh passing
14-project gate were pushed before this port began.

## Follow-up audit before chunk 1417

Reviewed all eighteen native bodies against the managed reader hierarchy.
No new correctness findings were identified within the documented adapter
scope. Rechecked reverse path priority and duplicate promotion, absolute-path
policy, case rules, null-name config dispatch, SF2 bytes and filename checks,
archive-entry precedence, last-success loose-config probing, normalized lump
base paths, reader ownership transfer and cleanup on wrapper failure.

All 26 Windows/POSIX native fixtures regenerated unchanged. Six scanner
regressions pass; strict chunk 1416 re-audit reports zero hard failures and
zero soft warnings; port coverage remains native 192 / managed 189. The
fresh full gate passes all 14 projects with zero failures
(audit1416-full-suite.log). Native file-handle destruction is checked through
managed ownership tests rather than instrumented in the oracle; real I/O,
non-ASCII case folding and live playback remain outside this audit's scope.
