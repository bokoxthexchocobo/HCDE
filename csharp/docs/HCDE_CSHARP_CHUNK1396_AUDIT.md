# Chunk 1396: Palette blending and average color

Port commit: `108523f813c33f9fbbe32c838430486d2535823d`.

## Credited scope

| Native function in `src/common/utility/palette.cpp` | Range | Managed method |
| --- | --- | --- |
| DoBlending_SSE2 | 113-188 | VmPaletteBlend1396Slice.BlendSse2 |
| DoBlending | 191-239 | VmPaletteBlend1396Slice.Blend |
| averageColor | 512-543 | VmPaletteBlend1396Slice.AverageColor |

Three complete functions total 157 physical native lines from one translation
unit. All ranges passed the uncredited-range check. No declarations,
inter-function comments, includes, or renderer call sites are credited.
Managed source contains 92 lines; the helpers execute real SIMD/scalar work.

## Behavior and managed choices

Blend retains zero-alpha full-value copying, alpha-256 RGB fills, full groups
of four pixels on SSE2 hosts, and scalar tails. The SSE2 helper performs byte
unpacking, low-word multiplication, unsigned saturated addition, logical
shifting, and saturated byte packing. Unaligned-safe loads/stores cover both
native alignment branches. On hosts without SSE2, the scalar branch handles
the full span. Exact in-place and disjoint buffers are supported; partial
overlap is rejected before mutation because native memcpy/forward processing
does not provide a safe general overlapping-buffer contract.

Native alpha semantics are intentionally preserved: SIMD groups and
alpha-256 fills clear alpha; scalar RGB stores preserve destination alpha;
zero-alpha copying retains source alpha. Tests verify those differences.

AverageColor preserves alpha-independent RGB averaging, integer truncation,
max-channel scaling, opaque nonempty output, and the native empty result
0x00ffffff. Wide accumulators intentionally fix the native overflow for large
textures. A white texture with 16,843,010 pixels tests the first overflowing
native sum. RGB, alpha, scaling range, and destination preconditions fail
explicitly before writing. These are callable utility ports; renderer
integration remains outside the credited functions.

## Validation

- Full solution build with warnings as errors: zero warnings/errors.
- Combined chunk 1395/1396 tests: 21 passed, zero failed.
- All six new tests also pass with `DOTNET_EnableHWIntrinsic=0`.
- Compiled-native comparison spans 864 cases: six alpha values, four buffer
  offsets, 18 counts, and both in-place/out-of-place operation. Full buffer
  contents and three average-color scales are hashed for each case.
- Native x86 SSE2 checksum: `25ea0e3c6e4b5a3d`; native portable scalar
  branch checksum: `b109ae1bd44b5a3d`. Managed execution matches each mode.
- Explicit checks cover SIMD/scalar alpha, untouched tails, invalid inputs,
  overlap rejection, empty/black/scaled averages, and overflow avoidance.
- Coverage: native 157, managed 92, required minimum 79.
- Re-audit of chunks 1395-1396: zero hard failures and zero soft warnings.

The full solution test gate is unsuccessful. Client's test host crashes
after reporting 1,221 passes, leaving that assembly incomplete. Playsim
reports 20,739 passes and the same two sector-entry failures with
`ceiling: false`. MigrationMatrix reports one generator-test failure in the
full run, then passes all 11 tests on an isolated rerun; that intermittent
failure is not claimed to be fixed. No push was performed.

## Follow-up audit

No functional defect was found in the blend or averaging methods. Alignment,
vector bounds, in-place processing, scalar tails, alpha conventions, and wide
average accumulators were checked against native behavior and the documented
safety adaptations. Additional tests compare every alpha from 0 through 256
against independent scalar arithmetic over 257 pixels, and check that empty
input never touches the destination or loads a vector. All eight tests pass
both normally and with hardware intrinsics disabled. Source, original port
commit, and native credit are unchanged.
