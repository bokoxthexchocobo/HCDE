# Chunk 1392: Unicode font substitutions

Port commit: `b6d6effcb2a71569e40474a6bac4e4dfdf1f37f8`.

The complete `stripaccent` (267-334) and `getAlternative` (342-423)
functions in `src/common/utility/utf8.cpp` contribute 150 native lines.
No declarations, inter-function comments, or other translation units are credited.
`VmUnicodeFont1392Slice` implements both functions. The existing special-font
hook now uses native accent folding at initialization and after `Clear()`.
Host overrides remain available.

Native behavior is preserved, including uppercase cedilla substitution,
Hungarian double-accent handling, the 0x20f mapping, unchanged unknown
characters, and single-step Greek/Cyrillic alternatives. UTF-8 codecs and
Unicode case conversion remain outside this chunk.

Validation:

- Both native ranges were uncredited before insertion.
- Solution build with warnings as errors: zero warnings and errors.
- Targeted Unicode and special-font tests: 24 passed, zero failed.
- Coverage gate: native 150, managed 158, required minimum 75.
- Chunk re-audit: zero hard failures and zero soft warnings.
- MigrationMatrix: 11 passed after supplying a temporary Windows `python3`
  launcher. The default Windows Store alias caused three failures initially.
- Full solution gate failed: Client test host crashed after reporting 948
  passes; Playsim reported 20,736 passes and two failures in
  `TraceSectorEntryTests.SectorEntryUsesNativeLineCheckOpening` with
  `ceiling: false`. The same two failures reproduce in isolation at line 41.
  Full native runtime parity and a successful full-suite gate are not claimed.

The coverage helper now resolves the checkout location instead of assuming
`/workspace`, and converts that path for native Python under Git Bash.
No push is permitted until the full solution gate passes.

## Follow-up audit

The two Unicode functions match native output across every integer from -1
through 0x110000 inclusive. A standalone g++ build of the unchanged native
functions produced FNV-1a-style integer-stream checksums `66ab2dfbce29fe6e`
for accent stripping and `2f108fc1c1830b96` for alternatives. A managed
regression test verifies both checksums. This checks the full Unicode range,
surrogates, and adjacent out-of-range values, not only sampled mappings.

One integration defect was found and fixed: the special-font width fallback
had no upper array bound. A font containing only U+0386 mapped to U+0391 and
threw. The fallback now uses space width when the mapped glyph lies outside
the font. This deliberately guards the same unchecked access present in
native `FFont::FixXMoves`; it does not change either Unicode mapping function.
Tests cover both the narrow-font case and copying an existing accentless
glyph width through the default hook. All 27 targeted tests pass.

The original port commit and credited ranges remain unchanged. The repair
is a separate follow-up commit; no additional native LOC are credited.
