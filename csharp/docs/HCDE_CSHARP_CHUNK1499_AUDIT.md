# Chunk 1499 software opaque subsector rendering

Port commit `5185cd0098e067e6cf98cf3cedf600070fbae4b5`.

Three functions in `src/rendering/swrenderer/scene/r_opaque_pass.cpp` cover
202 previously uncredited native lines. The port tracks subsector depth,
dispatches polyobject mini-BSPs, resolves visible plane lighting, and submits
sprites, particles, and walls, including the far-clip and fake-wall paths.

Three focused tests cover plane versus sprite lighting, outer subsector
identity through a polyobject leaf, and fake-wall filtering. The port uses
the managed BSP state and fake-flat resolver. Scene and draw operations are
host supplied. Live renderer integration remains unverified.

Coverage passed with 169 managed source lines. Strict re-audit of chunks
1498 and 1499 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
