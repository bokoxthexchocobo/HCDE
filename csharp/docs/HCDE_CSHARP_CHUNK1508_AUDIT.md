# Chunk 1508 paletted subtractive sprite columns

Port commit `cefddd8c6fd9a1e118b9dfab6e22b519343d1c55`.

Three functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
155 previously uncredited native lines. The port applies palette translations
before colormap lookup and draws clamped subtractive and reverse-subtractive
sprites using packed or RGB blend tables.

Six focused cases cover the three modes with both blend methods, including
operand order, fixed-point alpha weights, and reverse texture stepping.
The caller supplies texture, framebuffer, and palette tables. Live renderer
integration remains unverified.

Coverage passed with 82 managed source lines. Strict re-audit of chunks
1507 and 1508 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
