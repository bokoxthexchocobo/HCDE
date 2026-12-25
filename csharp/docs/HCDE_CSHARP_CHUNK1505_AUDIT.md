# Chunk 1505 paletted sprite columns and additive fills

Port commit `18acf9a7507963777c3512360f932f1cd56d425d`.

Five functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
190 previously uncredited native lines. The port draws signed fixed-point
sprite columns, applies material-dependent lighting, and fills solid or
additive columns using the native packed and RGB palette paths.

Five focused tests cover texture stepping, the dynamic-light budget, solid
fill stride, packed saturation, and the fixed-point RGB fill layout. The
caller supplies framebuffer, palette, and blend tables. Live renderer
integration remains unverified.

Coverage passed with 118 managed source lines. Strict re-audit of chunks
1504 and 1505 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
