# Chunk 1517 truecolor fuzz columns

Port commit `810db52abc53d5da64124b12b5256e09a73fb77d`.

Two functions in `src/rendering/swrenderer/drawers/r_draw_rgba.cpp` cover
171 previously uncredited native lines. The port supports scaled and
unscaled per-pixel darkening and the classic neighbor-sampling build path.
It preserves clipping, pattern phase, and opaque output.

Five focused cases cover scaling at two view heights, pattern wrap, clipped
ranges, and ordered neighbor reads. The caller supplies the pattern and
framebuffer bounds. Live renderer integration remains unverified.

Coverage passed with 91 managed source lines. Strict re-audit of chunks
1516 and 1517 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
