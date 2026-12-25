# Chunk 1511 paletted masked and translucent spans

Port commit `3616643755248d7ca4dfb2d826ab1a9deef78070`.

Two functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
224 previously uncredited native lines. The port samples wrapped
column-major textures, advances lighting across masked texels, and
supports packed and fixed-point RGB blending for translucent spans.

Five focused cases cover square and nonsquare sampling, transparent
pixels, light stepping, and packed and weighted RGB blending. The caller
supplies framebuffer, texture, and palette tables. Live renderer integration
remains unverified.

Coverage passed with 121 managed source lines. Strict re-audit of chunks
1510 and 1511 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
