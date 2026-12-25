# Chunk 1506 paletted translated and shaded columns

Port commit `cc5435276ceb145a2c4ee7892a640edc4007067d`.

Four functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
181 previously uncredited native lines. The port applies translation before
colormap lookup, supports additive sprites in packed and RGB palette modes,
and uses colormap output as coverage for shaded sprites.

Seven focused cases cover reverse texture stepping, remap order, packed and
RGB blending, alpha weights, shading coverage, and transparent shaded pixels.
The caller supplies framebuffer, palette, and blend tables. Live renderer
integration remains unverified.

Coverage passed with 95 managed source lines. Strict re-audit of chunks
1505 and 1506 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
