# Chunk 1516 paletted geometry drawing

Port commit `a9b792a919781ef08ff18c8993093c96b7ed294a`.

Four functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
258 previously uncredited native lines. The port draws particles and voxel
blocks, and prepares wall columns with perspective texture coordinates,
light gradients, and texture wrap boundaries.

Seven focused cases cover midpoint particle alpha, voxel block widths and
submission order, fixed and varying wall light, and vertical texture wrap.
The caller supplies framebuffer and palette tables. The wall host supplies
dynamic lights and receives projected columns. Live renderer integration
remains unverified.

Coverage passed with 156 managed source lines. Strict re-audit of chunks
1515 and 1516 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
