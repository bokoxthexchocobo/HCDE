# Chunk 1500 software 3D-floor planes and wall clips

Port commit `84715a008ea0c1795b14d3a41d9c245654306b3f`.

Two functions in `src/rendering/swrenderer/scene/r_opaque_pass.cpp` cover
169 previously uncredited native lines. The port updates fake-back wall
clips, registers plane heights, and dispatches the floor and ceiling passes
with their native texture, lighting, and alpha rules.

Three focused tests cover plane orientation and light sampling, per-frame
clip reuse, and visibility flags. The port reuses the managed fake wall loop.
The host supplies clip buffers, light lookup, and plane storage. Live
renderer integration remains unverified.

Coverage passed with 146 managed source lines. Strict re-audit of chunks
1499 and 1500 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
