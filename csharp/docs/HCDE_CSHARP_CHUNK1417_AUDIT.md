# Chunk 1417: Soundfont discovery and reader selection

Port commit: `90ffa5c179a05e569e8368b97163f3c783438ae6`.

## Credited scope

Five complete functions in `src/common/audio/music/i_soundfont.cpp`:

| Function | Range | Native LOC |
| --- | --- | --- |
| FSoundFontManager::ProcessOneFile | 323-381 | 59 |
| FSoundFontManager::CollectSoundfonts | 389-430 | 42 |
| FSoundFontManager::FindSoundFont | 438-459 | 22 |
| FSoundFontManager::OpenSoundFont | 467-527 | 61 |
| I_InitSoundFonts | 529-532 | 4 |

Total: 188 native lines; managed module: 160 lines. All exact ranges passed
uncredited_range_check.py before tally insertion. Reader functions already
credited to chunk 1416, declarations and inter-function comments are excluded.
All managed source work landed in one port commit before tally/docs.

## Behavior and integration

Discovery suppresses case-insensitive duplicate base names before opening
files. It zero-initializes the 16-byte header, detects SF2/WOPL/both WOPN
signatures by content and validates PK catalogs by entry count and the root
timidity.cfg entry. Short reads retain the zero-filled tail, including the
native ten-byte WOPL-header behavior. Resources close after use.

Collection preserves config section/key order, processes only Path keys,
expands and normalizes directories, scans recursively with the wildcard
mask and skips directory entries. The fallback HCDE bank is attempted only
when the accumulated collection remains empty; repeated collection retains
existing entries and suppresses duplicates.

Selection checks the type mask plus base or extension-bearing names before
using the first compatible fallback and emitting the native diagnostics.
Opening prioritizes loaded .cfg lumps even with a zero mask, then direct
SF2, direct GUS ZIP, existing loose configs and collected entries. Probes
close before reader construction. Invalid direct ZIP readers are disposed;
collected non-SF2 formats retain the native ZIP-reader path without an
additional validity check. A length guard safely represents the native
extension check for empty/short names and excludes the exact name .cfg.

Concrete chunk 1416 readers provide file/config behavior. Existing cmdlib
helpers supply base names and separator normalization. BackendInfo and
BackendReader connect to chunk 1415's typed callback surface without extra
native credit. Actual config, directory, filesystem/archive and probe
services remain explicit required host adapters.

## Evidence and limits

native_soundfont_manager1417.py compiles all five extracted native manager
bodies plus the previous reader bodies for integration. It reuses the prior
oracle's type declarations without running that generator. Twenty-four
Windows-adapter cases match full discovery/config/scan/header/close/archive
and diagnostic traces, ordered soundfont records, selection indices, reader
kinds and generated SF2 config bytes. The harness observes native reader
validity without replacing manager control flow. Native directory scanning,
resource validation and file I/O are traced adapters rather than real disks.

Six focused tests cover those fixtures, probe read failure cleanup, catalog
failure cleanup, actual backend adapter ownership transfer, zero-filled
short headers/duplicate I/O suppression, and lump priority/short names.
Reader construction asserts probes have already closed. Managed errors
propagate with cleanup; no success fallback hides service exceptions.

ASCII comparisons and Windows directory behavior are covered here; chunk
1416 separately covers Windows/POSIX reader paths. Arbitrary non-ASCII case
folding, real directory/archive/config internals, music synthesis and live
playback remain outside this chunk's scope. This is adapter-level parity,
not a live playback or whole-engine readiness claim.

## Landing checks

- Warnings-as-errors solution build: zero warnings and zero errors.
- Focused suite: six passed, zero failed; all 24 extracted native cases match.
- Six padding-scanner regressions pass; the new module has no padding hits.
- Port-commit coverage: native 188 / managed 160, minimum required 94.
- Strict chunks 1416-1417 re-audit: zero hard failures and zero soft warnings.
- Full solution gate: all 14 projects pass with zero failures, including
  Client 3,458, MapLoader 1,142, Playsim 20,742, MigrationMatrix 11 and
  Scripting 1,132. No skipped tests were reported.

Evidence: conversion1417-build.log, conversion1417-targeted.log and
conversion1417-full-suite.log. Chunk 1416's follow-up audit and fresh passing
14-project gate were pushed before starting this port.

## Follow-up audit before chunk 1418

Reviewed all five credited native bodies against the manager and concrete
reader integration. No new correctness findings were identified within
the documented adapter scope. Rechecked duplicate suppression before I/O,
zero-filled short headers, all signatures, catalog count/config checks,
config iteration and scan order, fallback timing, compatibility masks,
selection diagnostics, lump/direct/config/collection priority and probe
disposal before reader creation. The collected non-SF2 ZIP path and safe
short-name extension guard remain documented behavior.

All 24 native fixtures regenerated unchanged. Six scanner regressions pass;
strict chunk 1417 re-audit reports zero hard failures and zero soft warnings;
port coverage remains native 188 / managed 160. The fresh full gate passes
all 14 projects with zero failures (audit1417-full-suite.log). Actual I/O,
config/archive/scan internals, non-ASCII case folding and live playback
remain outside the audited scope.
