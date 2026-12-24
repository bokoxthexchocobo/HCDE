# Chunk 1424 reverb editor selection and creation

Port commit `c753c9a0dddc9454fce5ca991e82e2217a062e2e`.

The port covers 196 native lines across seven complete functions in
`src/common/audio/sound/s_reverbedit.cpp`. The editor implementation has
149 managed lines. The shared chunk 1423 property storage gained a copy-back
operation for restoring snapshots in place.

The editor selects by exact name, snapshots properties, updates the preview,
and suggests an ID and a name. Creation checks for name and ID conflicts
before copying the current environment and selecting the new one. Revert
restores the selected environment's snapshot.

The managed ID search bounds the native fallback loop and reports exhaustion.
Names respect the native 31-byte limit while keeping UTF-8 characters intact.
ID components outside the byte range raise an explicit error. The focused
tests cover selection, preview, duplicate checks, creation, revert, a gap
in the native ID search and a full primary ID group. Coverage and strict
audit passed. The port uses the managed registry and a message callback for
UI feedback. Live menu and renderer integration remain outside this scope.

## Follow-up audit

Compared selection, ID search, name suggestions, creation and revert with
the native editor. Found that a name ending in 100000 could be inserted
successfully and then throw while generating the next suggestion. Suffixes
outside the supported range now restart the search at 1. The regression test
checks that creation completes, the editor selects the new entry, and the
next suggestion is usable.

The warnings-as-errors build and both focused tests passed. All 14 solution test projects passed with zero failures.
