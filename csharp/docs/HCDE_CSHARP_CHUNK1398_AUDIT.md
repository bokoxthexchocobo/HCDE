# Chunk 1398: Filesystem and formatting helpers

Port commit: `ab4e859ef953a6703dde05b58ec9ddb996a1f22f`.
C ABI declaration correction: `ee88b8872e0b416d2b4acc85679c4cae5f301de1`.
The original port history is unchanged.

## Credited scope

| Native function in `src/common/utility/cmdlib.cpp` | Range |
| --- | --- |
| FileExists | 135-140 |
| RecursiveFileExists | 151-172 |
| FileReadable | 182-190 |
| DirExists | 200-205 |
| DirEntryExists | 215-232 |
| FormatGUID | 476-484 |
| myasctime | 494-511 |
| DoCreatePath (Windows) | 521-568 |
| CreatePath (Windows) | 570-584 |
| CreatePath (POSIX) | 586-614 |

These complete functions/platform alternatives total 180 physical native
lines from one translation unit. A full tally scan found no overlap before
insertion. Inter-function comments, declarations, and file-removal helpers
are excluded. The original port introduced 105 managed lines. The current
source has 108 after the reparse-point compatibility correction.

## Behavior and managed choices

Filesystem queries distinguish files, directories, missing entries, and
resolved links. Failed metadata queries return false with directory=false,
avoiding native's uninitialized stat-result flag. FileReadable calls the
matching OS access primitive, including Unicode _waccess on Windows;
it checks read permission rather than taking a file-sharing lock. Both
native imports explicitly use the C calling convention.
Non-link reparse entries retain their ordinary metadata rather than being
treated as unresolved symbolic links. Only actual links are resolved.

Recursive lookup checks the base directory first, then descends through
nonhidden/nonsystem directories. Directory links are allowed, with a
visited-target guard to prevent link cycles. Exact filesystem enumeration
order for multiple matching files is not a portable guarantee. Expected
unreadable/missing-directory errors yield the native empty search result.

Directory.CreateDirectory provides the recursive parent creation of the
native Windows helper and both public platform variants. POSIX requests
mode 0755, subject to umask. Existing directories remain valid. Creation
failures propagate rather than being discarded by native mkdir calls.

GUID formatting preserves lowercase braces/hyphens, capacity truncation,
NUL termination, zero-capacity behavior, and untouched output tails.
ASCII time uses local Gregorian fields with invariant formatting and the
native Unknown-newline fallback when the host cannot provide local time.

The methods are callable utilities. Existing startup/file-search callback
wiring remains outside this chunk. Runtime filesystem tests were executed
on Windows x64; POSIX APIs/mode handling and x86 runtime behavior were not
executed here. Link resolution/cycle handling is implemented but not exercised
by privileged Windows symlink/junction fixtures in this run.

## Validation

- Full solution build with warnings as errors: zero warnings/errors.
- Combined chunk 1397/1398 tests: 15 passed, zero failed.
- Real temporary fixtures cover Unicode files, file/directory distinction,
  missing entries, access checks on an exclusively locked file, nested search,
  base-directory precedence, hidden directories, repeated creation, and
  creation failure. Cleanup uses nonrecursive removal of owned fixtures.
- Compiled native FormatGUID matches 32 generated GUIDs at five capacities,
  hashing all 64 buffer bytes including sentinels: `3379fe0bc40209a2`.
- Time tests cover invariant fields under a different current culture,
  the unavailable-time fallback, and propagation of host callback errors.
- Coverage: native 180, current managed 108, required minimum 90.
- Re-audit of chunks 1397-1398: zero hard failures and zero soft warnings.

The final-source full solution gate remains unsuccessful. Client reports
the existing Linux-share-path failure and its host crashes after 2,640
passes, leaving that assembly incomplete. Playsim reports 20,739 passes
and the same two sector-entry failures with `ceiling: false`.
MigrationMatrix passes 11/11 with the working temporary Python launcher.
The final-source build has zero warnings/errors and the 15 targeted tests
pass. No push was performed.

## Follow-up audit

No functional defect was found in the credited methods. A live Windows
junction fixture exercised directory classification, traversal through a
directory link, and termination when a child junction linked back to the
search root. All checks passed; owned links and files were removed without
recursive deletion. This closes the original Windows junction coverage gap;
POSIX runtime behavior remains unexecuted here.

A new regression covers every GUID output capacity from 0 through 64,
checking prefix truncation, NUL termination, and untouched sentinel bytes.
All seven filesystem/formatting tests pass, including the original compiled
native checksum. Source, original port commit, and native credit are unchanged.
