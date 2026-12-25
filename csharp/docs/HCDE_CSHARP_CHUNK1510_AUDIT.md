# Chunk 1510 paletted opaque spans and dynamic lighting

Port commit `5874157a03d1de9517b1a85397d433b40484a8c5`.

Three functions in `src/rendering/swrenderer/drawers/r_draw_pal.cpp` cover
223 previously uncredited native lines. The port samples column-major flat
textures with wrapping and applies dynamic lights using material color and
view position. It also handles point and simple lights for tilted spans.

Five focused cases cover square and nonsquare textures, lighting across a
span, tilted view-space coordinates, point-light facing, and radius
rejection. The caller supplies buffers, colormap, and light data. Live
renderer integration remains unverified.

Coverage passed with 117 managed source lines. Strict re-audit of chunks
1509 and 1510 reported zero hard failures and zero soft warnings.
All 14 solution test projects passed with zero failures.
