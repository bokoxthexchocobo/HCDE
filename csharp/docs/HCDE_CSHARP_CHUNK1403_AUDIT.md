# Chunk 1403: Player skin, rain and lifegem translations

Port commit: `29b4908297a1cfb4c3d5dd25d3dcbc271f1cebe3`.

## Credited scope

| Function in `src/r_data/r_translate.cpp` | Range | Managed method |
| --- | --- | --- |
| SetRemap | 348-355 | SetRemap |
| SetPillarRemap | 365-378 | SetPillarRemap |
| SetRange | 382-406 | SetRange |
| R_CreatePlayerTranslation | 414-605 | Create |

Four whole functions total 239 physical native lines from one translation
unit. All ranges passed uncredited checks before insertion. The managed
module has 204 lines. Declarations, comments between functions, HSV callee
bodies, player lookup and global manager update functions are excluded.

## Behavior and boundaries

The port reuses chunk 1402's remap arrays, VmPalette1395Slice.RgbToHsv, and
VmAmMapPlayerArrow1140Slice's HSV conversion/channel scaling. PlayerTable
adds the native inactive flag without changing the preceding chunk's table
model or its coverage. Palette and global index remapping are snapshots;
foreign palette maps and loaded colorset bytes are explicit inputs.

Main tables begin with the skin's foreign palette or the current palette;
nonzero entries become opaque. Optional alternate and pillar maps start as
identities. Range 0-0 disables recoloring before other effects. Short colorset
lumps fall back to generated ramps. Predefined ranges support descending
integer interpolation, single-index midpoint selection and extra ranges.
The inactive decision compares source indices before global remapping, as
native code does. Loaded tables use that same global remapping.

Doom/Chex/Strife adjust saturation and value incrementally; Heretic uses its
native brightness ramp. Hexen fighter and other-class ramps retain their
different sampling. In particular the native mage saturation initializer has
17 explicit values for an 18-element array: the last value is zero, and the
port preserves it. Heretic alternate tables recolor rain/lifegems while the
pillar blends 20 percent requested brightness with 80 percent source value.
Hexen either copies a predefined matching lifegem range, including inactive
state, or recolors the base gem palette.

Color matching is a required host operation, with invalid returned indices
reported explicitly. Managed guards reject nonfinite HSV/RGB, reversed
ranges and missing foreign maps. A Heretic alternate map requires a pillar
map, replacing the native null-dereference hazard with an argument error.
The port supports the standard 256-entry player tables. Other native remap
entry counts, aliasing outputs, renderer registration, player/userinfo
retrieval, filesystem loading and full game playback were not audited.

## Validation

- Solution build with warnings as errors: zero warnings/errors.
- Focused chunk 1403 tests: six passed, zero failed.
- Native oracle: all 144 cases match, including 432 table inactive flags and
  110,592 remap/palette entry pairs. Cases span six games, six colorset modes,
  fighter/mage selection, and native/foreign palettes. Modes include absent,
  predefined/extra, loaded, short-lump fallback, identity and disabled ranges.
- Additional checks exercise descending and single-element ranges, identity
  before global remapping, transparent foreign entry zero, channel truncation
  and clamping, the Hexen final saturation value, and argument errors.
- Coverage: native 239, managed 204, required minimum 120.
- Strict chunks 1402-1403 re-audit: zero hard failures, zero soft warnings.

The reproducible generator `csharp/tools/native_player_translation1403.py`
extracts all four original native bodies and the original HSV functions,
compiles with WSL g++ and floating-point contraction disabled, and writes the
checked-in binary fixture. Minimal resource/array adapters supply actual
input data. The same deterministic matcher is injected on both sides, so the
oracle checks the credited table logic rather than the matching algorithm or
a running renderer. The oracle samples one HSV input triple; it does not
exhaust all possible colors or resource combinations.

## Full solution gate

The required gate ran all 14 projects and returned failure. Twelve projects
passed, including MigrationMatrix 11/11, Gamedata 1,146/1,146 and MapLoader
1,123/1,123. Client reported 2,078 passes and one failure in
Collect_IncludesLinuxSharePaths before its host crashed; the complete Client
assembly remains unverified. Playsim reported 20,739 passes and the same two
SectorEntryUsesNativeLineCheckOpening failures with ceiling=false for both
reverse values. These blockers also appear in earlier chunk audits.

The six new player translation tests and the preceding chunk's expanded
11-test audit passed independently. No push was performed. Local logs:
`conversion1403-build.log`, `conversion1403-targeted.log`,
`conversion1403-full-suite.log`, and `conversion1402-reaudit.log`.

## Follow-up audit

Reviewed native game branches, optional table initialization, foreign alpha,
range identity tests, short-lump fallback and inactive-state propagation.
Regenerated the 144-case native oracle without fixture changes. No new
defects were found. Added a regression confirming predefined Hexen lifegems
copy inactive state and independent arrays, and a reused main table becomes
active again on generated recoloring. All seven focused tests pass; strict
re-audit remains zero hard failures and zero soft warnings. Prior integration
and input coverage limits above remain unchanged.
