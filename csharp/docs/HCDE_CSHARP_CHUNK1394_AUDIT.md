# Chunk 1394: PCX screenshots and free names

Port commit: `bf8183f8e42a524dae55440b63c6f097f1e50aad`.

## Credited scope

| Native function in `src/m_misc.cpp` | Range | Managed method |
| --- | --- | --- |
| WritePCXfile | 448-585 | VmScreenshot1394Slice.WritePcx |
| FindFreeName | 607-648 | VmScreenshot1394Slice.FindFreeName |

The two complete functions total 180 physical native lines from one
translation unit. Both ranges passed the uncredited-range check before
insertion. No header declarations, inter-function comments, putc wrapper,
PNG writer, screenshot dispatcher, or directory policy are credited.
The managed implementation contains 127 lines with no placeholder methods.

## Behavior

The PCX writer emits the 128-byte little-endian header, paletted/RGB/BGRA
rows, color planes, source-pitch stepping, RLE runs capped at 63 bytes,
high-byte literal escapes, and the optional 256-entry RGB palette trailer.
The caller owns the stream; exceptions propagate. Dimensions, pitch,
pixel-buffer length, format, and required palette length are checked before
writing. Palette input is 256 RGB triples rather than native PalEntry structs.

Odd-width truecolor rows deliberately fix a native defect: the native writer
concatenates three unpadded planes and appends one byte, despite declaring an
even stride for every plane. The managed writer pads all three planes to
that stride. Native-byte parity is checked for even-width truecolor and
both odd/even paletted images. Odd-width truecolor is independently decoded
in tests and checked for channel order, alpha removal, padding, and pitch.

Name search retains the native prefix, game name, timestamp formatting,
two-digit collision suffix, four-digit fallback when time is unavailable,
and inclusive 0-9999 attempt limit. Time is read again on each attempt.
Exhaustion preserves the prefix and returns false; host callback exceptions
propagate. As in native code, name search does not reserve the candidate
file atomically. The screenshot capture dispatcher is still outside this
chunk; these methods are callable utilities, not a newly wired capture UI.

## Validation

- Full solution build with warnings as errors: zero warnings/errors.
- Response-file audit, existing comment removal, and screenshot tests:
  20 passed, zero failed.
- Standalone g++ build of unchanged WritePCXfile matches the byte-stream
  checksum `b7c0a12f33357ccd` across supported width/format cases.
- Tests cover native header parsing, palette bytes, independent RLE decoding,
  odd-width truecolor, long runs, high literals, invalid input, filename
  collisions, time failure, repeated time reads, exhaustion, and host errors.
- Coverage: native 180, managed 127, required minimum 90.
- Re-audit of chunks 1393-1394: zero hard failures and zero soft warnings.

The full-suite gate remains unsuccessful: Client reports the existing
Linux-share-path test failure and its test host crashes after 2,722 passes.
Playsim reports 20,739 passes and the same two sector-entry failures with
`ceiling: false`. MigrationMatrix passes 11/11 using the temporary working
Windows Python launcher. No push is allowed until the full solution gate passes.

## Follow-up audit

The PCX writer's native byte checks and filename-search tests still pass.
An integration defect was reproduced in the existing managed PCX reader:
truecolor RLE state was reset at each plane, and scanline padding was written
into the RGB pixel array. Round-trip tests failed for both widths 1 and 2.

`ReadPcx24Bits` now carries RLE state across the planes within each row and
discards padding after the visible width. Odd-width images no longer write
past the RGB array, and equal-color runs crossing plane boundaries decode
correctly. The writer and its original native ranges are unchanged; no new
native credit is claimed for this consumer repair. All 14 screenshot and
existing PCX reader tests pass, including both new round trips.
