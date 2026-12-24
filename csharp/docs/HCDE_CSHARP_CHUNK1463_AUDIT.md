# Chunk 1463 angular visibility clipper

Port commit `13b25010d6f16ba54e9da547fd1bbaa0b53cff1f`.

Eight complete functions in `src/rendering/hwrenderer/scene/hw_clipper.cpp`
cover 254 native lines. Managed intervals represent the native range
list. The C# port queries visibility, merges and removes ranges,
preserves the portal silhouette, and resets clipper state.

Tests cover overlapping and touching ranges, angle wraparound, removal
endpoints, and silhouette protection. World-to-angle projection and
live renderer integration remain outside the verified scope.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

## Follow-up audit

Range insertion now performs native containment checks before merging
touching endpoints. The regression test confirms that a contained
addition preserves the visibility boundary left by a zero-width
removal. Coverage, strict re-audit, and all 14 test projects passed.
