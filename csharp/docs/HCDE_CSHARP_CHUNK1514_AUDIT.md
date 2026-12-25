# Chunk 1514 paletted additive and solid spans

Port commit `feb2fc9ac78121355849e76346126a8f3e31f1ac`.

Two functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
167 previously uncredited native lines. The port blends unmasked texels
using packed saturation or weighted RGB palette lookup and fills solid spans
over inclusive destination bounds.

Four focused tests cover packed saturation, palette index zero, weighted
RGB blending, dynamic lighting, and fill boundaries. Live renderer
integration remains unverified.

Coverage passed with 84 managed source lines. Strict re-audit of chunks
1513 and 1514 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
