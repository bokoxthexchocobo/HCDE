# Chunk 1519 truecolor tilted spans

Port commit `9b668c62f229a1277431de735d61a7d323dd4c89`.

`SWTruecolorDrawers::DrawTiltedSpan` covers 188 previously uncredited
lines in `src/rendering/swrenderer/drawers/r_draw_rgba.cpp`. The port
interpolates texture coordinates in 16-pixel blocks, projects tail pixels
individually, and applies static and dynamic lighting.

Four focused tests cover texture wrapping and offsets, plane light
interpolation, complex shading with source alpha, and per-pixel dynamic
lighting. The port reuses chunk 1518's color and light calculations. Live
renderer integration remains unverified.

Coverage passed with 113 managed source lines. Strict re-audit of chunks
1518 and 1519 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
