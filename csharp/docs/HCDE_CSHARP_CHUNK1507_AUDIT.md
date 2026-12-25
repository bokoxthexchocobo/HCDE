# Chunk 1507 paletted clamped sprite columns

Port commit `de12c1321dbe1e5dbc7559f9e8248ec8209b9201`.

Four functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
187 previously uncredited native lines. The port draws clamped additive,
translated-additive, subtractive, and shaded-additive sprite columns using
the native packed or RGB palette operations.

Six focused cases cover channel clamps, translation order, weighted RGB
blending, zero source indices, and shaded coverage. The caller supplies the
framebuffer, texture, and palette tables. Live renderer integration remains
unverified.

Coverage passed with 94 managed source lines. Strict re-audit of chunks
1506 and 1507 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
