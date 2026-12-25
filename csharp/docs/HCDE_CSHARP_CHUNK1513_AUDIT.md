# Chunk 1513 paletted masked additive spans

Port commit `888f4d453446e33e27e02314e4b301294a5d2268`.

`SWPalDrawers::DrawSpanMaskedAddClamp` covers 167 previously uncredited
lines in `src/rendering/swrenderer/drawers/r_draw_pal.cpp`. The port
preserves masked texels, applies dynamic lighting before blending, and
implements the native packed carry clamp and weighted RGB path.

Four focused cases cover square and nonsquare wrapping, channel saturation,
fixed-point weights, and light stepping through transparent texels.
The caller supplies texture, framebuffer, and palette tables. Live renderer
integration remains unverified.

Coverage passed with 84 managed source lines. Strict re-audit of chunks
1512 and 1513 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
