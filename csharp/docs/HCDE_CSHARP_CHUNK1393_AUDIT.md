# Chunk 1393: Response-file expansion

Port commit: `b7ab22977cec704f232bd7a88287eccb1dacf097`.

## Scope

| Native function in `src/m_misc.cpp` | Range | Managed implementation |
| --- | --- | --- |
| M_FindResponseFile | 156-244 | VmResponseFile1393Slice.Expand |
| ParseCommandLine | 251-332 | VmResponseFile1393Slice.ParseCommandLine |

These are two complete functions totaling 171 physical native lines from
one translation unit. Both ranges were uncredited before insertion.
Inter-function comments, declarations, and other functions are excluded.
The original port introduced 136 managed lines; the follow-up audit below
records the current size. No padding methods were added.

`Expand` preserves the executable argument, expands nested files in place,
removes missing and empty files with the native diagnostics, counts only
nonempty expansions, and stops reading after 100 successful expansions.
It reuses `VmMiscResponseUncomment` with the native flags. Original argv
is not mutated. File reading and client `Program.Main` wiring are host glue.
File-open failures produce the expansion warning; exceptions from injected
host callbacks propagate. Managed strings and automatic allocation replace native byte
buffers and the two-pass allocation calculation.

The parser preserves adjacent quoted-token boundaries, empty and unterminated
quotes, quote escapes within quoted tokens, literal unquoted backslashes,
control-space delimiters, and NUL termination. It does not perform cvar
expansion. Native differential coverage uses ASCII input; platform-specific
high-bit `char` signedness and legacy file encodings are not claimed as
validated compatibility. The file adapter uses .NET text decoding.

## Validation

- Full solution build with warnings as errors: zero warnings, zero errors.
- Targeted response-file and existing comment-removal tests: 10 passed.
- 4,096 deterministic generated command lines match a standalone g++ build
  of the unchanged native parser. The integer-stream checksum of token
  counts, lengths, and character values is `249516cb9744b261`.
- Tests exercise nested ordering, comments, missing and empty files,
  recursion limits, NUL termination, read exceptions, real file reads,
  and arguments accepted by the existing launcher parser.
- Actual client invocation with `@file` containing `--help`: exit 0.
- Coverage gate: native 171, managed 136, required minimum 86.
- Re-audit of chunks 1392-1393: zero hard failures, zero soft warnings.

The full solution test gate remains unsuccessful. MigrationMatrix passes all
11 tests with a temporary working Windows `python3` launcher. Playsim reports
20,739 passes and the same two sector-entry failures recorded in chunk 1392.
Client reports a failure in `Collect_IncludesLinuxSharePaths` and its test
host crashes; the suite is therefore incomplete for that assembly.
No push was performed. This chunk does not claim to fix those broader gates.

## Follow-up audit

One error-path mismatch was fixed: bare `@` passed an empty filename to
`File.ReadAllText` and threw rather than warning and continuing. The adapter
also allowed denied or locked file opens to terminate startup. Native
`FileReader::OpenFile` returns false for these open failures. `ReadFile` now
returns null for empty paths, IO failures, and access denial; `Expand` emits
the existing native warning and preserves subsequent arguments. Null API
arguments still throw explicitly. Exceptions from custom callbacks still
propagate, so programming errors are not swallowed.

Regression tests cover bare `@`, an exclusively locked file, a directory,
and null input. The existing native parser checksum still passes. All 11
targeted response-file and comment-removal tests pass. The source now has
138 managed lines; the original port commit and 171 native lines are unchanged.
