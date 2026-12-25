# Chunk 1496 software wall tiers and clipping

Port commit `1b7681e1f0358078c5aefad58254d3783c5bbe69`.

Thirteen functions in `src/rendering/swrenderer/line/r_line.cpp` cover 233
previously uncredited native lines. The port selects opaque textures,
identifies fog boundaries, marks plane spans, updates opaque and fake-back
clip lists, and submits projected texture tiers.

Three focused tests cover two-sided tier drawing, one-sided occlusion and
horizon suppression, and fake-floor plane spans and edge clipping. The
host supplies textures, visible-plane storage, and opaque drawing. Live
renderer integration remains unverified.

Coverage passed with 201 managed source lines. Strict re-audit of chunks
1495 and 1496 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
