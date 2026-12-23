# Chunk 1400: Sprite definition assembly and voxel frame growth

Port commit: `6e31185220b301c471ebadafa7038d24881b966c`.

## Credited scope

| Native function in `src/r_data/sprites.cpp` | Range | Managed implementation |
| --- | --- | --- |
| R_InitSpriteDefs | 312-460 | VmSpriteDefinitions1400Slice constructor |
| R_ExtendSpriteFrames | 470-504 | ExtendSpriteFrames |
| VOX_AddVoxel | 514-518 | AddVoxel |

Three complete functions total 189 physical native lines in one translation
unit. Each range passed the uncredited-range check before tally insertion.
The new source file has 168 lines. Existing helper repairs receive no new
native credit. Declarations, command registration, decoder bodies and
inter-function comments are excluded.

## Behavior and boundaries

Assembly builds reverse-priority texture and voxel hash chains, installs
primary and mirrored secondary rotation labels, and preserves native voxel
wildcard/specific precedence. Voxel loading receives the parsed, doubled
signed spin. Failed voxel loads are skipped; invalid texture labels report
diagnostics. Blank frames remain blank rather than borrowing another frame.
Directional textures receive the assembled global frame index.

The existing rotation helpers required repairs: the frame limit is 29,
lowercase rotation labels are invalid, texture ID zero is null, paired
rotations inherit mirror bits, and missing directional rotations fail.
Blank finalized frames are zeroed. Four-character IDs now use native
little-endian MAKE_ID ordering, including skin-name conversion; its stack
buffer is explicitly cleared for short names. Angle-to-rotation lookup is
outside this change and has not been audited here.

Extension appends at the tail or relocates a deep copy of the texture arrays
while preserving voxel references. Old storage remains allocated as in the
native implementation. New frames are zeroed. AddVoxel extends before
assignment and also permits clearing an assignment.

Managed safety changes guard empty resource tables, validate sprite/frame
indices and reject storage exceeding the native 16-bit address space instead
of allowing offsets to wrap. Follow-up audit tests fill storage to exactly
65,536 frames, reject an extension without mutating count or contents, and
verify assignment clearing still works at capacity.

Resource descriptions, voxel loading and diagnostics are explicit host
boundaries. Texture/voxel decoding, renderer startup integration and complete
game playback are outside the audited scope. The older scan-only helper is
not used to assemble this store. Validation compares source behavior and
managed regression results; no native executable differential run was made.

## Validation

- Full solution build with warnings as errors: zero warnings/errors.
- Sprite assembly and related helper regression tests: 21 passed, zero failed.
- Entire Gamedata assembly: 1,145 passed, zero failed.
- MigrationMatrix: 11 passed, zero failed.
- Port coverage: native 189, managed 168, required minimum 95.
- Strict chunk 1400 re-audit: zero hard failures and zero soft warnings.

The required 14-project full-solution gate returned failure: 12 projects
passed, while Client and Playsim remain blocked. Client reported 2,916
passes, one failure in Collect_IncludesLinuxSharePaths, then an aborted run
because its test host crashed. Its assembly was not completely verified.
Playsim reported 20,739 passes and the same two failures in
SectorEntryUsesNativeLineCheckOpening with ceiling=false, for both reverse
values. These failures were also recorded in preceding conversion work.
The full log is `conversion1400-full-suite.log`. No push was performed.

## Follow-up audit

Reviewed all three credited functions against native code, including reverse
hash traversal, voxel override order, rotation finalization, copying and
zero initialization. No new defects were found in the credited behavior.
All 14 chunk-specific test cases pass, including the added capacity test.
Strict re-audit remains zero hard failures and zero soft warnings. Decoder,
renderer integration and angle lookup limits above still apply.
