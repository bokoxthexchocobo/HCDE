# Chunk 1502 paletted wall columns

Port commit `bca8f3a095601333aefe7ab6e905359c186a8c6d`.

Five functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
266 previously uncredited native lines. The port samples fixed-point texture
columns and draws normal, masked, additive, and clamped-additive pixels. It
uses the managed palette tables and preserves the dynamic light distinction
between the two additive modes.

Four focused tests cover unsigned sampling, masked pixels, packed carry
handling, palette blending, and depth stepping on the SSE light path.
The caller supplies buffers, colormap and blend tables. The managed entry
point validates destination bounds before drawing. Live renderer integration
remains unverified.

Coverage passed with 136 managed source lines. Strict re-audit of chunks
1501 and 1502 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
