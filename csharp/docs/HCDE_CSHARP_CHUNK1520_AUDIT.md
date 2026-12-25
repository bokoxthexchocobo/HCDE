# Chunk 1520 truecolor geometry columns

Port commit `e3056770dd0b0f9281b203151c2b7ee3376767be`.

Four functions in `src/rendering/swrenderer/drawers/r_draw_rgba.cpp` cover
214 previously uncredited native lines. The port blends particle columns,
normalizes voxel column coordinates, and prepares wall columns with
perspective coordinates, mip selection, and horizontal filtering.

Four focused tests cover midpoint particle sampling, voxel column dispatch,
filtered magnification and nearest mip sampling, including fixed light and
wall normals. The host consumes voxel and wall draw requests. Live renderer
integration remains unverified.

Coverage passed with 148 managed source lines. Strict re-audit of chunks
1519 and 1520 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
