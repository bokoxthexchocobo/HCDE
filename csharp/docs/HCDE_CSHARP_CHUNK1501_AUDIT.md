# Chunk 1501 software opaque sprite collection and visibility

Port commit `2a8e409ea6775979dc884deafd31854933e321d6`.

Two functions in `src/rendering/swrenderer/scene/r_opaque_pass.cpp` cover
165 previously uncredited native lines. The port deduplicates actors,
filters visibility, resolves 3D-floor bounds and lighting, and submits
wall sprites, voxels, billboards, and billboard shadows.

Three focused tests cover actor deduplication and shadow geometry, the
distance limit and wall priority, and visibility filters for capabilities,
portals, mirrors, and masters. The host supplies sprite resolution and
projection. Live renderer integration remains unverified.

Coverage passed with 145 managed source lines. Strict re-audit of chunks
1500 and 1501 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
