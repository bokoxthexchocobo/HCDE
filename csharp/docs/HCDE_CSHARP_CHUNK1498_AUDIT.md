# Chunk 1498 software opaque BSP visibility

Port commit `fde4b43734187af8107bd070c4066e4075e94734`.

Four functions in `src/rendering/swrenderer/scene/r_opaque_pass.cpp` cover
152 previously uncredited native lines. The port resets scene tracking,
traverses BSP nodes near-first, checks the far child against the current
horizontal clip state, and initializes the active floor and ceiling clips.

Four focused tests cover mirrored bounds projection, culling behind the
viewer, traversal order and scene reset, and scenes without BSP nodes.
The host supplies the clip query and subsector drawing. Live renderer
integration remains unverified.

Coverage passed with 151 managed source lines. Strict re-audit of chunks
1497 and 1498 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
