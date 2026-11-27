# Chunk 1399: Screenshot, folder and config-save dispatch

Port commit: `fb750984000cf19cde9399b6b97009363a483ac4`.

## Credited scope

| Native function in `src/m_misc.cpp` | Range | Managed method |
| --- | --- | --- |
| M_SaveDefaults | 339-361 | VmMiscHost1399Slice.SaveDefaults |
| M_ScreenShot | 650-732 | VmMiscHost1399Slice.ScreenShot |
| openscreenshots | 742-769 | VmMiscHost1399Slice.OpenScreenshots |
| M_OpenWadDir | 782-797 | VmMiscHost1399Slice.OpenWadDirectory |

Four complete functions total 150 physical native lines in one translation
unit. Every range passed the uncredited-range check. Declarations,
inter-function comments, command registration wrappers, PNG codec bodies,
and configuration archive/write bodies are excluded. Managed source has
148 lines and executes actual dispatch/effects rather than returning plans.

## Behavior and boundaries

Screenshot dispatch retains shot-directory/configured-directory/default
precedence, separator insertion before normalization, directory creation,
timestamp/collision naming, explicit-name extension rules, capture timing,
PCX-vs-PNG selection, stream ownership, and native quiet/error messages.
It reuses the existing filesystem helpers, free-name search, extension rules,
and real PCX encoder. Folder commands normalize, create, and invoke the host
folder opener in order; no folder UI was opened during validation.

Capture, PNG encoding, path normalization, and folder opening are required
host callees. Default output opening uses real file streams and reports
expected open failures through the native screenshot message. Unexpected
encoder errors propagate, the stream closes, and no success message is
emitted. PNG gamma and capture metadata are forwarded unchanged; the PNG
codec itself is not newly implemented or credited. Main-menu/console command
registration and hardware capture integration remain outside this chunk.

SaveDefaults uses the existing VmConfigFile and required global/game archive
and writer callees. It preserves absent-config success, global-before-game
ordering, empty-game skip, and the writer's result. A native bug is deliberately
fixed: the source captures oldpath but reapplies filename after writing.
The managed port restores the original path in finally, including on failure
or exception. No archive or config serializer behavior is reimplemented.

## Validation

- Full solution build with warnings as errors: zero warnings/errors.
- Combined screenshot/config-dispatch and chunk 1398 audit tests:
  16 passed, zero failed.
- A real SoftwareFrame produces a PCX file accepted by the existing reader,
  with the expected timestamp name and collision suffix.
- Tests cover directory precedence, creation/normalization/open order,
  explicit extensions, long/short messages, quiet behavior, empty capture,
  real output-open failure, name exhaustion before capture, PNG host dispatch
  with nondefault gamma, and disposal on encoder failure.
- Config tests write a real INI file and verify archive order and restoration
  of the old path after success, false writer results, and exceptions.
- Coverage: native 150, managed 148, required minimum 75.
- Re-audit of chunks 1398-1399: zero hard failures and zero soft warnings.

The full solution gate remains unsuccessful. Client's host crashes after
reporting 934 passes, leaving the assembly incomplete. Playsim reports
20,739 passes and the same two sector-entry failures with `ceiling: false`.
MigrationMatrix passes 11/11 using the working temporary Python launcher.
No push was performed.
