# Chunk 1509 paletted fuzz and fog remapping

Port commit `734bee4180f6abfca30b3ce297167f7975c76241`.

Three functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
164 previously uncredited native lines. The port applies scaled and
unscaled fuzz patterns, includes the classic neighbor-sampling branch, and
remaps inclusive fog-boundary spans in place.

Five focused cases cover pattern phase and fixed-point stepping, view
clipping and wrap, ordered framebuffer reads, and fog span boundaries.
The caller supplies pattern state, colormaps, and framebuffer bounds.
Live renderer integration remains unverified.

Coverage passed with 90 managed source lines. Strict re-audit of chunks
1508 and 1509 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
