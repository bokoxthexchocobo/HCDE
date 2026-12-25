# Chunk 1491 software voxel projection

Port commit `473ec90bf3c3a05aec176fc6f18c6d8ccb22abd5`.

`RenderVoxel::Project` and `RenderVoxel::Render` cover 165 previously
uncredited active native lines in `src/rendering/swrenderer/things/r_voxel.cpp`.
The port transforms the voxel into view space, applies fake-sector clipping,
selects lighting and style, probes its visible bounds, and submits clipped draws.
The credited ranges exclude the commented-out offscreen draw blocks.

Three focused tests exercise projection and lighting, rejection by height
sector and empty extents, and draw clipping and style visibility. The host
supplies the rasterizer and renderer services. Live renderer integration
remains unverified.

Coverage passed with 127 managed source lines. Strict re-audit of chunks 1490
and 1491 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
