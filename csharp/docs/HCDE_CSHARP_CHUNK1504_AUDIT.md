# Chunk 1504 paletted subtractive columns

Port commit `37d7a5664e1fe9a6097177bfe0e91b344597c35f`.

Four functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
228 previously uncredited native lines. The port blends sampled wall
columns and solid sprite fills in both subtractive directions. It preserves
the native operand order for each packed and RGB path, the wall's dynamic
lighting and transparency, and the fill's fixed-point alpha weights.

Four focused tests cover operand order, transparent pixels, dynamic light
selection, packed fill carry handling, and the RGB fill channel layout.
The caller supplies the framebuffer, palette, and blend tables. Live
renderer integration remains unverified.

Coverage passed with 125 managed source lines. Strict re-audit of chunks
1503 and 1504 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
