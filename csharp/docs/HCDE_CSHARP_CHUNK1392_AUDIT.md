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
