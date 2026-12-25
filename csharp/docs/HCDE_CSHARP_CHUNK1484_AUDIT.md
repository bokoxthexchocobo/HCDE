# Chunk 1484 software 3D-floor wall ranges

Port commit `a1cf5804e5646e65be166b9a8937469c95f19db4`.

The complete `RenderDrawSegment::Render3DFloorWallRange` function in
`src/rendering/swrenderer/line/r_renderdrawsegment.cpp` covers 335 native lines.
The port accounts for front-only sector swaps, traverses floor sides in both
directions, handles occlusion and shared water, and selects a wall texture
before submitting the visible range.

Four focused tests cover traversal order, occlusion, inside-wall fallback,
shared water, and one-sided segments. The host supplies floor lists,
texture lookup, and the wall draw callback. Live integration remains unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit verified that an occluded lower candidate suppresses the ascending inside-wall fallback. Added a regression that checks the same inside wall is eligible when the earlier occlusion is absent.
