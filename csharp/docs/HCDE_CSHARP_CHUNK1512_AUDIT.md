# Chunk 1512 paletted masked translucent spans

Port commit `e83dd135fc4c9e8f0629062ebfef3364be71396b`.

`SWPalDrawers::DrawSpanMaskedTranslucent` covers 160 previously uncredited
lines in `src/rendering/swrenderer/drawers/r_draw_pal.cpp`. The port tests
texture transparency before lighting or blending, advances sampling and
light position through gaps, and supports packed and RGB palette blending.

Four focused cases cover texture wrapping, weighted blending, preservation
of masked pixels, and light stepping through transparent pixels. The caller
supplies texture, framebuffer, and palette tables. Live renderer integration
remains unverified.

Coverage passed with 84 managed source lines. Strict re-audit of chunks
1511 and 1512 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
